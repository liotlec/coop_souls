namespace SeamlessLauncher.Tests;

public sealed class ViewModelTests : IDisposable
{
    private readonly Sandbox _box = new();
    private readonly FakeHost _host = new();
    private readonly FakeSource _source;
    private readonly MainViewModel _vm;

    public ViewModelTests() { _source = new(_box); _vm = Create(); }
    public void Dispose() => _box.Dispose();
    private MainViewModel Create() => new(_box.Paths, _source, _host) { PollEvery = TimeSpan.FromMilliseconds(20), StartTimeout = TimeSpan.Zero };
    private string? Password(GameDef g) => ModIni.Get(ModIni.Load(_box.IniPath(g)), "cooppassword");

    [Fact] public async Task Elden_Ring_s_installe_se_lance_et_se_met_a_jour()
    {
        await _vm.StartAsync();
        Assert.Equal("Installer", _vm.Action);
        await _vm.RunMainAsync();
        Assert.Equal(("Jouer", "2.0.3"), (_vm.Action, _vm.VersionText));

        _vm.Group.Password = "nouveau-mdp";
        await _vm.RunMainAsync();
        Assert.Equal("nouveau-mdp", Password(Games.EldenRing));
        Assert.EndsWith("ersc_launcher.exe", Assert.Single(_host.Started));
        _host.Running.Add("eldenring"); _vm.PollGames();
        Assert.Equal(Phase.Running, _vm.Game.Phase);
        _host.Running.Clear(); _vm.PollGames();
        Assert.Equal(Phase.Ready, _vm.Game.Phase);

        _source.Version = "2.0.4";
        _vm.Settings.Game("er").LatestCheckedUtc = default;
        await _vm.StartAsync();
        Assert.Equal("Mettre à jour", _vm.Action);
        await _vm.RunMainAsync();
        Assert.Equal(("Jouer", "2.0.4"), (_vm.Action, _vm.VersionText));
    }

    [Fact] public async Task Dark_Souls_3_attend_le_zip_de_Nexus()
    {
        await _vm.StartAsync();
        _vm.Game = _vm.Games[1];
        var install = _vm.RunMainAsync();
        Assert.Equal(Phase.Waiting, _vm.Game.Phase);
        Assert.Contains("darksouls3/mods/1895", Assert.Single(_host.Urls));
        File.Copy(_box.Zip(Games.DarkSouls3), Path.Combine(_box.Paths.Downloads, "ds3.zip"));
        await install.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(Phase.Ready, _vm.Game.Phase);
        Assert.Equal(_vm.Group.Password, Password(Games.DarkSouls3));
    }

    [Fact] public async Task On_peut_annuler_ou_choisir_un_zip()
    {
        await _vm.StartAsync();
        _vm.Game = _vm.Games[2];
        var install = _vm.RunMainAsync();
        _vm.CancelInstall.Execute(null);
        await install.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(Phase.NotInstalled, _vm.Game.Phase);

        install = _vm.RunMainAsync();
        _vm.PickZip = g => _box.Zip(g);
        _vm.ChooseZip.Execute(null);
        await install.WaitAsync(TimeSpan.FromSeconds(10));
        for (var i = 0; i < 200 && _vm.Game.IsBusy; i++) await Task.Delay(20);
        Assert.Equal(Phase.Update, _vm.Game.Phase);
        Assert.Equal("Version à vérifier", _vm.Game.Status);
        Assert.Equal(_vm.Group.Password, Password(Games.DarkSoulsRemastered));
    }

    [Fact] public async Task Armored_Core_6_n_a_pas_besoin_de_mot_de_passe()
    {
        await _vm.StartAsync();
        _source.Current = Games.ArmoredCore6;
        _vm.Game = _vm.Games.Single(g => g.Def == Games.ArmoredCore6);
        _vm.Group.Password = "";
        Assert.False(_vm.UsesPassword);
        await _vm.RunMainAsync();
        Assert.Equal("Mod à jour, version 2.0.3. Aucune partie trouvée à copier.", _vm.Line);
        await _vm.RunMainAsync();
        Assert.EndsWith("ac6_for_coop_launcher.exe", Assert.Single(_host.Started));
    }

    [Fact] public void Les_groupes_sont_gardes_et_chiffres()
    {
        _vm.AddGroup.Execute(null);
        _vm.Group.Name = "Vendredi";
        _vm.Group.Password = "tres-secret-42";
        Assert.DoesNotContain("tres-secret-42", File.ReadAllText(Path.Combine(_box.Paths.Data, "reglages.json")));
        var again = Create();
        Assert.Equal((2, "Vendredi", "tres-secret-42"), (again.Groups.Count, again.Group.Name, again.Group.Password));
        again.RemoveGroup.Execute(null);
        Assert.Equal("Mon groupe", Assert.Single(again.Groups).Name);
        Assert.False(again.RemoveGroup.CanExecute(null));
    }

    [Fact] public async Task Sans_reseau_on_peut_jouer_mais_l_installation_explique()
    {
        _source.Fail = new HttpRequestException();
        await _vm.StartAsync();
        await _vm.RunMainAsync();
        Assert.Contains("connexion", _vm.Line);
        new ModInstaller(_box.Paths).Install(Games.EldenRing, _box.Dir(Games.EldenRing), _box.Zip(Games.EldenRing), "x", false);
        _vm.Game.Refresh();
        await _vm.RunMainAsync();
        Assert.Single(_host.Started);
    }

    [Fact] public async Task Les_blocages_sont_expliques()
    {
        await _vm.StartAsync();
        _vm.Group.Password = "";
        await _vm.RunMainAsync();
        Assert.Contains("mot de passe", _vm.Line);
        _vm.Group.Password = "ok";
        _host.Running.Add("eldenring");
        await _vm.RunMainAsync();
        Assert.Contains("Ferme Elden Ring", _vm.Line);
        _host.Running.Clear();
        await _vm.RunMainAsync();
        await _vm.RunMainAsync();
        _vm.PollGames();
        Assert.Contains("n'a pas démarré", _vm.Line);
    }

    [Fact] public async Task Un_mod_remplace_a_la_main_n_a_plus_de_version_connue()
    {
        await _vm.StartAsync();
        await _vm.RunMainAsync();
        File.WriteAllText(Path.Combine(_box.Dir(Games.EldenRing), "SeamlessCoop", "mod.dll"), "autre version");
        _vm.Game.Refresh();
        Assert.Equal(Phase.Update, _vm.Game.Phase);
    }

    [Fact] public async Task Un_jeu_absent_de_Steam_peut_etre_indique()
    {
        var dir = _box.Dir(Games.EldenRing);
        foreach (var f in Directory.GetFiles(_box.Root, "appmanifest_1245620.acf", SearchOption.AllDirectories)) File.Delete(f);
        var vm = Create();
        Assert.Equal("Choisir le dossier", vm.Action);
        vm.PickFolder = _ => _box.Root;
        await vm.RunMainAsync();
        Assert.Contains("eldenring.exe", vm.Line);
        vm.PickFolder = _ => dir;
        await vm.RunMainAsync();
        Assert.Equal("Installer", vm.Action);
        Assert.Equal("Installer", Create().Action);
    }
}
