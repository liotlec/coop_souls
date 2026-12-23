using System.IO.Compression;

namespace SeamlessLauncher.Core;

public sealed class ModInstaller(AppPaths paths)
{
    private const long MaxSize = 1L << 30;
    private const int KeptSaves = 10, KeptMods = 2;

    public static bool IsInstalled(GameDef game, string dir) =>
        File.Exists(Path.Combine(dir, game.LauncherExe)) && FindIni(game, dir) is not null;

    public static string? FindIni(GameDef game, string dir)
    {
        string[] usual = [Path.Combine(dir, game.ModFolder, game.IniName), Path.Combine(dir, game.IniName)];
        return usual.FirstOrDefault(File.Exists);
    }

    /// <summary>La DLL du mod porte le nom de son fichier de réglages : ersc_settings.ini → ersc.dll.</summary>
    public static string FindDll(GameDef game, string dir)
    {
        var dll = Path.Combine(dir, game.ModFolder, game.IniName.Replace("_settings.ini", ".dll"));
        return File.Exists(dll) ? dll : throw new LauncherException($"{Path.GetFileName(dll)} est introuvable. Réinstalle Seamless Co-op.");
    }

    /// <summary>Change si quelqu'un remplace le mod sans passer par le launcher.</summary>
    public static string Fingerprint(GameDef game, string dir)
    {
        var files = new[] { Path.Combine(dir, game.LauncherExe) }.AsEnumerable();
        var mod = Path.Combine(dir, game.ModFolder);
        if (Directory.Exists(mod)) files = files.Concat(Directory.EnumerateFiles(mod, "*.dll").Order());
        return string.Join("|", files.Where(File.Exists).Select(f => new FileInfo(f))
            .Select(f => $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"));
    }

    public static void WritePassword(GameDef game, string dir, string password)
    {
        if (!game.UsesPassword) return;
        if (ModIni.CheckPassword(password) is { } reason) throw new LauncherException(reason);
        var ini = FindIni(game, dir) ?? throw new LauncherException($"{game.IniName} est introuvable. Réinstalle le mod.");
        ModIni.Save(ini, ModIni.Set(ModIni.Load(ini), ModIni.PasswordKey, password));
    }

    /// <summary>Vrai si ce zip est complet et contient le mod de ce jeu.</summary>
    public static bool IsModArchive(string zip, GameDef game)
    {
        try
        {
            using var stream = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            return FindPrefix(archive, game) is not null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Renvoie faux si une copie des parties était demandée mais qu'il n'y en avait aucune.</summary>
    public bool Install(GameDef game, string dir, string zip, string password, bool backupSaves)
    {
        if (game.UsesPassword && ModIni.CheckPassword(password) is { } reason) throw new LauncherException(reason);
        if (!File.Exists(Path.Combine(dir, game.ExeName)))
            throw new LauncherException("Le dossier du jeu a changé. Relance le launcher.");

        var staging = Path.Combine(paths.Data, "Temp", Guid.NewGuid().ToString("N"));
        try
        {
            Extract(zip, game, staging);
            var ini = FindIni(game, staging) ?? throw new LauncherException($"Ce zip ne contient pas {game.IniName}.");
            var text = ModIni.Load(ini);
            if (FindIni(game, dir) is { } oldIni) text = ModIni.Merge(text, ModIni.Load(oldIni));
            if (game.UsesPassword) text = ModIni.Set(text, ModIni.PasswordKey, password);
            ModIni.Save(ini, text);

            var saved = !backupSaves || BackupSaves(game);
            Replace(game, dir, staging);
            return saved;
        }
        finally { TryDelete(staging); }
    }

    private static string? FindPrefix(ZipArchive archive, GameDef game)
    {
        var entry = archive.Entries.FirstOrDefault(e => e.Name.Equals(game.LauncherExe, StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        var path = entry.FullName.Replace('\\', '/');
        return path[..(path.LastIndexOf('/') + 1)];
    }

    private static void Extract(string zip, GameDef game, string staging)
    {
        using var archive = ZipFile.OpenRead(zip);
        var prefix = FindPrefix(archive, game) ?? throw new LauncherException($"Ce zip n'est pas le mod Seamless Co-op de {game.Name}.");
        var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        long size = 0;
        Directory.CreateDirectory(root);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/') || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var target = Path.GetFullPath(Path.Combine(root, name[prefix.Length..]));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || (size += entry.Length) > MaxSize)
                throw new LauncherException("Ce zip est suspect. Rien n'a été installé.");
            if (target.Equals(root + game.ExeName, StringComparison.OrdinalIgnoreCase))
                throw new LauncherException("Ce zip remplacerait le jeu lui-même. Rien n'a été installé.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target);
        }
    }

    /// <summary>Copie l'ancien mod à l'abri, met le nouveau, et remet l'ancien si quelque chose échoue.</summary>
    private void Replace(GameDef game, string dir, string staging)
    {
        var files = Directory.GetFiles(staging, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(staging, f)).ToList();
        var store = Path.Combine(paths.Data, "Anciens mods", game.Id);
        var old = UniquePath(store, "");
        var modDir = Path.Combine(dir, game.ModFolder);

        var previous = files.Where(f => File.Exists(Path.Combine(dir, f))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(modDir))
            previous.UnionWith(Directory.EnumerateFiles(modDir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f)));
        foreach (var f in previous) Copy(Path.Combine(dir, f), Path.Combine(old, f));

        try
        {
            if (Directory.Exists(modDir)) Directory.Delete(modDir, true);
            foreach (var f in files) Copy(Path.Combine(staging, f), Path.Combine(dir, f));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Chaque fichier est traité à part : un seul fichier verrouillé ne doit pas empêcher de remettre les autres.
            var restored = true;
            foreach (var f in files.Where(f => !previous.Contains(f))) restored &= Try(() => File.Delete(Path.Combine(dir, f)));
            foreach (var f in previous)
            {
                var (kept, target) = (Path.Combine(old, f), Path.Combine(dir, f));
                if (!Same(kept, target)) restored &= Try(() => Copy(kept, target));
            }
            if (!restored)
                throw new LauncherException($"L'installation a échoué et l'ancien mod n'a pas pu être remis en entier. Il est gardé dans {old}.", e);
            throw new LauncherException("Impossible d'écrire dans le dossier du jeu. Ferme le jeu et réessaie. L'ancien mod a été remis.", e);
        }
        if (Directory.Exists(store)) Prune(Directory.GetDirectories(store), KeptMods, d => Directory.Delete(d, true));
    }

    private bool BackupSaves(GameDef game)
    {
        var source = paths.SaveDir(game);
        if (!Directory.Exists(source) || !Directory.EnumerateFileSystemEntries(source).Any()) return false;
        var store = Path.Combine(paths.Data, "Sauvegardes", game.Id);
        Directory.CreateDirectory(store);
        var zip = UniquePath(store, ".zip");
        try { ZipFile.CreateFromDirectory(source, zip); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            File.Delete(zip);
            throw new LauncherException("Tes sauvegardes n'ont pas pu être copiées, donc rien n'a été installé. Ferme le jeu et réessaie.", e);
        }
        Prune(Directory.GetFiles(store, "*.zip"), KeptSaves, File.Delete);
        return true;
    }

    private static string UniquePath(string store, string ext)
    {
        var stem = Path.Combine(store, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff"));
        var path = stem + ext;
        for (var i = 2; Path.Exists(path); i++) path = $"{stem}_{i}{ext}";
        return path;
    }

    private static void Prune(string[] items, int keep, Action<string> delete)
    {
        foreach (var item in items.OrderDescending(StringComparer.Ordinal).Skip(keep))
            try { delete(item); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static bool Same(string a, string b) =>
        File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length && File.GetLastWriteTimeUtc(a) == File.GetLastWriteTimeUtc(b);

    private static bool Try(Action action)
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        File.Copy(from, to, true);
    }

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
