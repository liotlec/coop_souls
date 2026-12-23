using System.Text.RegularExpressions;

namespace SeamlessLauncher.Core;

public static partial class SteamLocator
{
    /// <summary>Dossier qui contient l'exécutable du jeu (celui où le mod s'installe), ou null.</summary>
    public static string? FindGame(string? steamRoot, GameDef game)
    {
        foreach (var library in Libraries(steamRoot))
        {
            var manifest = Path.Combine(library, "steamapps", $"appmanifest_{game.SteamAppId}.acf");
            if (!File.Exists(manifest)) continue;
            var m = InstallDir().Match(ReadShared(manifest));
            if (!m.Success) continue;
            var dir = ResolveModDir(Path.Combine(library, "steamapps", "common", Unescape(m.Groups[1].Value)), game);
            if (dir is not null) return dir;
        }
        return null;
    }

    /// <summary>Accepte la racine du jeu ou directement le dossier de l'exécutable.</summary>
    public static string? ResolveModDir(string dir, GameDef game)
    {
        var exe = Path.Combine(dir, game.ExePath);
        if (File.Exists(exe)) return Path.GetFullPath(Path.GetDirectoryName(exe)!);
        return File.Exists(Path.Combine(dir, game.ExeName)) ? Path.GetFullPath(dir) : null;
    }

    private static IEnumerable<string> Libraries(string? root)
    {
        if (string.IsNullOrEmpty(root)) yield break;
        yield return root;
        var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        foreach (Match m in LibraryPath().Matches(ReadShared(vdf)))
            yield return Unescape(m.Groups[1].Value);
    }

    private static string ReadShared(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    private static string Unescape(string s) => s.Replace(@"\\", @"\");

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")] private static partial Regex LibraryPath();
    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"")] private static partial Regex InstallDir();
}
