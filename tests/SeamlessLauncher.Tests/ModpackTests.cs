namespace SeamlessLauncher.Tests;

public sealed class ModpackTests : IDisposable
{
    private readonly Sandbox _box = new();
    private readonly FakeHost _host = new();
    private readonly MainViewModel _vm;
    private ModsViewModel Mods => _vm.Mods;
    private static readonly GameDef Er = Games.EldenRing;

    public ModpackTests() => _vm = new(_box.Paths, new FakeSource(_box), _host) { PollEvery = TimeSpan.FromMilliseconds(20), StartTimeout = TimeSpan.Zero };
    public void Dispose() => _box.Dispose();

    private async Task Add(string file) { Mods.PickArchive = _ => file; await Mods.AddModAsync(); }
    private static ModRef Ref(string file, string root = "") => new(ModLibrary.Hash(file), "m", Path.GetFileName(file), 0, root);

    [Theory]
    [InlineData("Better Map-1234-1-0-2-1700000000.zip", "Better Map", 1234)]
    [InlineData("Better Map-1234-1-0-2-1700000000 (1).zip", "Better Map", 1234)]
    [InlineData("Glorious.Merchant.v1.0.6789.1.0.2026-11-16T00-00Z.AbCdEf.3.zip", "Glorious Merchant v1 0", 6789)]
    [InlineData("mon_mod-2.zip", "mon mod-2", 0)]
    public void Le_numero_Nexus_est_lu_dans_le_nom(string file, string name, int id) => Assert.Equal((name, id), NexusLinks.FromFileName(file));

    [Fact] public void Seul_un_lien_Nexus_du_bon_jeu_est_accepte()
    {
        Assert.Equal(12, NexusLinks.Parse(Er, " https://www.nexusmods.com/eldenring/mods/12?tab=files "));
        Assert.Equal(12, NexusLinks.Parse(Er, "12"));
        Assert.Equal(0, NexusLinks.Parse(Er, "https://www.nexusmods.com/darksouls3/mods/12"));
        Assert.Equal(0, NexusLinks.Parse(Er, "https://evil.example/eldenring/mods/12"));
        Assert.Equal(0, NexusLinks.Parse(Er, "-3"));
    }

    [Fact] public void Un_code_fait_l_aller_retour_meme_entoure_ou_coupe()
    {
        var pack = new Modpack { Name = "Soirée é 🎮", Mods = [new(new string('a', 32), "Un", "un.zip", 5, "x/"), new(new string('0', 32), "Deux", "deux.7z", 0, "")] };
        var code = PackCode.Encode(Er, pack);
        foreach (var text in new[] { code, $"tiens : {code} bon jeu", code.Insert(20, "\r\n").Insert(50, " ") })
        {
            var (game, read) = PackCode.Decode(text);
            Assert.Equal((Er, pack.Name), (game, read.Name));
            Assert.Equal(pack.Mods, read.Mods);
        }
    }

    [Fact] public void Un_mauvais_code_est_refuse_proprement()
    {
        var code = PackCode.Encode(Er, new Modpack { Name = "a", Mods = [new(new string('a', 32), "Un", "un.zip", 5, "")] });
        var flipped = code[..^3] + (code[^3] == 'A' ? 'B' : 'A') + code[^2..];
        foreach (var bad in new[] { "", "bonjour", "SEAMLESS1-", "SEAMLESS1-AAAA", code[..^4], flipped })
            Assert.Throws<LauncherException>(() => PackCode.Decode(bad));
        Assert.Throws<LauncherException>(() => PackCode.Decode(PackCode.Encode(Games.DarkSoulsRemastered, new Modpack { Name = "a" })));
    }

