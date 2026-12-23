using System.Security.Cryptography;
using System.Text;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace SeamlessLauncher.Core;

/// <summary>Les mods installés, rangés hors du dossier du jeu : le jeu lui-même n'est jamais modifié.</summary>
public sealed class ModLibrary(AppPaths paths)
{
    public static readonly string[] Extensions = [".zip", ".7z", ".rar"];
    private const long MaxSize = 40L << 30;
    private const string Assets = "fichiers", Dlls = "dll";

    // Dossiers et fichiers que les jeux FromSoftware savent lire.
    private static readonly HashSet<string> AssetFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "action", "asset", "chr", "cutscene", "event", "expression", "facegen", "font", "map", "material", "menu", "movie",
        "msg", "mtd", "obj", "other", "param", "parts", "script", "sd", "sfx", "shader", "sound", "wwise",
    };
    private static readonly HashSet<string> AssetFiles = new(StringComparer.OrdinalIgnoreCase) { "regulation.bin", "Data0.bdt" };
    private static readonly HashSet<string> OtherLoaders = new(StringComparer.OrdinalIgnoreCase)
        { "dinput8.dll", "dxgi.dll", "winmm.dll", "version.dll", "xinput1_3.dll", "xinput1_4.dll", "modengine2.dll", "lazyLoad.dll" };
    private static readonly HashSet<string> Programs = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".lnk", ".msi", ".scr", ".com", ".url" };

    private string GameDir(GameDef game) => Path.Combine(paths.Data, "Mods", game.Id);

    private string Dir(GameDef game, ModRef mod)
    {
        var name = Convert.ToHexStringLower(Convert.FromHexString(mod.Hash));
        if (mod.Root != "") name += "-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(mod.Root)))[..8];
        return Path.Combine(GameDir(game), name);
    }

    public bool Has(GameDef game, ModRef mod) => Directory.Exists(Dir(game, mod));

    public string? AssetDir(GameDef game, ModRef mod) =>
        Path.Combine(Dir(game, mod), Assets) is var d && Directory.Exists(d) ? d : null;

    public IReadOnlyList<string> Natives(GameDef game, ModRef mod) =>
        Path.Combine(Dir(game, mod), Dlls) is var d && Directory.Exists(d) ? Directory.GetFiles(d, "*.dll").Order().ToList() : [];

    public IEnumerable<string> AssetPaths(GameDef game, ModRef mod) => AssetDir(game, mod) is { } d
        ? Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(d, f).ToLowerInvariant())
        : [];

    public static string Hash(string file)
    {
        using var s = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20);
        return Convert.ToHexStringLower(SHA256.HashData(s))[..32];
    }

    /// <summary>Dossiers de l'archive qui contiennent un mod utilisable. Plusieurs : l'archive propose des variantes.</summary>
    public static IReadOnlyList<string> FindRoots(string file, GameDef game)
    {
        var files = Guard(() =>
        {
            using var archive = ArchiveFactory.OpenArchive(file);
            return archive.Entries.Where(e => !e.IsDirectory).Select(e => Clean(e.Key)).OfType<string>().ToList();
        });
        if (files.Any(f => Path.GetFileName(f).Equals(game.LauncherExe, StringComparison.OrdinalIgnoreCase)))
            throw new LauncherException("C'est Seamless Co-op lui-même : installe-le avec le bouton principal, pas comme un mod.");
        var loader = files.Select(Path.GetFileName).FirstOrDefault(f => OtherLoaders.Contains(f!));
        if (loader is not null)
            throw new LauncherException($"Ce mod apporte son propre chargeur ({loader}), qui n'est pas compatible avec Seamless Co-op.");

        var roots = new List<string>();
        Search("", files);
        return roots.Count > 0 ? roots
            : throw new LauncherException("Je ne reconnais pas ce mod : aucun fichier de jeu ni DLL dans l'archive.");

        void Search(string dir, List<string> inside)
        {
            var parts = inside.Select(f => f[dir.Length..].Split('/')).ToList();
            if (parts.Any(p => p.Length == 1 ? IsRootFile(p[0]) : AssetFolders.Contains(p[0]))) { roots.Add(dir); return; }
            foreach (var sub in parts.Where(p => p.Length > 1).Select(p => p[0]).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var next = dir + sub + "/";
                Search(next, inside.Where(f => f.StartsWith(next, StringComparison.OrdinalIgnoreCase)).ToList());
            }
        }

        static bool IsRootFile(string name) => AssetFiles.Contains(name) || name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Extrait l'archive dans la bibliothèque. Aucun programme n'est gardé, à part les DLL que le jeu charge.</summary>
    public void Install(GameDef game, ModRef mod, string file)
    {
        var final = Dir(game, mod);
        if (Directory.Exists(final)) return;
        var temp = Path.Combine(paths.Data, "Temp", Guid.NewGuid().ToString("N"));
        try
        {
            var hasDll = false;
            Guard(() =>
            {
                using var archive = ArchiveFactory.OpenArchive(file);
                hasDll = archive.Entries.Any(e => !e.IsDirectory && Relative(e.Key, mod.Root) is { } r
                    && !r.Contains('/') && r.EndsWith(".dll", StringComparison.OrdinalIgnoreCase));
                return 0;
            });
            long size = 0;
            Guard(() =>
            {
                using var archive = ArchiveFactory.OpenArchive(file);
                // Une archive compacte (7z, certains rar) doit être lue d'une traite.
                if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
                {
                    using var reader = archive.ExtractAllEntries();
                    while (reader.MoveToNextEntry())
                        if (!reader.Entry.IsDirectory && Target(reader.Entry.Key) is { } t) Write(t, reader.OpenEntryStream());
                }
                else
                {
                    foreach (var e in archive.Entries)
                        if (!e.IsDirectory && Target(e.Key) is { } t) Write(t, e.OpenEntryStream());
                }
                return 0;
            });
            if (!Directory.Exists(temp)) throw new LauncherException("Cette archive ne contient pas le mod attendu.");
            Directory.CreateDirectory(GameDir(game));
            Directory.Move(temp, final);

            string? Target(string? key)
            {
                if (Relative(key, mod.Root) is not { } r) return null;
                var first = r.Split('/')[0];
                var asset = r.Contains('/') ? AssetFolders.Contains(first) : AssetFiles.Contains(first);
                if (!asset && (!hasDll || Programs.Contains(Path.GetExtension(r)))) return null;
                var root = Path.GetFullPath(Path.Combine(temp, asset ? Assets : Dlls)) + Path.DirectorySeparatorChar;
                var target = Path.GetFullPath(Path.Combine(root, r));
                return target.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? target
                    : throw new LauncherException("Cette archive est suspecte. Rien n'a été installé.");
            }

            void Write(string target, Stream input)
            {
                using (input)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    using var output = File.Create(target);
                    var buffer = new byte[1 << 17];
                    for (int n; (n = input.Read(buffer)) > 0;)
                    {
                        if ((size += n) > MaxSize) throw new LauncherException("Cette archive est anormalement grosse. Rien n'a été installé.");
                        output.Write(buffer, 0, n);
                    }
                }
            }
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Supprime les mods qu'aucun modpack n'utilise plus.</summary>
    public void Prune(GameDef game, IEnumerable<ModRef> used)
    {
        if (!Directory.Exists(GameDir(game))) return;
        var keep = used.Select(m => Dir(game, m)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var d in Directory.GetDirectories(GameDir(game)).Where(d => !keep.Contains(d)))
            try { Directory.Delete(d, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static string? Clean(string? key)
    {
        var s = key?.Replace('\\', '/').TrimStart('/');
        return string.IsNullOrEmpty(s) || s.StartsWith("__MACOSX/", StringComparison.Ordinal) ? null : s;
    }

    private static string? Relative(string? key, string root) =>
        Clean(key) is { } s && s.StartsWith(root, StringComparison.OrdinalIgnoreCase) && s.Length > root.Length ? s[root.Length..] : null;

    private static T Guard<T>(Func<T> action)
    {
        try { return action(); }
        catch (Exception e) when (e is SharpCompressException or InvalidOperationException or NotSupportedException
            or System.Security.Cryptography.CryptographicException or IndexOutOfRangeException or ArgumentException or InvalidDataException or EndOfStreamException)
        {
            throw new LauncherException("Cette archive est abîmée, protégée ou d'un format inconnu.", e);
        }
    }
}
