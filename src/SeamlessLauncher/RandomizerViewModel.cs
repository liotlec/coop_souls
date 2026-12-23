using System.Windows.Input;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

/// <summary>L'onglet Randomizer du jeu affiché.</summary>
public sealed class RandomizerViewModel : Observable
{
    private readonly MainViewModel _main;
    private readonly AppPaths _paths;
    private readonly IGameHost _host;
    private readonly Randomizer _tool;
    private string _message = "", _codeText = "";
    private CancellationTokenSource? _work;
    private RandomizerRun? _run;
    private bool _busy;

    public Func<GameDef, string?> PickZip { get; set; } = _ => null;

    public ICommand Download { get; }
    public ICommand ChooseZip { get; }
    public ICommand Cancel { get; }
    public ICommand Open { get; }
    public ICommand CopyCode { get; }
    public ICommand Import { get; }
    public ICommand Forget { get; }

    public RandomizerViewModel(MainViewModel main, AppPaths paths, IGameHost host)
    {
        (_main, _paths, _host, _tool) = (main, paths, host, new Randomizer(paths));
        Download = new Command(() => _ = DownloadAsync(), () => IsIdle && Dir is not null);
        ChooseZip = new Command(() => _ = ChooseZipAsync(), () => IsWaiting);
        Cancel = new Command(() => _work?.Cancel(), () => IsWaiting);
        Open = new Command(OpenTool, () => IsIdle && IsInstalled);
        CopyCode = new Command(Share, () => IsIdle && HasRun);
        Import = new Command(() => _ = ImportAsync(), () => IsIdle && CodeText.Trim().Length > 0);
        Forget = new Command(() => { State.Wanted = null; Finish("Code oublié : tu joues avec ton propre mélange."); }, () => IsIdle);
        Refresh();
    }

    private GameDef Game => _main.Game.Def;
    private string? Dir => _main.Game.Dir;
    private RandomizerState State => _main.Settings.Game(Game.Id).Randomizer;

    public string Message { get => _message; private set { _message = value; Changed(); Changed(nameof(HasMessage)); } }
    public bool HasMessage => _message != "";
    public string CodeText { get => _codeText; set { _codeText = value; Changed(); } }
    public bool IsSupported => Game.Randomizer is not null;
    public bool IsUnsupported => !IsSupported;
    public string UnsupportedText => Game.NoRandomizer;
    public string Note => Game.Randomizer?.Note ?? "";
    public bool IsInstalled { get; private set; }
    public bool IsNotInstalled => IsSupported && !IsInstalled;
    public bool IsWaiting => _work is not null;
    public bool IsIdle => !_busy && !_main.Game.IsBusy;
    public bool HasRun => _run is not null;
    public bool HasWanted => State.Wanted is not null;
    public bool Enabled { get => State.Enabled; set { State.Enabled = value; Finish(""); } }

    public string MixText
    {
        get
        {
            var different = State.Wanted is not null && !IsWanted(Game, _run);
            if (_run is null) return State.Wanted is null ? "Pas encore fait. Ouvre le randomizer, choisis tes options et clique sur « Randomize »." : "Celui de ton ami reste à faire.";
            var text = $"Graine {_run.Seed}, {_run.WhenUtc.ToLocalTime():d MMMM à HH:mm}.";
            return State.Wanted is null ? text : text + (different ? " Ce n'est pas encore celui de ton ami." : " C'est celui de ton ami.");
        }
    }

    /// <summary>Le modpack est chargé en même temps : dit qui l'emporte.</summary>
    public string PackNote => _main.Mods?.Active(Game) is null ? "" : $"Ton modpack « {_main.Mods.Selected!.Label} » est chargé aussi. Pour un fichier en commun, le randomizer l'emporte.";
    public bool HasPackNote => PackNote != "";

    /// <summary>Phrase pour la ligne d'état, vide si le randomizer ne sert pas.</summary>
    public string Line => !Active(Game, Dir) ? "" : _run is null || !IsWanted(Game, _run) ? " Randomizer : mélange à faire." : $" Randomizer : graine {_run.Seed}.";

    private bool Active(GameDef game, string? dir) => _main.Settings.Game(game.Id).Randomizer.Enabled && _tool.Exe(game, dir) is not null;

    private bool IsWanted(GameDef game, RandomizerRun? run)
    {
        var state = _main.Settings.Game(game.Id).Randomizer;
        return state.Wanted is not { } w || (run is not null && run.Id == w.Run && run.WhenUtc > state.WantedUtc && state.Archive?.Hash == w.Archive.Hash);
    }