    [Fact] public void Les_variantes_et_les_archives_refusees_sont_reconnues()
    {
        Assert.Equal([""], ModLibrary.FindRoots(_box.Mod("a.zip", "regulation.bin", "lisez-moi.txt"), Er));
        Assert.Equal(["mod/"], ModLibrary.FindRoots(_box.Mod("b.zip", "mod/parts/a.dcx", "mod/regulation.bin"), Er));
        Assert.Equal(["Facile/", "Dur/"], ModLibrary.FindRoots(_box.Mod("c.zip", "Facile/regulation.bin", "Dur/regulation.bin"), Er));
        Assert.Throws<LauncherException>(() => ModLibrary.FindRoots(_box.Mod("d.zip", "notes.txt"), Er));
        Assert.Throws<LauncherException>(() => ModLibrary.FindRoots(_box.Mod("e.zip", "dinput8.dll", "mods/x.dll"), Er));
        Assert.Throws<LauncherException>(() => ModLibrary.FindRoots(_box.Zip(Er), Er));
        var broken = Path.Combine(_box.Root, "f.zip");
        File.WriteAllText(broken, "pas un zip");
        Assert.Throws<LauncherException>(() => ModLibrary.FindRoots(broken, Er));
    }

    [Fact] public void Rien_ne_sort_du_dossier_et_aucun_programme_n_est_garde()
    {
        var library = Mods.Library;
        var evil = _box.Mod("evil.zip", "parts/a.dcx", "parts/../../../../evil.txt");
        Assert.Throws<LauncherException>(() => library.Install(Er, Ref(evil), evil));
        Assert.False(library.Has(Er, Ref(evil)));
        Assert.Empty(Directory.GetFiles(_box.Root, "evil.txt", SearchOption.AllDirectories));

        var mixed = _box.Mod("mixed.zip", "x.dll", "x.ini", "setup.exe", "parts/a.dcx");
        library.Install(Er, Ref(mixed), mixed);
        var dir = Path.GetDirectoryName(library.AssetDir(Er, Ref(mixed)))!;
        Assert.Equal(["dll/x.dll", "dll/x.ini", "fichiers/parts/a.dcx"],
            Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(dir, f).Replace('\\', '/')).Order());
    }

    [Fact] public async Task Un_modpack_se_cree_se_partage_et_se_lance()
    {
        await _vm.StartAsync();
        await _vm.RunMainAsync();
        Mods.NewPack.Execute(null);
        var a = _box.Mod("Map-11-1-0-1700000000.zip", "map/a.dcx");
        var b = _box.Mod("Outil-22-1-0-1700000000.zip", "map/a.dcx", "outil.dll");
        await Add(a);
        await Add(b);
        await Add(b);
        Assert.Equal("Ce mod est déjà dans le modpack.", Mods.Message);
        _vm.Game = _vm.Games[1];
        Assert.False(Mods.HasMessage || Mods.HasPack);
        _vm.Game = _vm.Games[0];
        Assert.Equal(["Map", "Outil"], Mods.Rows.Select(r => r.Name));
        Assert.Contains("modifient le même fichier", Mods.Conflict);
        Assert.Contains("Modpack : Mon modpack", _vm.Line);

        var code = "";
        _vm.CopyText = t => { code = t; return true; };
        Mods.CopyCode.Execute(null);
        Assert.DoesNotContain(_vm.Group.Password, code);

        await _vm.RunMainAsync();
        Assert.Contains("me3.exe launch --profile", Assert.Single(_host.Started));
        var profile = File.ReadAllText(Path.Combine(_box.Paths.Data, "Profils", "er.me3"));
        Assert.True(profile.IndexOf("ersc.dll") < profile.IndexOf("outil.dll"));
        Assert.Contains("load_after = [{ id = \"mod-1\", optional = false }]", profile);

        // Chez un ami : mêmes mods, à télécharger.
        using var box = new Sandbox();
        var host = new FakeHost();
        var friend = new MainViewModel(box.Paths, new FakeSource(box), host) { PollEvery = TimeSpan.FromMilliseconds(20) };
        await friend.StartAsync();
        await friend.RunMainAsync();
        friend.Game = friend.Games[1];
        friend.Mods.CodeText = code;
        friend.Mods.Import.Execute(null);
        Assert.Equal(Er, friend.Game.Def);
        Assert.Equal(2, friend.Mods.Missing(Er).Count);
        await friend.RunMainAsync();
        Assert.Empty(host.Started);
        Assert.Contains("Il manque 2 mods", friend.Line);

        var download = friend.Mods.DownloadMissingAsync();
        File.Copy(a, Path.Combine(box.Paths.Downloads, "nom-quelconque.zip"));
        for (var i = 0; i < 200 && host.Urls.Count < 2; i++) await Task.Delay(20);
        File.WriteAllText(Path.Combine(box.Paths.Downloads, "Outil-22-2-0-1800000000.zip"), "autre version");
        for (var i = 0; i < 200 && !friend.Mods.Message.Contains("n'est pas la version"); i++) await Task.Delay(20);
        Assert.Contains("n'est pas la version", friend.Mods.Message);
        File.Copy(b, Path.Combine(box.Paths.Downloads, Path.GetFileName(b)));
        await download.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(["https://www.nexusmods.com/eldenring/mods/11?tab=files", "https://www.nexusmods.com/eldenring/mods/22?tab=files"], host.Urls);
        Assert.Empty(friend.Mods.Missing(Er));
        Assert.DoesNotContain("Il manque", friend.Line);
        await friend.RunMainAsync();
        Assert.Contains("me3.exe", Assert.Single(host.Started));

        friend.Mods.CodeText = code;
        friend.Mods.Import.Execute(null);
        Assert.Equal(2, friend.Mods.Packs.Count);
    }

    [Fact] public async Task Sans_mods_le_lanceur_Seamless_est_utilise_et_le_choix_est_garde()
    {
        await _vm.StartAsync();
        await _vm.RunMainAsync();
        Mods.NewPack.Execute(null);
        await Add(_box.Mod("a.zip", "parts/a.dcx"));
        Assert.True(Mods.Rows[0].HasNoLink);
        Mods.Rows[0].Link = "https://www.nexusmods.com/eldenring/mods/99";
        var again = new MainViewModel(_box.Paths, new FakeSource(_box), _host);
        Assert.Equal(99, Assert.Single(again.Mods.Pack!.Mods).NexusId);
        Assert.Empty(again.Mods.Missing(Er));

        Mods.Selected = Mods.Packs[0];
        await _vm.RunMainAsync();
        Assert.EndsWith("ersc_launcher.exe", Assert.Single(_host.Started));

        Mods.Selected = Mods.Packs[1];
        Mods.Rows[0].Remove.Execute(null);
        Assert.Empty(Directory.GetDirectories(Path.Combine(_box.Paths.Data, "Mods", "er")));
        Mods.DeletePack.Execute(null);
        Assert.Single(Mods.Packs);
    }

    [Fact] public async Task Un_fichier_date_juste_avant_l_attente_est_vu_mais_pas_un_ancien()
    {
        var file = _box.Mod("a.zip", "parts/a.dcx");
        var target = Path.Combine(_box.Paths.Downloads, "autre-nom.zip");
        File.Copy(file, target);
        var date = File.GetCreationTimeUtc(target);
        var wanted = new[] { Ref(file) };
        Task<(ModRef, string)> Wait(double seconds, CancellationToken ct) => DownloadWatcher.WaitModAsync(
            _box.Paths.Downloads, wanted, date.AddSeconds(seconds), TimeSpan.FromMilliseconds(20), (_, _) => { }, ct);

        Assert.Equal(target, (await Wait(0.05, default).WaitAsync(TimeSpan.FromSeconds(10))).Item2);
        using var stop = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Wait(60, stop.Token));
    }

    [Fact] public async Task Le_telechargement_peut_etre_arrete()
    {
        Mods.CodeText = PackCode.Encode(Er, new Modpack { Name = "x", Mods = [new(new string('a', 32), "Un", "un.zip", 5, "")] });
        Mods.Import.Execute(null);
        var download = Mods.DownloadMissingAsync();
        Assert.True(Mods.IsWaiting);
        Mods.Cancel.Execute(null);
        await download.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(("Téléchargement arrêté.", false, true), (Mods.Message, Mods.IsWaiting, Mods.IsIdle));
    }
}
