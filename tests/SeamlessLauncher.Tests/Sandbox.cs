using System.IO.Compression;

namespace SeamlessLauncher.Tests;

/// <summary>Une fausse installation de Steam dans un dossier temporaire.</summary>
public sealed class Sandbox : IDisposable
{
    public const string Ini = "[GAMEPLAY]\r\n; aide = commentaire\r\nallow_invaders = 1\r\n\r\n[PASSWORD]\r\n; Session password\r\ncooppassword = \r\n\r\n[SAVE]\r\nsave_file_extension = co2\r\n";
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "slt-" + Guid.NewGuid().ToString("N")[..8]);
    public AppPaths Paths { get; }

    public Sandbox()
    {
        Paths = AppPaths.Sandbox(Root);
        Directory.CreateDirectory(Paths.Downloads);
        var library = Path.Combine(Root, "Jeux été");
        Write(Path.Combine(Paths.SteamRoot!, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\"0\"\n{{\n\"path\"\t\t\"{library.Replace(@"\", @"\\")}\"\n}}\n}}");
        foreach (var g in Games.All)
        {
            Write(Path.Combine(library, "steamapps", $"appmanifest_{g.SteamAppId}.acf"), $"\"AppState\"\n{{\n\"installdir\"\t\t\"{g.Id} jeu\"\n}}");
            Write(Path.Combine(library, "steamapps", "common", g.Id + " jeu", g.ExePath), "jeu");
        }
    }

    public string Dir(GameDef g) => SteamLocator.FindGame(Paths.SteamRoot, g)!;
    public string IniPath(GameDef g) => Path.Combine(Dir(g), g.ModFolder, g.IniName);

    public string Zip(GameDef g, string name = "mod.zip", string prefix = "", string dll = "v1", string ini = Ini, string? extra = null)
    {
        var path = Path.Combine(Root, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        Add(prefix + g.LauncherExe, "launcher " + dll);
        Add(prefix + g.ModFolder + "/mod.dll", dll);
        Add(prefix + g.ModFolder + "/" + g.IniName.Replace("_settings.ini", ".dll"), dll);
        Add(prefix + g.ModFolder + "/" + g.IniName, g.UsesPassword ? ini : ini.Replace("cooppassword = ", ""));
        if (extra is not null) Add(extra, "x");
        return path;

        void Add(string n, string text) { using var w = new StreamWriter(zip.CreateEntry(n).Open()); w.Write(text); }
    }

    /// <summary>Une archive de mod quelconque : « chemin » ou « chemin=contenu ».</summary>
    public string Mod(string name, params string[] files)
    {
        var path = Path.Combine(Root, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var f in files)
        {
            var parts = f.Split('=');
            using var w = new StreamWriter(zip.CreateEntry(parts[0]).Open());
            w.Write(parts.Length > 1 ? parts[1] : name);
        }
        return path;
    }

    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    public void Dispose() => Directory.Delete(Root, true);
}

public sealed class FakeSource(Sandbox box) : IModSource
{
    public string Version = "2.0.3";
    public Exception? Fail;
    public GameDef Current = Games.EldenRing;
    public Task<LatestMod> GetLatestAsync(GameDef g, CancellationToken ct) =>
        Fail is null ? Task.FromResult(new LatestMod(Version, "u", "h")) : Task.FromException<LatestMod>(Fail);
    public Task DownloadAsync(LatestMod m, string target, IProgress<double>? p, CancellationToken ct)
    {
        if (m == Me3.Release)
        {
            using var zip = ZipFile.Open(target, ZipArchiveMode.Create);
            zip.CreateEntry("bin/me3.exe").Open().Dispose();
            return Task.CompletedTask;
        }
        File.Copy(box.Zip(Current, Guid.NewGuid() + ".zip", dll: m.Version), target);
        return Task.CompletedTask;
    }
}

public sealed class FakeHost : IGameHost
{
    public HashSet<string> Running = [];
    public List<string> Started = [], Urls = [];
    public bool IsRunning(string p) => Running.Contains(p);
    public void Start(string exe, string dir) => Started.Add(exe);
    public void StartHidden(string exe, IEnumerable<string> args, string dir) => Started.Add(exe + " " + string.Join(" ", args));
    public void OpenUrl(string url) => Urls.Add(url);
}
