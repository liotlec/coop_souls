using System.IO.Compression;
using System.Text;

namespace SeamlessLauncher.Core;

/// <summary>me3 (github.com/garyttierney/me3) charge Seamless Co-op et les mods sans modifier le jeu.</summary>
public sealed class Me3(AppPaths paths)
{
    // Version fixe et vérifiée : une nouvelle version de me3 doit être essayée avant d'être adoptée ici.
    public static readonly LatestMod Release = new("0.14.0",
        "https://github.com/garyttierney/me3/releases/download/v0.14.0/me3-windows-amd64.zip",
        "9b8f07c83a6afb97c1e5d6c31cd61090eec284b35c37ec98f3d61a7bcc632b52");

    private string Dir => Path.Combine(paths.Data, "me3", Release.Version);
    public string Exe => Path.Combine(Dir, "bin", "me3.exe");

    public async Task EnsureAsync(IModSource source, CancellationToken ct)
    {
        if (File.Exists(Exe)) return;
        var temp = Path.Combine(paths.Data, "Temp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var zip = Path.Combine(temp, "me3.zip");
            await source.DownloadAsync(Release, zip, null, ct);
            var files = Path.Combine(temp, "me3");
            await Task.Run(() => ZipFile.ExtractToDirectory(zip, files), ct);
            Directory.CreateDirectory(Path.GetDirectoryName(Dir)!);
            if (Directory.Exists(Dir)) Directory.Delete(Dir, true);
            Directory.Move(files, Dir);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Écrit le profil : Seamless Co-op d'abord, puis les mods dans l'ordre du modpack.</summary>
    public string WriteProfile(GameDef game, string gameDir, Modpack pack, ModLibrary library)
    {
        var text = new StringBuilder("profileVersion = \"v1\"\n\n[[supports]]\n").Append($"game = {Quote(game.Me3Id!)}\n");
        text.Append($"\n[[natives]]\npath = {Quote(ModInstaller.FindDll(game, gameDir))}\n");
        string? previous = null;
        for (var i = 0; i < pack.Mods.Count; i++)
        {
            var mod = pack.Mods[i];
            foreach (var dll in library.Natives(game, mod)) text.Append($"\n[[natives]]\npath = {Quote(dll)}\n");
            if (library.AssetDir(game, mod) is not { } assets) continue;
            var id = "mod-" + (i + 1);
            text.Append($"\n[[packages]]\nid = {Quote(id)}\npath = {Quote(assets)}\n");
            if (previous is not null) text.Append($"load_after = [{{ id = {Quote(previous)}, optional = false }}]\n");
            previous = id;
        }
        var file = Path.Combine(paths.Data, "Profils", game.Id + ".me3");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text.ToString());
        return file;
    }

    /// <summary>Texte entre guillemets, au format TOML.</summary>
    public static string Quote(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}
