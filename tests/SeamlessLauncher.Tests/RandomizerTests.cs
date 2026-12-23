namespace SeamlessLauncher.Tests;

/// <summary>Les fichiers imitent ceux que les randomizers écrivent, d'après leur code source public.</summary>
public sealed class RandomizerTests : IDisposable
{
    private readonly Sandbox _box = new();
    private readonly FakeHost _host = new();
    private readonly MainViewModel _vm;
    private string _copied = "";

    public RandomizerTests() => _vm = Create(_box, _host, t => _copied = t);
    public void Dispose() => _box.Dispose();

    private static MainViewModel Create(Sandbox box, FakeHost host, Action<string> copy)
    {
        var installer = new ModInstaller(box.Paths);
        foreach (var g in new[] { Games.EldenRing, Games.DarkSouls3, Games.DarkSouls2 })
            installer.Install(g, box.Dir(g), box.Zip(g, Guid.NewGuid() + ".zip"), "x", false);
        var vm = new MainViewModel(box.Paths, new FakeSource(box), host)
            { PollEvery = TimeSpan.FromMilliseconds(20), StartTimeout = TimeSpan.FromMinutes(1), CopyText = t => { copy(t); return true; } };
        foreach (var g in vm.Games.Where(g => g.Phase != Phase.NotInstalled))
        {
            var state = vm.Settings.Game(g.Def.Id);
            (state.Version, state.Fingerprint) = ("2.0.3", ModInstaller.Fingerprint(g.Def, g.Dir!));
        }
        return vm;
    }

    private static void Show(MainViewModel vm, GameDef g) => vm.Game = vm.Games.Single(x => x.Def == g);
    private static string Home(Sandbox box, GameDef g) => g == Games.DarkSouls2 ? Path.Combine(box.Dir(g), "randomizer")
        : Path.Combine(box.Paths.Data, "Randomizer", g.Id, "randomizer");

    internal static string Zip(Sandbox box, GameDef g, string name, string content = "v1") => box.Mod(name, [
        "randomizer/" + g.Randomizer!.Exes[0] + "=" + content,
        .. g == Games.DarkSouls2 ? ["dinput8.dll=chargeur", "ds2s_memfix.dll=memoire", "modengine.ini", "randomizer/data/base.param=x"] : new[]
        {
            "randomizer/dist/ModEngine/modengine2_launcher.exe=x", "randomizer/dll/RandomizerCrashFix.dll=x", "randomizer/dll/RandomizerHelper.dll=x",
        }]);

    private static async Task Install(MainViewModel vm, Sandbox box, string zip)
    {
        var work = vm.Randomizer.DownloadAsync();
        Assert.True(vm.Randomizer.IsWaiting, vm.Randomizer.Message);
        File.Copy(zip, Path.Combine(box.Paths.Downloads, Path.GetFileName(zip)), true);
        await work.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(vm.Randomizer.IsInstalled, vm.Randomizer.Message);
    }

    /// <summary>Ce que fait le randomizer quand on clique sur Randomize.</summary>
    internal static void Mix(Sandbox box, GameDef g, string seed = "12345", string hash = "00777", string options = "crashfix enemy item v14 bias:20", string extra = "")
    {
        var home = Home(box, g);
        string Json(string p) => "\"" + p.Replace("\\", "\\\\") + "\"";
        Sandbox.Write(Path.Combine(home, "spoiler_logs", $"{DateTime.Now:yyyy-MM-dd_HH.mm.ss}_log_{seed}_{hash}.txt"),
            $"Options and seed: {options} seed:{seed}\r\nVersion: v0.13.1\r\n\r\nCtrl+F 'Hints' to see hints\r\n{extra}\r\n" + string.Concat(Enumerable.Repeat("\r\n", 50)) + "-- Boss placements\r\n");
        Sandbox.Write(Path.Combine(home, g.Randomizer!.LaunchFile),
            $"# <hash>x</hash>\r\n[modengine]\r\ndebug = false\r\nexternal_dlls = [\r\n    {Json(Path.Combine(home, "dll", "RandomizerCrashFix.dll"))},\r\n    {Json(Path.Combine(home, "dll", "RandomizerHelper.dll"))},\r\n]\r\n" +
            $"[extension.mod_loader]\r\nenabled = true\r\nloose_params = false\r\nmods = [\r\n    {{ enabled = true, name = \"randomizer\", path = {Json(home)} }},\r\n]\r\n");
    }