    // ---------- Lancement ----------

    /// <summary>Vrai si la partie doit être mélangée. Refuse de lancer un mélange absent ou différent de celui du groupe.</summary>
    public bool Check(GameDef game, string dir)
    {
        if (!Active(game, dir)) return false;
        var run = _tool.ReadRun(game, dir) ?? throw new LauncherException("Le mélange n'est pas fait. Ouvre l'onglet Randomizer, ou décoche-le pour jouer normalement.");
        return IsWanted(game, run) ? true : throw new LauncherException("Ton mélange n'est pas celui de ton ami. Termine-le dans l'onglet Randomizer.");
    }

    public void SetLoader(GameDef game, string dir, bool on) => _tool.SetLoader(game, dir, on);
    public (string Exe, string[] Args) Launch(GameDef game, string dir) => _tool.Launch(game, dir, _main.Mods.Active(game), _main.Mods.Library);

    /// <summary>Le jeu est fermé : son dossier redevient normal. Sera retenté au prochain lancement si un fichier est verrouillé.</summary>
    public void OnGameClosed(GameDef game, string? dir)
    {
        if (dir is null) return;
        try { _tool.SetLoader(game, dir, false); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or LauncherException) { }
    }

    // ---------- Suivi ----------

    public void OnGameSwitched() { if (!_busy) _message = ""; Refresh(); }
    public void OnGameState() => Changed(nameof(IsIdle));

    /// <summary>Appelé régulièrement : remarque qu'un mélange vient d'être fait dans le randomizer.</summary>
    public void Poll()
    {
        if (_busy || !IsInstalled) return;
        var run = _tool.ReadRun(Game, Dir);
        if (run?.Id == _run?.Id && run?.WhenUtc == _run?.WhenUtc) return;
        Refresh();
        _message = _run is null ? _message : IsWanted(Game, _run) ? "" : "Ce mélange n'est pas celui de ton ami : la graine ou une option est différente.";
        AllChanged();
        _main.ModsChanged();
    }

