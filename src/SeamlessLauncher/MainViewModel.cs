using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Sans nom : tout l'objet est à relire.</summary>
    protected void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected void AllChanged() => Changed("");
}

public sealed class Command(Action run, Func<bool>? can = null) : ICommand
{
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
    public bool CanExecute(object? _) => can?.Invoke() ?? true;
    public void Execute(object? _) => run();
}

public enum Phase { NotFound, NotInstalled, Update, Ready, Waiting, Downloading, Installing, Starting, Running }

public sealed class GroupViewModel : Observable
{
    private string _name = "", _password = "";
    public string Name { get => _name; set { _name = value; Changed(); Changed(nameof(Label)); } }
    public string Password { get => _password; set { _password = value; Changed(); } }
    public string Label => string.IsNullOrWhiteSpace(Name) ? "Sans nom" : Name.Trim();
}

public sealed record StepViewModel(string Text, string Mark, bool IsCurrent);

public sealed class GameViewModel(GameDef def, MainViewModel main) : Observable
{
    public GameDef Def => def;
    public string Name => def.Name;
    public string? Dir { get; set; }
    public Phase Phase { get; private set; }
    public string? Error { get; private set; }
    public double Progress { get; private set; }
    public string InstalledVersion { get; private set; } = "";
    /// <summary>Remarque sur la dernière installation, affichée jusqu'à la fermeture du launcher.</summary>
    public string Notice { get; set; } = "";
    public LatestMod? Latest { get; set; }
    public CancellationTokenSource? Work { get; set; }
    public DateTime StartedUtc { get; set; }

    public bool IsBusy => Phase is Phase.Waiting or Phase.Downloading or Phase.Installing or Phase.Starting or Phase.Running;
    public bool IsInstalling => Phase is Phase.Waiting or Phase.Downloading or Phase.Installing;

    public void Set(Phase phase, string? error = null)
    {
        Phase = phase;
        Error = error;
        AllChanged();
        main.GameChanged(this);
    }

    public void Report(double progress)
    {
        Progress = progress;
        main.GameChanged(this);
    }

    /// <summary>Déduit l'état de ce qui est réellement sur le disque.</summary>
    public void Refresh(string? error = null)
    {
        InstalledVersion = "";
        if (Dir is null) { Set(Phase.NotFound, error); return; }
        if (!ModInstaller.IsInstalled(def, Dir)) { Set(Phase.NotInstalled, error); return; }

        var state = main.Settings.Game(def.Id);
        if (state.Version is not null && state.Fingerprint == ModInstaller.Fingerprint(def, Dir)) InstalledVersion = state.Version;
        Set(Latest is not null && Latest.Version != InstalledVersion ? Phase.Update : Phase.Ready, error);
    }

    public string Status => Phase switch
    {
        Phase.NotFound => "Jeu non trouvé",
        Phase.NotInstalled => "Mod non installé",
        Phase.Update => InstalledVersion == "" ? "Version à vérifier" : "Mise à jour disponible",
        Phase.Ready => "Prêt à jouer",
        Phase.Waiting => "En attente du zip",
        Phase.Downloading or Phase.Installing => "Installation en cours",
        Phase.Starting => "Lancement",
        _ => "Jeu lancé",
    };

    public string Action => Phase switch
    {
        Phase.NotFound => "Choisir le dossier",
        Phase.NotInstalled => "Installer",
        Phase.Update => "Mettre à jour",
        Phase.Ready => "Jouer",
        Phase.Waiting => "En attente du zip",
        Phase.Downloading => $"Téléchargement {Progress:P0}",
        Phase.Installing => "Installation",
        Phase.Starting => "Lancement",
        _ => "Jeu lancé",
    };