    [Fact] public async Task Elden_Ring_s_installe_se_melange_et_se_lance_avec_le_modpack()
    {
        await _vm.StartAsync();
        await Install(_vm, _box, Zip(_box, Games.EldenRing, "Elden Ring Randomizer-428-v0-13-1-1766000000.zip"));
        Assert.Contains("eldenring/mods/428", Assert.Single(_host.Urls));
        Assert.True(_vm.Randomizer.Enabled);
        Assert.Contains("mélange à faire", _vm.Line);

        await _vm.RunMainAsync();
        Assert.Contains("Le mélange n'est pas fait", _vm.Line);
        Assert.Empty(_host.Started);

        _vm.Randomizer.Open.Execute(null);
        Assert.EndsWith("EldenRingRandomizer.exe", Assert.Single(_host.Started));
        Mix(_box, Games.EldenRing);
        _vm.PollGames();
        Assert.Contains("graine 12345", _vm.Line);

        // Deux mods qui se chevauchent : le dernier du modpack doit l'emporter, le randomizer passe devant tout.
        _vm.Mods.NewPack.Execute(null);
        foreach (var name in new[] { "premier.zip", "second.zip" })
        {
            var file = _box.Mod(name, "parts/a.dcx=" + name, name[..3] + ".dll=" + name);
            _vm.Mods.PickArchive = _ => file;
            await _vm.Mods.AddModAsync();
        }
        _host.Started.Clear();
        _vm.Group.Password = "mot-de-passe";
        await _vm.RunMainAsync();
        var started = Assert.Single(_host.Started);
        Assert.Contains("modengine2_launcher.exe -t er -p " + Path.Combine(_box.Dir(Games.EldenRing), "eldenring.exe") + " -c ", started);
        Assert.Equal("mot-de-passe", ModIni.Get(ModIni.Load(_box.IniPath(Games.EldenRing)), "cooppassword"));
        var toml = File.ReadAllText(Path.Combine(_box.Paths.Data, "Profils", "er-randomizer.toml"));
        int At(string s) { var i = toml.IndexOf(s, StringComparison.Ordinal); Assert.True(i >= 0, s + "\n" + toml); return i; }
        Assert.True(At("RandomizerCrashFix.dll") < At("ersc.dll") && At("ersc.dll") < At("mod_loader"));
        At("pre.dll"); At("sec.dll");
        Assert.Contains(@"\\Randomizer\\er\\randomizer"" }", toml.Split("name = \"mod0\"")[1].Split('\n')[0]);
        string Hash(int i) => _vm.Mods.Pack!.Mods[i].Hash;
        Assert.True(toml.LastIndexOf(Hash(1), StringComparison.Ordinal) < toml.LastIndexOf(Hash(0), StringComparison.Ordinal));
        Assert.Equal(3, toml.Split("enabled = true, name").Length - 1);

        // Décoché, le jeu repart normalement.
        _host.Running.Add("eldenring"); _vm.PollGames(); _host.Running.Clear(); _vm.PollGames();
        _host.Started.Clear();
        _vm.Randomizer.Enabled = false;
        await _vm.RunMainAsync();
        Assert.Contains("me3.exe", Assert.Single(_host.Started));
    }

    /// <summary>Lit le réglage « Exe » comme le fait .NET : valeur par défaut du programme, puis choix du joueur s'il existe.</summary>
    private string? ReadExe(string config, string? saved = null)
    {
        var map = new System.Configuration.ExeConfigurationFileMap { ExeConfigFilename = config };
        map.RoamingUserConfigFilename = map.LocalUserConfigFilename = saved ?? Path.Combine(_box.Root, "aucun.config");
        var read = System.Configuration.ConfigurationManager.OpenMappedExeConfiguration(map, System.Configuration.ConfigurationUserLevel.PerUserRoamingAndLocal);
        var section = Assert.IsType<System.Configuration.ClientSettingsSection>(read.GetSectionGroup("userSettings")!.Sections["RandomizerCommon.Properties.Settings"]);
        return section.Settings.Get("Exe")?.Value.ValueXml.InnerText;
    }