    private void Refresh()
    {
        IsInstalled = _tool.Exe(Game, Dir) is not null;
        _run = _tool.ReadRun(Game, Dir);
        AllChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    private void Finish(string message)
    {
        _message = message;
        _main.SaveSettings();
        Refresh();
        _main.ModsChanged();
    }

    // ---------- Installation ----------

    public async Task DownloadAsync()
    {
        if (IsInstalled && !_main.Confirm("Changer de version efface ton mélange actuel. L'ancienne version sera gardée à côté. Continuer ?")) return;
        var wanted = State.Wanted;
        await InstallAsync(wanted?.Archive);
        if (IsInstalled && wanted is not null && State.Archive?.Hash == wanted.Archive.Hash) Prepare(wanted);
    }

    private async Task InstallAsync(ModRef? exact)
    {
        var (game, dir) = (Game, Dir!);
        var def = game.Randomizer!;
        var page = NexusLinks.Page(game, def.NexusId);
        using var work = new CancellationTokenSource();
        await RunAsync(work, async () =>
        {
            if (_host.IsRunning(game.ProcessName)) throw new LauncherException($"Ferme {game.Name} avant d'installer le randomizer.");
            var since = DateTime.UtcNow;
            _host.OpenUrl(page);
            Message = exact is null ? "Télécharge le randomizer sur la page Nexus. Je le repère dans Téléchargements."
                : $"Sur la page Nexus, télécharge « {exact.FileName} », la version de ton ami. Je la repère dans Téléchargements.";
            var zip = exact is null
                ? await DownloadWatcher.WaitAsync(_paths.Downloads, f => Randomizer.IsArchive(f, def), since, _main.PollEvery, work.Token)
                : (await DownloadWatcher.WaitModAsync(_paths.Downloads, [exact], since, _main.PollEvery,
                    (_, name) => Message = $"« {name} » n'est pas la version de ton ami. Il faut exactement « {exact.FileName} ».", work.Token)).File;
            await InstallZipAsync(game, dir, zip);
        });
    }

    private async Task ChooseZipAsync()
    {
        var (game, dir) = (Game, Dir!);
        if (PickZip(game) is not { } zip || _work is not { } waiting) return;
        waiting.Cancel();
        while (_busy) await Task.Delay(20);
        await RunAsync(null, () => InstallZipAsync(game, dir, zip));
        if (IsInstalled && State.Wanted is { } w && State.Archive?.Hash == w.Archive.Hash) Prepare(w);
    }

    private async Task InstallZipAsync(GameDef game, string dir, string zip)
    {
        Message = "Installation du randomizer.";
        var hash = await Task.Run(() => ModLibrary.Hash(zip));
        var state = _main.Settings.Game(game.Id).Randomizer;
        // Réinstaller la même version effacerait le mélange pour rien.
        if (state.Archive?.Hash == hash && _tool.IsComplete(game, dir)) { _message = "Tu as déjà cette version. Ton mélange est gardé."; return; }
        await Task.Run(() => _tool.Install(game, dir, zip));
        state.Archive = new ModRef(hash, "Randomizer", Path.GetFileName(zip), game.Randomizer!.NexusId, "");
        state.Enabled = true;
        _message = state.Wanted is not null && state.Wanted.Archive.Hash != hash
            ? $"Randomizer installé, mais ce n'est pas la version de ton ami. Il faut « {state.Wanted.Archive.FileName} »."
            : "Randomizer installé. Ouvre-le pour faire ton mélange.";
    }

    private void OpenTool()
    {
        if (_tool.Exe(Game, Dir) is not { } exe) { Refresh(); return; }
        try { _tool.SetGamePath(Game, Dir!); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // il demandera le chemin lui-même
        try { _host.Start(exe, Path.GetDirectoryName(exe)!); }
        catch (LauncherException) { Message = "Windows n'a pas pu ouvrir le randomizer. Vérifie que ton antivirus ne l'a pas bloqué."; }
    }

    // ---------- Partage ----------

    private void Share()
    {
        if (_run is not { } run || State.Archive is not { } archive) return;
        var share = new RandomizerShare(archive, run.Version, run.Id, run.Parts);
        if (!_main.CopyText(RandomizerCode.Encode(Game, share))) { Message = "Copie impossible, réessaie."; return; }
        Message = run.Parts[0].Split(' ').Contains("mergemods")
            ? "Code copié. Attention, ton mélange inclut un autre mod : tes amis doivent l'avoir aussi."
            : "Code copié : colle-le dans ta discussion avec tes amis.";
    }

    public async Task ImportAsync()
    {
        try
        {
            var (game, share) = RandomizerCode.Decode(CodeText);
            var target = _main.Games.First(g => g.Def == game);
            if (target.IsBusy) throw new LauncherException($"Ferme {game.Name} avant de changer de mélange.");
            if (target.Dir is null) throw new LauncherException($"Je ne trouve pas {game.Name} sur ce PC.");
            _codeText = "";
            _main.Game = target;
            State.Wanted = share;
            // Refaire un mélange déjà identique ne servirait à rien.
            State.WantedUtc = default;
            if (_run is not null && IsWanted(game, _run)) { State.Enabled = true; Finish("Tu as déjà ce mélange. Tu peux jouer."); return; }
            State.WantedUtc = DateTime.UtcNow;
            _main.SaveSettings();
            if (IsInstalled && State.Archive?.Hash == share.Archive.Hash) Prepare(share);
            else { Refresh(); await DownloadAsync(); }
        }
        catch (LauncherException e) { Message = e.Message; }
    }

    private void Prepare(RandomizerShare share)
    {
        try
        {
            if (Game.Randomizer!.InGame && _host.IsRunning(Path.GetFileNameWithoutExtension(Game.Randomizer.Exes[0])))
                throw new LauncherException("Ferme le randomizer, puis colle le code de nouveau.");
            var (next, clipboard) = _tool.Apply(Game, Dir!, share);
            State.WantedUtc = DateTime.UtcNow;
            State.Enabled = true;
            if (clipboard is not null && !_main.CopyText(clipboard)) next += $" Copie impossible, voici le texte : {clipboard}";
            OpenTool();
            Finish(next);
        }
        catch (LauncherException e) { Finish(e.Message); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Finish("Un fichier du randomizer est inaccessible. Ferme-le et réessaie."); }
    }

    private async Task RunAsync(CancellationTokenSource? work, Func<Task> action)
    {
        (_busy, _work) = (true, work);
        Refresh();
        try { await action(); }
        catch (OperationCanceledException) { _message = "Téléchargement arrêté."; }
        catch (LauncherException e) { _message = e.Message; }
        catch (InvalidDataException) { _message = "Ce zip est abîmé. Télécharge-le de nouveau."; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _message = "Un fichier est inaccessible, ou le disque est plein. Ferme le randomizer et réessaie."; }
        finally { (_busy, _work) = (false, null); }
        Finish(_message);
    }
}