    public string Line(string group, string? pack = null, string random = "") => Error ?? Phase switch
    {
        Phase.NotFound => $"Je ne trouve pas {Name} dans ta bibliothèque Steam. Indique son dossier s'il est ailleurs.",
        Phase.NotInstalled => Latest is null ? "Jeu trouvé. Il manque le mod." : $"Jeu trouvé. Il manque le mod, version {Latest.Version}.",
        Phase.Update when InstalledVersion == "" => $"Le mod est déjà là, mais je ne connais pas sa version. Installe la {Latest!.Version} pour être à jour.",
        Phase.Update => $"La version {Latest!.Version} est sortie, tu as la {InstalledVersion}. Tout le groupe doit avoir la même.",
        Phase.Ready when Latest is null => "Mod installé. Je n'ai pas pu vérifier les mises à jour." + ForGroup(group, pack) + random + Notice,
        Phase.Ready => $"Mod à jour, version {InstalledVersion}." + ForGroup(group, pack) + random + Notice,
        Phase.Waiting => "Télécharge le zip sur la page Nexus. Je le repère dans Téléchargements.",
        Phase.Downloading => "Je télécharge le mod depuis le GitHub de son auteur.",
        Phase.Installing => def.UsesPassword ? "Installation du mod et écriture du mot de passe." : "Installation du mod.",
        Phase.Starting => "Le mod démarre le jeu.",
        _ => def.UsesPassword ? $"Bon jeu avec le groupe {group}." : "Bon jeu !",
    };

    private string ForGroup(string group, string? pack) =>
        (def.UsesPassword ? $" Groupe : {group}." : "") + (pack is null ? "" : $" Modpack : {pack}.");

    public IReadOnlyList<StepViewModel> Steps
    {
        get
        {
            var at = Phase switch { Phase.Waiting or Phase.Downloading => 1, Phase.Installing => 2, _ => 0 };
            var install = def.UsesPassword ? "Installer et écrire le mot de passe" : "Installer le mod";
            string[] texts = def.IsAutomatic
                ? ["Trouver la dernière version", "Télécharger depuis GitHub", install]
                : ["Ouvrir la page du mod", "Télécharger le zip sur Nexus", install];
            return texts.Select((t, i) => new StepViewModel(t,
                i < at ? "Fait" : i > at ? "Ensuite" : at == 0 ? "À faire" : "En cours", i == at)).ToList();
        }
    }
}

public sealed class MainViewModel : Observable
{
    private readonly AppPaths _paths;
    private readonly IModSource _source;
    private readonly IGameHost _host;
    private readonly SettingsStore _store;
    private readonly ModInstaller _installer;
    private readonly Me3 _me3;
    private GameViewModel _game;
    private GroupViewModel _group;
    private bool _showPassword;
    private int _tab;
    private string _copyLabel = "Copier";

    public TimeSpan PollEvery { get; init; } = TimeSpan.FromSeconds(1.5);
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(90);
    /// <summary>Ouvre une fenêtre de choix ; renvoie null si l'utilisateur annule.</summary>
    public Func<GameDef, string?> PickFolder { get; set; } = _ => null;
    public Func<GameDef, string?> PickZip { get; set; } = _ => null;
    public Func<string, bool> Confirm { get; set; } = _ => true;
    public Func<string, bool> CopyText { get; set; } = _ => true;

    public ModsViewModel Mods { get; }
    public RandomizerViewModel Randomizer { get; }
    public CatalogViewModel Catalog { get; }
    public Settings Settings { get; }
    public IReadOnlyList<GameViewModel> Games { get; }
    public ObservableCollection<GroupViewModel> Groups { get; } = [];

    public ICommand Main { get; }
    public ICommand PlayAnyway { get; }
    public ICommand ChooseZip { get; }
    public ICommand CancelInstall { get; }
    public ICommand AddGroup { get; }
    public ICommand RemoveGroup { get; }
    public ICommand Generate { get; }
    public ICommand Copy { get; }
    public ICommand ToggleShow { get; }