    [Fact] public async Task Le_randomizer_s_ouvre_avec_le_chemin_du_jeu()
    {
        await _vm.StartAsync();
        foreach (var g in new[] { Games.EldenRing, Games.DarkSouls3 })
        {
            Show(_vm, g);
            await Install(_vm, _box, Zip(_box, g, $"Randomizer-{g.Randomizer!.NexusId}-1-1766000000.zip"));
            var exe = Path.Combine(Home(_box, g), g.Randomizer.Exes[0]);
            var (first, second) = (Path.ChangeExtension(exe, ".dll.config"), exe + ".config");
            // Un fichier fourni avec le randomizer est complété, pas remplacé.
            File.WriteAllText(first, "<?xml version=\"1.0\"?><configuration><runtime><x /></runtime></configuration>");
            var expected = Path.Combine(_box.Dir(g), g.ExeName);
            for (var i = 0; i < 2; i++)
            {
                _vm.Randomizer.Open.Execute(null);
                Assert.Equal(expected, ReadExe(first));
                Assert.Equal(expected, ReadExe(second));
            }
            Assert.Contains("<x />", File.ReadAllText(first));
            Assert.Equal(1, File.ReadAllText(first).Split("<setting ").Length - 1);

            // Ce que le joueur a choisi lui-même dans le randomizer passe devant.
            var saved = Path.Combine(_box.Root, g.Id + "-user.config");
            File.WriteAllText(saved, "<configuration><userSettings><RandomizerCommon.Properties.Settings><setting name=\"Exe\" serializeAs=\"String\"><value>D:\\choix.exe</value></setting></RandomizerCommon.Properties.Settings></userSettings></configuration>");
            Assert.Equal(@"D:\choix.exe", ReadExe(first, saved));

            // Un fichier illisible n'empêche pas d'ouvrir le randomizer.
            File.WriteAllText(first, "<oups");
            var opened = _host.Started.Count;
            _vm.Randomizer.Open.Execute(null);
            Assert.Equal(opened + 1, _host.Started.Count);
            Assert.Equal("<oups", File.ReadAllText(first));
        }
    }

    [Fact] public async Task L_option_me3_du_randomizer_est_comprise()
    {
        await _vm.StartAsync();
        await Install(_vm, _box, Zip(_box, Games.EldenRing, "r.zip"));
        Mix(_box, Games.EldenRing);
        var home = Home(_box, Games.EldenRing);
        File.Delete(Path.Combine(home, Games.EldenRing.Randomizer!.LaunchFile));
        File.WriteAllText(Path.Combine(home, "randomizer-launcher.me3"),
            $"profileVersion = \"v1\"\r\n\r\n[[natives]]\r\npath = '''{Path.Combine(home, "dll", "RandomizerCrashFix.dll")}'''\r\n\r\n[[packages]]\r\nid = \"randomizer\"\r\npath = '''{home}'''\r\n\r\n[[supports]]\r\ngame = \"elden-ring\"\r\n");
        _vm.PollGames();
        await _vm.RunMainAsync();
        var toml = File.ReadAllText(Path.Combine(_box.Paths.Data, "Profils", "er-randomizer.toml"));
        Assert.Contains("RandomizerCrashFix.dll", toml);
        Assert.Contains(home.Replace("\\", "\\\\") + "\" }", toml);
    }

    [Fact] public async Task Un_ami_reproduit_le_meme_melange()
    {
        await _vm.StartAsync();
        var zip = Zip(_box, Games.EldenRing, "rando.zip");
        await Install(_vm, _box, zip);
        Mix(_box, Games.EldenRing, options: "customenemy enemy item v14 bias:20", extra: "\r\n-- Enemy preset\r\nBasic:\r\n  Pool: \"été\"\r\n");
        _vm.PollGames();
        _vm.Randomizer.CopyCode.Execute(null);
        var code = _copied;
        Assert.StartsWith("SEAMLESSR1-", code);
        Assert.DoesNotContain(_vm.Group.Password, code);

        using var box = new Sandbox();
        var (host, clip) = (new FakeHost(), "");
        var friend = Create(box, host, t => clip = t);
        await friend.StartAsync();
        Show(friend, Games.ArmoredCore6);
        friend.Randomizer.CodeText = "Tiens : " + code[..40] + "\r\n" + code[40..];
        var import = friend.Randomizer.ImportAsync();
        Assert.Equal(Games.EldenRing, friend.Game.Def);
        // Une autre version du randomizer ne suffit pas.
        File.Copy(Zip(box, Games.EldenRing, "vieux.zip", "v0"), Path.Combine(box.Paths.Downloads, "vieux.zip"));
        await Task.Delay(150);
        Assert.False(friend.Randomizer.IsInstalled);
        File.Copy(zip, Path.Combine(box.Paths.Downloads, "rando.zip"));
        await import.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.EndsWith(".randomizeopt", clip);
        var options = File.ReadAllText(clip);
        Assert.Contains("Game: \"ER\"\nVersion: \"v0.13.1\"\nOptions: \"customenemy enemy item v14 bias:20 seed:12345\"\n", options);
        Assert.Contains("EnemyPreset: \"Basic:\\n  Pool: ", options);
        Assert.DoesNotContain("ItemPreset", options);
        Assert.EndsWith("EldenRingRandomizer.exe", Assert.Single(host.Started));

        Mix(box, Games.EldenRing, seed: "999");
        friend.PollGames();
        Assert.Contains("n'est pas celui de ton ami", friend.Randomizer.Message);
        await friend.RunMainAsync();
        Assert.Contains("n'est pas celui de ton ami", friend.Line);
        Directory.Delete(Path.Combine(Home(box, Games.EldenRing), "spoiler_logs"), true);
        Mix(box, Games.EldenRing);
        friend.PollGames();
        Assert.Contains("C'est celui de ton ami.", friend.Randomizer.MixText);
        host.Started.Clear();
        await friend.RunMainAsync();
        Assert.Contains("modengine2_launcher.exe", Assert.Single(host.Started));
    }

