using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace SeamlessLauncher.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly Sandbox _box = new();
    private readonly ModInstaller _installer;
    private static GameDef Er => Games.EldenRing;
    public CoreTests() => _installer = new ModInstaller(_box.Paths);
    public void Dispose() => _box.Dispose();

    [Fact] public void Trouve_les_jeux_dans_une_autre_bibliotheque()
    {
        Assert.EndsWith(@"er jeu\Game", _box.Dir(Er));
        Assert.EndsWith(@"ds3 jeu\Game", _box.Dir(Games.DarkSouls3));
        Assert.EndsWith("dsr jeu", _box.Dir(Games.DarkSoulsRemastered));
        Assert.Null(SteamLocator.FindGame(null, Er));
    }

    [Fact] public void Le_dossier_choisi_peut_etre_la_racine_ou_Game()
    {
        var game = _box.Dir(Er);
        Assert.Equal(game, SteamLocator.ResolveModDir(game, Er));
        Assert.Equal(game, SteamLocator.ResolveModDir(Path.GetDirectoryName(game)!, Er));
        Assert.Null(SteamLocator.ResolveModDir(_box.Root, Er));
    }

    [Fact] public void Le_mot_de_passe_ne_change_que_sa_ligne()
    {
        var text = ModIni.Set(Sandbox.Ini, "cooppassword", "a$1-b");
        Assert.Equal(Sandbox.Ini.Replace("cooppassword = ", "cooppassword = a$1-b"), text);
        Assert.Equal("a$1-b", ModIni.Get(text, "cooppassword"));
        Assert.Throws<LauncherException>(() => ModIni.Set("[X]\r\n", "cooppassword", "a"));
    }

    [Theory, InlineData("", false), InlineData("été", false), InlineData("a b", false), InlineData("a;b", false), InlineData("braise-47", true)]
    public void Verifie_le_mot_de_passe(string pw, bool ok) => Assert.Equal(ok, ModIni.CheckPassword(pw) is null);

    [Fact] public void Les_mots_de_passe_generes_sont_valides() =>
        Assert.All(Enumerable.Range(0, 500), _ => Assert.Null(ModIni.CheckPassword(Secrets.Generate())));

    [Theory, InlineData(""), InlineData("Seamless Co-op/")]
    public void Installe_quel_que_soit_le_dossier_du_zip(string prefix)
    {
        foreach (var g in Games.All)
        {
            _installer.Install(g, _box.Dir(g), _box.Zip(g, g.Id + ".zip", prefix), "secret-1", true);
            Assert.True(ModInstaller.IsInstalled(g, _box.Dir(g)));
            Assert.Equal(g.UsesPassword ? "secret-1" : null, ModIni.Get(ModIni.Load(_box.IniPath(g)), "cooppassword"));
            Assert.Equal("jeu", File.ReadAllText(Path.Combine(_box.Dir(g), g.ExeName)));
        }
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_box.Paths.Data, "Temp")));
    }

    [Fact] public void La_mise_a_jour_garde_les_reglages_et_retire_les_vieux_fichiers()
    {
        var dir = _box.Dir(Er);
        _installer.Install(Er, dir, _box.Zip(Er, "1.zip"), "un", false);
        File.WriteAllText(_box.IniPath(Er), File.ReadAllText(_box.IniPath(Er)).Replace("allow_invaders = 1", "allow_invaders = 0"));
        File.WriteAllText(Path.Combine(dir, "SeamlessCoop", "vieux.dll"), "x");

        _installer.Install(Er, dir, _box.Zip(Er, "2.zip", dll: "v2", ini: Sandbox.Ini + "nouveau = 5\r\n"), "deux", false);

        var ini = ModIni.Load(_box.IniPath(Er));
        Assert.Equal("0", ModIni.Get(ini, "allow_invaders"));
        Assert.Equal("5", ModIni.Get(ini, "nouveau"));
        Assert.Equal("deux", ModIni.Get(ini, "cooppassword"));
        Assert.Equal("v2", File.ReadAllText(Path.Combine(dir, "SeamlessCoop", "mod.dll")));
        Assert.False(File.Exists(Path.Combine(dir, "SeamlessCoop", "vieux.dll")));
        Assert.Single(Directory.GetFiles(_box.Paths.Data, "vieux.dll", SearchOption.AllDirectories));
    }

    [Fact] public void Un_fichier_verrouille_remet_l_ancien_mod()
    {
        var dir = _box.Dir(Er);
        _installer.Install(Er, dir, _box.Zip(Er, "1.zip"), "un", false);
        using (File.Open(Path.Combine(dir, Er.LauncherExe), FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Contains("a été remis", Assert.Throws<LauncherException>(() => _installer.Install(Er, dir, _box.Zip(Er, "2.zip", dll: "v2"), "deux", false)).Message);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(dir, "SeamlessCoop", "mod.dll")));
        Assert.Equal("launcher v1", File.ReadAllText(Path.Combine(dir, Er.LauncherExe)));
        Assert.Equal("un", ModIni.Get(ModIni.Load(_box.IniPath(Er)), "cooppassword"));
    }

    [Theory, InlineData("../../evil.txt"), InlineData("eldenring.exe")]
    public void Refuse_un_zip_dangereux(string extra)
    {
        Assert.Throws<LauncherException>(() => _installer.Install(Er, _box.Dir(Er), _box.Zip(Er, extra: extra), "un", false));
        Assert.False(ModInstaller.IsInstalled(Er, _box.Dir(Er)));
        Assert.Equal("jeu", File.ReadAllText(Path.Combine(_box.Dir(Er), Er.ExeName)));
        Assert.Empty(Directory.GetFiles(_box.Root, "evil.txt", SearchOption.AllDirectories));
    }

    [Fact] public void Refuse_le_mod_d_un_autre_jeu() =>
        Assert.Throws<LauncherException>(() => _installer.Install(Er, _box.Dir(Er), _box.Zip(Games.DarkSouls3), "un", false));

    [Fact] public void Copie_les_sauvegardes_et_n_en_garde_que_dix()
    {
        var save = Path.Combine(_box.Paths.SaveDir(Er), "7656", "ER0000.sl2");
        Sandbox.Write(save, "partie");
        var zip = _box.Zip(Er);
        Assert.False(_installer.Install(Games.DarkSouls2, _box.Dir(Games.DarkSouls2), _box.Zip(Games.DarkSouls2, "2.zip"), "un", true));
        for (var i = 0; i < 12; i++) _installer.Install(Er, _box.Dir(Er), zip, "un", true);
        Assert.Equal(10, Directory.GetFiles(Path.Combine(_box.Paths.Data, "Sauvegardes", "er")).Length);
        Assert.Equal("partie", File.ReadAllText(save));
    }

    [Fact] public void Sauvegarde_illisible_rien_n_est_installe()
    {
        var save = Path.Combine(_box.Paths.SaveDir(Er), "ER0000.sl2");
        Sandbox.Write(save, "partie");
        using var _ = File.Open(save, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Throws<LauncherException>(() => _installer.Install(Er, _box.Dir(Er), _box.Zip(Er), "un", true));
        Assert.False(ModInstaller.IsInstalled(Er, _box.Dir(Er)));
    }

    [Fact] public void Repere_le_bon_zip_seulement_une_fois_complet()
    {
        var since = DateTime.UtcNow.AddSeconds(-5);
        var g = Games.DarkSouls3;
        var bytes = File.ReadAllBytes(_box.Zip(g));
        var target = Path.Combine(_box.Paths.Downloads, "nom quelconque.zip");
        File.Copy(_box.Zip(Er, "er.zip"), Path.Combine(_box.Paths.Downloads, "er.zip"));
        File.WriteAllBytes(target, bytes[..(bytes.Length / 2)]);
        Assert.Null(DownloadWatcher.Find(_box.Paths.Downloads, g, since));
        File.WriteAllBytes(target, bytes);
        Assert.Equal(target, DownloadWatcher.Find(_box.Paths.Downloads, g, since));
        Assert.Null(DownloadWatcher.Find(_box.Paths.Downloads, g, DateTime.UtcNow.AddMinutes(1)));
    }

    [Fact] public void Lit_les_versions_publiees()
    {
        Assert.Equal("0.11", ModSource.ParseVersionFile("0.10 0\r\n>0.11 1\r\n"));
        Assert.Throws<LauncherException>(() => ModSource.ParseVersionFile("404"));
        var r = ModSource.ParseRelease(JsonSerializer.Deserialize<JsonElement>(
            """{"tag_name":"v2.0.3","assets":[{"name":"a.txt","browser_download_url":"n"},{"name":"b.zip","digest":"sha256:ab","browser_download_url":"u"}]}"""), Er);
        Assert.Equal(new LatestMod("2.0.3", "u", "ab"), r);

        // Armored Core VI : GitHub ne donne pas d'empreinte, celle relevée à la main ne vaut que pour ce zip précis.
        var ac = Games.ArmoredCore6;
        var url = Assert.Single(ac.KnownHashes).Key;
        LatestMod Ac(string u) => ModSource.ParseRelease(JsonSerializer.Deserialize<JsonElement>(
            $$"""{"tag_name":"v1","assets":[{"name":"b.zip","digest":null,"browser_download_url":"{{u}}"}]}"""), ac);
        Assert.Equal(ac.KnownHashes[url], Ac(url).Sha256);
        Assert.Null(Ac(url + "x").Sha256);
    }

    private sealed class Reply(byte[] body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
    }

    [Fact] public async Task Verifie_l_empreinte_du_telechargement()
    {
        byte[] body = [1, 2, 3];
        var source = new ModSource(new Reply(body));
        var target = Path.Combine(_box.Root, "t.zip");
        const string url = "https://github.com/x";
        await source.DownloadAsync(new("1", url, Convert.ToHexString(SHA256.HashData(body))), target, null, default);
        Assert.Equal(body, File.ReadAllBytes(target));
        await Assert.ThrowsAsync<LauncherException>(() => source.DownloadAsync(new("1", url, "00"), target, null, default));
        Assert.False(File.Exists(target));
        await Assert.ThrowsAsync<LauncherException>(() => source.DownloadAsync(new("1", url), target, null, default));
        await Assert.ThrowsAsync<LauncherException>(() => source.DownloadAsync(new("1", "https://example.com/x", "00"), target, null, default));
    }
}