    public MainViewModel(AppPaths paths, IModSource source, IGameHost host, INexusCatalog? nexus = null)
    {
        (_paths, _source, _host) = (paths, source, host);
        _store = new SettingsStore(paths.Data);
        _installer = new ModInstaller(paths);
        _me3 = new Me3(paths);
        Settings = _store.Load();

        foreach (var g in Settings.Groups)
            Watch(new GroupViewModel { Name = g.Name, Password = Secrets.Unprotect(g.Secret) });
        if (Groups.Count == 0) Watch(new GroupViewModel { Name = "Mon groupe", Password = Secrets.Generate() });
        _group = Groups[Math.Clamp(Settings.SelectedGroup, 0, Groups.Count - 1)];

        Games = Core.Games.All.Select(g => new GameViewModel(g, this)).ToList();
        _game = Games.FirstOrDefault(g => g.Def.Id == Settings.SelectedGame) ?? Games[0];
        foreach (var g in Games)
        {
            var state = Settings.Game(g.Def.Id);
            g.Dir = SteamLocator.FindGame(paths.SteamRoot, g.Def)
                ?? (state.CustomDir is null ? null : SteamLocator.ResolveModDir(state.CustomDir, g.Def));
            g.Latest = state.Latest;
            g.Refresh();
        }

        Mods = new ModsViewModel(this, paths, host);
        Randomizer = new RandomizerViewModel(this, paths, host);
        Catalog = new CatalogViewModel(this, nexus ?? new NexusCatalog(), host);
        Main = new Command(() => _ = RunMainAsync(), () => !Game.IsBusy);
        PlayAnyway = new Command(() => _ = PlayAsync(Game), () => Game.Phase == Phase.Update);
        ChooseZip = new Command(() => _ = InstallChosenZipAsync(), () => Game.Phase == Phase.Waiting);
        CancelInstall = new Command(() => Game.Work?.Cancel(), () => Game.Phase is Phase.Waiting or Phase.Downloading);
        AddGroup = new Command(() =>
        {
            var g = new GroupViewModel { Name = $"Groupe {Groups.Count + 1}", Password = Secrets.Generate() };
            Watch(g);
            Group = g;
            ShowPassword = true;
        });
        RemoveGroup = new Command(() =>
        {
            if (!Confirm($"Supprimer le groupe « {Group.Label} » et son mot de passe ?")) return;
            var i = Groups.IndexOf(Group);
            var gone = Group;
            Group = Groups[i == 0 ? 1 : i - 1];
            Groups.Remove(gone);
            Save();
            AllChanged();
        }, () => Groups.Count > 1);
        Generate = new Command(() => { Group.Password = Secrets.Generate(); ShowPassword = true; });
        Copy = new Command(() => CopyLabel = CopyText(Group.Password) ? "Copié" : "Réessaie",
            () => PasswordProblem is null);
        ToggleShow = new Command(() => ShowPassword = !ShowPassword);
    }

    // ---------- Ce que l'écran affiche ----------

    public GameViewModel Game
    {
        get => _game;
        set { if (value is null || value == _game) return; _game = value; Settings.SelectedGame = value.Def.Id; Save(); Mods.OnGameSwitched(); Randomizer.OnGameSwitched(); Catalog.OnGameSwitched(); GameChanged(value); }
    }

    public GroupViewModel Group
    {
        get => _group;
        set { if (value is null || value == _group) return; _group = value; CopyLabel = "Copier"; Save(); AllChanged(); }
    }

    public bool ShowSession { get => _tab == 0; set => ShowTab(0, value); }
    public bool ShowMods { get => _tab == 1; set => ShowTab(1, value); }
    public bool ShowRandomizer { get => _tab == 2; set => ShowTab(2, value); }
    public bool ShowCatalog { get => _tab == 3; set => ShowTab(3, value); }
    public ICommand OpenCatalog => new Command(() => ShowCatalog = true);