    [Fact] public async Task Dark_Souls_3_se_lance_sans_le_correctif_incompatible()
    {
        await _vm.StartAsync();
        Show(_vm, Games.DarkSouls3);
        await Install(_vm, _box, Zip(_box, Games.DarkSouls3, "ds3.zip"));
        Mix(_box, Games.DarkSouls3, options: "enemy item v4 20 12345 --preset Oops All");
        _vm.PollGames();
        await _vm.RunMainAsync();
        Assert.Contains("-t ds3 ", Assert.Single(_host.Started));
        var toml = File.ReadAllText(Path.Combine(_box.Paths.Data, "Profils", "ds3-randomizer.toml"));
        Assert.DoesNotContain("CrashFix", toml);
        Assert.Contains("RandomizerHelper.dll", toml);
        Assert.Contains("ds3sc.dll", toml);
        _host.Running.Add("DarkSoulsIII"); _vm.PollGames(); _host.Running.Clear(); _vm.PollGames();

        _vm.Randomizer.CopyCode.Execute(null);
        _vm.Randomizer.CodeText = _copied;
        await _vm.Randomizer.ImportAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal("Tu as déjà ce mélange. Tu peux jouer.", _vm.Randomizer.Message);
    }

    [Fact] public async Task Dark_Souls_2_ne_garde_le_chargeur_que_pendant_la_partie()
    {
        await _vm.StartAsync();
        Show(_vm, Games.DarkSouls2);
        var dir = _box.Dir(Games.DarkSouls2);
        var ini = Path.Combine(_box.Root, "src", "modengine.ini");
        var zip = _box.Mod("ds2.zip", "dinput8.dll=chargeur", "ds2s_memfix.dll=memoire", "randomizer/DS2SRandomizer.exe=x", "randomizer/data/base.param=x");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Update))
        using (var w = new StreamWriter(archive.CreateEntry("modengine.ini").Open())) w.Write("[online]\r\nblockNetworkAccess=1\r\n[files]\r\nmodOverrideDirectory=\"\\randomizer\"\r\n");
        await Install(_vm, _box, zip);
        Assert.False(File.Exists(Path.Combine(dir, "dinput8.dll")));

        var home = Path.Combine(dir, "randomizer");
        Assert.False(_vm.Randomizer.HasRun);
        Sandbox.Write(Path.Combine(home, "er_config.txt"), "#SEED 42\r\n#MB_SKE 0\r\n");
        Sandbox.Write(Path.Combine(home, "ir_config.txt"), "#SEED 43\r\n");
        await Task.Delay(30);
        Sandbox.Write(Path.Combine(home, "Param", "EnemyParam.param"), "x");
        _vm.PollGames();
        Assert.StartsWith("Graine 42/43,", _vm.Randomizer.MixText);

        await _vm.RunMainAsync();
        Assert.EndsWith("ds2sc_launcher.exe", Assert.Single(_host.Started));
        Assert.True(File.Exists(Path.Combine(dir, "dinput8.dll")));
        Assert.Equal("0", ModIni.Get(ModIni.Load(Path.Combine(dir, "modengine.ini")), "blockNetworkAccess"));
        _host.Running.Add("DarkSoulsII"); _vm.PollGames(); _host.Running.Clear(); _vm.PollGames();
        foreach (var f in new[] { "dinput8.dll", "ds2s_memfix.dll", "modengine.ini" }) Assert.False(File.Exists(Path.Combine(dir, f)), f);
        Assert.True(File.Exists(Path.Combine(home, "er_config.txt")));

        // Le chargeur d'un autre mod n'est ni écrasé ni supprimé.
        File.WriteAllText(Path.Combine(dir, "dinput8.dll"), "eclairage");
        await _vm.RunMainAsync();
        Assert.Contains("Un autre mod utilise déjà dinput8.dll", _vm.Line);
        _vm.Randomizer.Enabled = false;
        await _vm.RunMainAsync();
        Assert.Equal("eclairage", File.ReadAllText(Path.Combine(dir, "dinput8.dll")));
        _host.Running.Add("DarkSoulsII"); _vm.PollGames(); _host.Running.Clear(); _vm.PollGames();
        File.Delete(Path.Combine(dir, "dinput8.dll"));

        // Coller un code remplace les deux fichiers d'options, et l'ancien mélange ne compte plus.
        _vm.Randomizer.CopyCode.Execute(null);
        File.WriteAllText(Path.Combine(home, "er_config.txt"), "#SEED 7\n");
        _vm.PollGames();
        _vm.Randomizer.CodeText = _copied;
        await _vm.Randomizer.ImportAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.StartsWith("#SEED 42", File.ReadAllText(Path.Combine(home, "er_config.txt")));
        Assert.Contains("Ce n'est pas encore celui de ton ami.", _vm.Randomizer.MixText);
        await Task.Delay(30);
        File.WriteAllText(Path.Combine(home, "Param", "EnemyParam.param"), "y");
        _vm.PollGames();
        Assert.Contains("C'est celui de ton ami.", _vm.Randomizer.MixText);
    }

    [Fact] public async Task Changer_de_version_garde_l_ancienne_et_un_mauvais_zip_ne_casse_rien()
    {
        await _vm.StartAsync();
        await Install(_vm, _box, Zip(_box, Games.EldenRing, "a.zip"));
        Mix(_box, Games.EldenRing);
        // Le même zip, encore dans Téléchargements, ne doit pas effacer le mélange.
        await _vm.Randomizer.DownloadAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Contains("déjà cette version", _vm.Randomizer.Message);
        Assert.True(_vm.Randomizer.HasRun);
        File.Delete(Path.Combine(_box.Paths.Downloads, "a.zip"));
        var work = _vm.Randomizer.DownloadAsync();
        _vm.Randomizer.PickZip = g => _box.Mod("autre.zip", "parts/x.dcx");
        _vm.Randomizer.ChooseZip.Execute(null);
        await work.WaitAsync(TimeSpan.FromSeconds(10));
        for (var i = 0; i < 200 && !(_vm.Randomizer.IsIdle && _vm.Randomizer.Message.Contains("n'est pas")); i++) await Task.Delay(20);
        Assert.Contains("n'est pas le randomizer d", _vm.Randomizer.Message);
        Assert.True(_vm.Randomizer.HasRun);

        await Install(_vm, _box, Zip(_box, Games.EldenRing, "b.zip", "v2"));
        Assert.False(_vm.Randomizer.HasRun);
        Assert.True(File.Exists(Path.Combine(_box.Paths.Data, "Randomizer", "er.ancien", "randomizer", "EldenRingRandomizer.exe")));
        Assert.Empty(Directory.GetDirectories(Path.Combine(_box.Paths.Data, "Temp")));
    }

    [Fact] public void Un_code_abime_ou_d_un_autre_genre_est_refuse()
    {
        var archive = new ModRef(new string('a', 32), "Randomizer", "r.zip", 428, "");
        string Code(string run, params string[] parts) => RandomizerCode.Encode(Games.EldenRing, new(archive, "v1", run, parts));
        var (game, share) = RandomizerCode.Decode(Code("1_2", "enemy", "", ""));
        Assert.Equal((Games.EldenRing, "enemy", 428), (game, share.Parts[0], share.Archive.NexusId));
        void Refused(string code, string why) => Assert.Contains(why, Assert.Throws<LauncherException>(() => RandomizerCode.Decode(code)).Message);
        Refused(Code("1_2", "enemy", "", "")[..^3], "incomplet");
        Refused(PackCode.Encode(Games.EldenRing, new Modpack { Name = "x" }), "SEAMLESSR1-");
        Refused(Code(@"..\..\x", "enemy", "", ""), "illisible");
        Refused(Code("1_2", "enemy\nExtra: 1", "", ""), "illisible");
        Refused(Code("1_2", "enemy"), "illisible");
        Refused(Code("1_2", "", "", ""), "illisible");
    }
}