    // Un onglet qu'on quitte envoie « faux » : seul celui qu'on choisit compte.
    private void ShowTab(int tab, bool on) { if (!on || _tab == tab) return; _tab = tab; AllChanged(); }

    public bool ShowPassword
    {
        get => _showPassword;
        set { _showPassword = value; Changed(); Changed(nameof(ShowLabel)); }
    }

    public string ShowLabel => ShowPassword ? "Masquer" : "Afficher";
    public string CopyLabel { get => _copyLabel; private set { _copyLabel = value; Changed(); } }
    public bool BackupSaves { get => Settings.BackupSaves; set { Settings.BackupSaves = value; Save(); Changed(); } }

    public bool IsEr => Game.Def == Core.Games.EldenRing;
    public bool IsDs3 => Game.Def == Core.Games.DarkSouls3;
    public bool IsDsr => Game.Def == Core.Games.DarkSoulsRemastered;
    public bool IsDs2 => Game.Def == Core.Games.DarkSouls2;
    public bool IsAc6 => Game.Def == Core.Games.ArmoredCore6;
    public bool UsesPassword => Game.Def.UsesPassword;
    public string Line => Game.Line(Group.Label, Mods.Active(Game.Def) is null ? null : Mods.Selected?.Label, Randomizer.Line);
    public string Action => Game.Action;
    public bool CanPlayAnyway => Game.Phase == Phase.Update;
    public bool CanRemoveGroup => Groups.Count > 1;
    public bool IsWaiting => Game.Phase == Phase.Waiting;
    public bool CanCancel => Game.Phase is Phase.Waiting or Phase.Downloading;
    public bool ShowSteps => Game.IsInstalling || Game.Phase is Phase.NotInstalled or Phase.Update;
    public bool ShowInfo => !ShowSteps && Game.Phase != Phase.NotFound;
    public string StepsTitle => Game.Def.IsAutomatic ? "Installation automatique" : "Installation depuis Nexus";
    public string VersionText => Game.InstalledVersion == "" ? "Inconnue" : Game.InstalledVersion;
    public string SourceText => Game.Def.IsAutomatic ? "GitHub, automatique" : "Nexus Mods";
    public string? PasswordProblem => ModIni.CheckPassword(Group.Password);
    public string PasswordNote => PasswordProblem
        ?? $"Tes amis doivent avoir le même. Il est écrit en clair dans {Game.Def.IniName} : n'utilise pas un mot de passe personnel.";

    public void GameChanged(GameViewModel g)
    {
        if (g != _game) return;
        AllChanged();
        Mods?.OnGameState();
        Randomizer?.OnGameState();
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Un message du type « il manque un mod » ne doit pas survivre à un changement de modpack.</summary>
    public void ModsChanged()
    {
        if (_game.Phase is Phase.Ready or Phase.Update) _game.Refresh();
        GameChanged(_game);
    }

    private void Watch(GroupViewModel g)
    {
        g.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GroupViewModel.Label)) return;
            CopyLabel = "Copier";
            Save();
            AllChanged();
        };
        Groups.Add(g);
    }

    public void SaveSettings() => Save();

    private void Save()
    {
        Settings.Groups = Groups.Select(g => new Group { Name = g.Name, Secret = Secrets.Protect(g.Password) }).ToList();
        Settings.SelectedGroup = Math.Max(0, Groups.IndexOf(_group));
        try { _store.Save(Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // ---------- Actions ----------

    /// <summary>À appeler à l'ouverture : enregistre l'état initial et cherche les mises à jour.</summary>
    public Task StartAsync()
    {
        Save();
        foreach (var g in Games.Where(g => !_host.IsRunning(g.Def.ProcessName))) Randomizer.OnGameClosed(g.Def, g.Dir);
        return Task.WhenAll(Games.Select(async g =>
        {
            try { await CheckLatestAsync(g, TimeSpan.FromMinutes(30), default); }
            catch (Exception e) when (IsExpected(e)) { }
            if (!g.IsBusy) g.Refresh();
        }));
    }

    private async Task CheckLatestAsync(GameViewModel g, TimeSpan maxAge, CancellationToken ct)
    {
        var state = Settings.Game(g.Def.Id);
        if (g.Latest is not null && DateTime.UtcNow - state.LatestCheckedUtc < maxAge) return;
        g.Latest = await _source.GetLatestAsync(g.Def, ct);
        (state.Latest, state.LatestCheckedUtc) = (g.Latest, DateTime.UtcNow);
        Save();
    }

    public async Task RunMainAsync()
    {
        var g = Game;
        switch (g.Phase)
        {
            case Phase.NotFound: LocateGame(g); break;
            case Phase.Ready: await PlayAsync(g); break;
            case Phase.NotInstalled or Phase.Update: await InstallAsync(g); break;
        }
    }

    private void LocateGame(GameViewModel g)
    {
        if (PickFolder(g.Def) is not { } picked) return;
        g.Dir = SteamLocator.ResolveModDir(picked, g.Def);
        if (g.Dir is null) { g.Refresh($"Ce dossier ne contient pas {g.Def.ExeName}. Choisis le dossier du jeu."); return; }
        Settings.Game(g.Def.Id).CustomDir = g.Dir;
        Save();
        g.Refresh();
    }

    private async Task InstallAsync(GameViewModel g)
    {
        if (g.Def.UsesPassword && PasswordProblem is { } problem) { g.Refresh(problem); return; }
        if (_host.IsRunning(g.Def.ProcessName)) { g.Refresh($"Ferme {g.Name} avant d'installer le mod."); return; }

        using var work = new CancellationTokenSource();
        g.Work = work;
        string? temp = null;
        try
        {
            string zip;
            if (g.Def.IsAutomatic)
            {
                g.Report(0);
                g.Set(Phase.Downloading);
                await CheckLatestAsync(g, TimeSpan.Zero, work.Token);
                Directory.CreateDirectory(Path.Combine(_paths.Data, "Temp"));
                zip = temp = Path.Combine(_paths.Data, "Temp", $"{g.Def.Id}-{Guid.NewGuid():N}.zip");
                await _source.DownloadAsync(g.Latest!, zip, new Progress<double>(p => { if (g.Phase == Phase.Downloading) g.Report(p); }), work.Token);
            }
            else
            {
                var since = DateTime.UtcNow;
                g.Set(Phase.Waiting);
                _host.OpenUrl(g.Def.NexusUrl!);
                zip = await DownloadWatcher.WaitAsync(_paths.Downloads, g.Def, since, PollEvery, work.Token);
            }
            await InstallZipAsync(g, zip, knownVersion: true);
        }
        catch (OperationCanceledException) when (work.IsCancellationRequested) { if (g.Work == work) g.Refresh(); }
        catch (Exception e) when (IsExpected(e)) { g.Refresh(Explain(e)); }
        finally
        {
            if (g.Work == work) g.Work = null;
            if (temp is not null) try { File.Delete(temp); } catch (IOException) { }
        }
    }

    private async Task InstallChosenZipAsync()
    {
        var g = Game;
        if (PickZip(g.Def) is not { } zip || g.Phase != Phase.Waiting) return;
        var watching = g.Work;
        g.Work = null;
        watching?.Cancel();
        // Un zip choisi à la main peut être ancien : sa version n'est pas affirmée.
        try { await InstallZipAsync(g, zip, knownVersion: false); }
        catch (Exception e) when (IsExpected(e)) { g.Refresh(Explain(e)); }
    }

    private async Task InstallZipAsync(GameViewModel g, string zip, bool knownVersion)
    {
        g.Set(Phase.Installing);
        var (dir, password, backup) = (g.Dir!, Group.Password, BackupSaves);
        var saved = await Task.Run(() => _installer.Install(g.Def, dir, zip, password, backup));
        g.Notice = saved ? "" : " Aucune partie trouvée à copier.";
        var state = Settings.Game(g.Def.Id);
        state.Version = knownVersion ? g.Latest?.Version : null;
        state.Fingerprint = ModInstaller.Fingerprint(g.Def, dir);
        Save();
        g.Refresh();
    }

    private async Task PlayAsync(GameViewModel g)
    {
        try
        {
            var pack = Mods.Active(g.Def);
            if (Mods.Missing(g.Def).Count is var missing and > 0)
                throw new LauncherException($"Il manque {missing} mod{(missing > 1 ? "s" : "")} du modpack. Ouvre l'onglet Mods pour {(missing > 1 ? "les" : "le")} télécharger.");
            if (_host.IsRunning(g.Def.ProcessName)) { g.Set(Phase.Running); return; }
            var random = Randomizer.Check(g.Def, g.Dir!);
            ModInstaller.WritePassword(g.Def, g.Dir!, Group.Password);
            Randomizer.SetLoader(g.Def, g.Dir!, random);
            g.StartedUtc = DateTime.MaxValue; // le délai ne court qu'une fois le jeu demandé
            g.Set(Phase.Starting);
            if (random && !g.Def.Randomizer!.InGame)
            {
                var (exe, args) = Randomizer.Launch(g.Def, g.Dir!);
                _host.StartHidden(exe, args, Path.GetDirectoryName(exe)!);
            }
            else if (pack is not { Mods.Count: > 0 }) _host.Start(Path.Combine(g.Dir!, g.Def.LauncherExe), g.Dir!);
            else
            {
                await _me3.EnsureAsync(_source, default);
                var profile = _me3.WriteProfile(g.Def, g.Dir!, pack, Mods.Library);
                _host.StartHidden(_me3.Exe, ["launch", "--profile", profile, "--exe", Path.Combine(g.Dir!, g.Def.ExeName)], g.Dir!);
            }
            g.StartedUtc = DateTime.UtcNow;
        }
        catch (Exception e) when (IsExpected(e)) { g.Refresh(Explain(e)); }
    }

    /// <summary>Appelé régulièrement : suit le démarrage et la fermeture des jeux.</summary>
    public void PollGames()
    {
        foreach (var g in Games)
        {
            if (g.Phase is not (Phase.Starting or Phase.Running or Phase.Ready or Phase.Update)) continue;
            var running = _host.IsRunning(g.Def.ProcessName);
            if (running && g.Phase != Phase.Running) g.Set(Phase.Running);
            else if (!running && g.Phase == Phase.Running) { Randomizer.OnGameClosed(g.Def, g.Dir); g.Refresh(); }
            else if (!running && g.Phase == Phase.Starting && g.StartedUtc != DateTime.MaxValue && DateTime.UtcNow - g.StartedUtc > StartTimeout)
            {
                Randomizer.OnGameClosed(g.Def, g.Dir);
                g.Refresh("Le jeu n'a pas démarré. Vérifie que Steam est ouvert et que ton antivirus ne bloque pas le mod.");
            }
        }
        Randomizer.Poll();
    }

    private static bool IsExpected(Exception e) =>
        e is LauncherException or IOException or UnauthorizedAccessException or HttpRequestException
            or OperationCanceledException or InvalidDataException or System.Text.Json.JsonException;

    private static string Explain(Exception e) => e switch
    {
        LauncherException => e.Message,
        HttpRequestException or OperationCanceledException => "GitHub ne répond pas. Vérifie ta connexion et réessaie.",
        UnauthorizedAccessException => "Windows refuse l'accès au dossier du jeu. Ferme le jeu et réessaie.",
        InvalidDataException => "Ce zip est abîmé. Télécharge-le de nouveau.",
        _ => "Un fichier est inaccessible. Ferme le jeu et réessaie.",
    };
}
