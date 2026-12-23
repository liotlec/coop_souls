using System.Collections.ObjectModel;
using System.Windows.Input;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

/// <summary>Un choix de la liste : un modpack, ou « Sans mods » quand <see cref="Pack"/> est null.</summary>
public sealed class PackViewModel(Modpack? pack, Action renamed) : Observable
{
    public Modpack? Pack => pack;
    public string Name
    {
        get => pack?.Name ?? "";
        set { if (pack is null) return; pack.Name = value; Changed(); Changed(nameof(Label)); renamed(); }
    }
    public string Label => pack is null ? "Sans mods" : string.IsNullOrWhiteSpace(pack.Name) ? "Sans nom" : pack.Name.Trim();
}

public sealed class ModRowViewModel : Observable
{
    private bool _editingLink;
    public required ModRef Mod { get; init; }
    public required string Detail { get; init; }
    public required bool IsMissing { get; init; }
    public required bool CanMoveUp { get; init; }
    public required ICommand Open { get; init; }
    public required ICommand Up { get; init; }
    public required ICommand Remove { get; init; }
    public required Action<string> SetLink { get; init; }
    public ICommand EditLink => new Command(() => IsEditingLink = !IsEditingLink);

    public string Name => Mod.Name;
    public bool HasLink => Mod.NexusId > 0;
    public bool HasNoLink => !HasLink;
    public bool IsEditingLink { get => _editingLink; set { _editingLink = value; Changed(); } }
    public string Link { get => ""; set => SetLink(value); }
}

public sealed class ModsViewModel : Observable
{
    private readonly MainViewModel _main;
    private readonly AppPaths _paths;
    private readonly IGameHost _host;
    private PackViewModel? _selected;
    private string _codeText = "", _message = "", _conflict = "";
    private CancellationTokenSource? _work;

    public ModLibrary Library { get; }
    public ObservableCollection<PackViewModel> Packs { get; } = [];
    public IReadOnlyList<ModRowViewModel> Rows { get; private set; } = [];

    /// <summary>Choix d'un fichier ou d'une variante ; null si l'utilisateur annule.</summary>
    public Func<GameDef, string?> PickArchive { get; set; } = _ => null;
    public Func<string, IReadOnlyList<string>, string?> PickVariant { get; set; } = (_, roots) => roots[0];

    public ICommand NewPack { get; }
    public ICommand DeletePack { get; }
    public ICommand AddMod { get; }
    public ICommand CopyCode { get; }
    public ICommand Import { get; }
    public ICommand DownloadMissing { get; }
    public ICommand Cancel { get; }

    public ModsViewModel(MainViewModel main, AppPaths paths, IGameHost host)
    {
        (_main, _paths, _host, Library) = (main, paths, host, new ModLibrary(paths));
        NewPack = new Command(() => Add(Game, new Modpack { Name = Unique(Game, "Mon modpack") }), () => IsIdle);
        DeletePack = new Command(() =>
        {
            if (Pack is not { } p || !_main.Confirm($"Supprimer le modpack « {Selected!.Label} » ?")) return;
            State.Packs.Remove(p);
            State.SelectedPack = -1;
            Finish();
        }, () => IsIdle && Pack is not null);
        AddMod = new Command(() => _ = AddModAsync(), () => IsIdle && Pack is not null);
        CopyCode = new Command(Share, () => Pack is { Mods.Count: > 0 });
        Import = new Command(ImportCode, () => IsIdle && CodeText.Trim().Length > 0);
        DownloadMissing = new Command(() => _ = DownloadMissingAsync(), () => IsIdle && Missing(Game).Count > 0);
        Cancel = new Command(() => _work?.Cancel(), () => IsWaiting);
        Reload();
    }

    private GameDef Game => _main.Game.Def;
    private GameState State => _main.Settings.Game(Game.Id);
    public Modpack? Pack => Selected?.Pack;

    public PackViewModel? Selected
    {
        get => _selected;
        set
        {
            // La liste envoie null pendant qu'elle se remplit : ce n'est pas un choix.
            if (value is null || value == _selected) return;
            _selected = value;
            State.SelectedPack = value.Pack is null ? -1 : State.Packs.IndexOf(value.Pack);
            _message = "";
            Finish(reload: false);
        }
    }

    public string CodeText { get => _codeText; set { _codeText = value; Changed(); } }
    public string Message { get => _message; private set { _message = value; Changed(); Changed(nameof(HasMessage)); Changed(nameof(Summary)); } }
    public bool HasMessage => _message != "";
    /// <summary>Le modpack en une phrase, pour l'onglet Session.</summary>
    public string Summary => HasMessage ? Message : (Pack?.Mods.Count, Missing(Game).Count) switch
    {
        (null, _) => "Seamless Co-op se lance seul.",
        (0, _) => "Ce modpack est vide. Ajoute des mods dans l'onglet Mods.",
        (1, 0) => "1 mod prêt.",
        (var n, 0) => $"{n} mods prêts.",
        (var n, var missing) => $"{n} mod{(n > 1 ? "s" : "")}, dont {missing} à télécharger dans l'onglet Mods.",
    };
    public string Conflict => _conflict;
    public bool HasConflict => _conflict != "";
    public bool IsBusy { get; private set; }
    public bool IsIdle => !IsBusy && !_main.Game.IsBusy;
    public bool IsWaiting => _work is not null;
    public bool IsSupported => Game.SupportsMods;
    public bool IsUnsupported => !IsSupported;
    public string UnsupportedText => $"Les mods ne sont pas disponibles pour {Game.Name} : aucun chargeur compatible avec Seamless Co-op n'est géré par le launcher pour ce jeu.";
    public bool HasPack => Pack is not null;
    public bool HasNoPack => Pack is null;
    public bool IsEmpty => Pack is { Mods.Count: 0 };
    public bool HasMissing => Missing(Game).Count > 0;
    public string MissingLabel => Missing(Game).Count == 1 ? "Télécharger le mod manquant" : $"Télécharger les {Missing(Game).Count} mods manquants";

    public Modpack? Active(GameDef game)
    {
        var s = _main.Settings.Game(game.Id);
        return game.SupportsMods && s.SelectedPack >= 0 && s.SelectedPack < s.Packs.Count ? s.Packs[s.SelectedPack] : null;
    }

    public IReadOnlyList<ModRef> Missing(GameDef game) => Active(game)?.Mods.Where(m => !Library.Has(game, m)).ToList() ?? [];

    public void OnGameSwitched()
    {
        if (!IsBusy) _message = "";
        Reload();
    }

    public void Reload()
    {
        Packs.Clear();
        Packs.Add(new PackViewModel(null, () => { }));
        foreach (var p in State.Packs) Packs.Add(new PackViewModel(p, () => Finish(reload: false)));
        _selected = Packs.FirstOrDefault(p => p.Pack is not null && p.Pack == Active(Game)) ?? Packs[0];
        Refresh();
    }

    /// <summary>Le jeu a démarré, fini, etc. : seuls les boutons sont à réévaluer.</summary>
    public void OnGameState() => Changed(nameof(IsIdle));

    private void Refresh()
    {
        var game = Game;
        Rows = Pack is not { } pack ? [] : pack.Mods.Select((m, i) => new ModRowViewModel
        {
            Mod = m,
            IsMissing = !Library.Has(game, m),
            Detail = Describe(game, m),
            CanMoveUp = i > 0,
            Open = new Command(() => OpenPage(game, m), () => m.NexusId > 0),
            Up = new Command(() => { pack.Mods.RemoveAt(i); pack.Mods.Insert(i - 1, m); Finish(); }, () => IsIdle && i > 0),
            Remove = new Command(() => { pack.Mods.RemoveAt(i); Finish(); }, () => IsIdle),
            SetLink = text => ChangeLink(pack, m, text),
        }).ToList();
        _conflict = Pack is null ? "" : FindConflict(game, Pack);
        AllChanged();
        _main.Catalog?.OnPackChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    private string Describe(GameDef game, ModRef m)
    {
        if (!Library.Has(game, m)) return $"À télécharger : {m.FileName}";
        var kind = (Library.AssetDir(game, m) is not null, Library.Natives(game, m).Count > 0) switch
        {
            (true, true) => "Fichiers de jeu et programme (DLL)",
            (false, true) => "Programme (DLL)",
            _ => "Fichiers de jeu",
        };
        return m.NexusId > 0 ? kind : kind + ", sans lien Nexus";
    }

    private string FindConflict(GameDef game, Modpack pack)
    {
        var owner = new Dictionary<string, ModRef>();
        foreach (var m in pack.Mods)
            foreach (var path in Library.AssetPaths(game, m))
            {
                if (owner.TryGetValue(path, out var first) && first != m)
                    return $"« {first.Name} » et « {m.Name} » modifient le même fichier ({Path.GetFileName(path)}). Le plus bas dans la liste l'emporte.";
                owner[path] = m;
            }
        return "";
    }

    /// <summary>Enregistre et met à jour tout ce qui dépend du modpack.</summary>
    private void Finish(bool reload = true)
    {
        _main.SaveSettings();
        if (reload)
        {
            Library.Prune(Game, State.Packs.SelectMany(p => p.Mods));
            Reload();
        }
        else Refresh();
        _main.ModsChanged();
    }

    private void Add(GameDef game, Modpack pack)
    {
        var state = _main.Settings.Game(game.Id);
        state.Packs.Add(pack);
        state.SelectedPack = state.Packs.Count - 1;
        _message = "";
        Finish();
    }

    private string Unique(GameDef game, string name)
    {
        var used = _main.Settings.Game(game.Id).Packs.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = name;
        for (var i = 2; used.Contains(result); i++) result = $"{name} {i}";
        return result;
    }

    private void OpenPage(GameDef game, ModRef m)
    {
        try { _host.OpenUrl(NexusLinks.Page(game, m.NexusId)); }
        catch (LauncherException e) { Message = e.Message; }
    }

    private void ChangeLink(Modpack pack, ModRef m, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var id = NexusLinks.Parse(Game, text);
        if (id == 0) { Message = $"Ce n'est pas un lien Nexus de {Game.Name}. Exemple : nexusmods.com/{Game.NexusSlug}/mods/123"; return; }
        var i = pack.Mods.IndexOf(m);
        if (i < 0) return;
        pack.Mods[i] = m with { NexusId = id };
        _message = "Lien enregistré.";
        Finish(reload: false);
    }

    // ---------- Partage ----------

    private void Share()
    {
        var pack = Pack!;
        if (!_main.CopyText(PackCode.Encode(Game, pack))) { Message = "Copie impossible, réessaie."; return; }
        var orphans = pack.Mods.Count(m => m.NexusId == 0);
        Message = orphans == 0 ? "Code copié : colle-le dans ta discussion avec tes amis."
            : $"Code copié. Attention, {(orphans == 1 ? "un mod n'a" : $"{orphans} mods n'ont")} pas de lien Nexus : tes amis ne sauront pas où le trouver.";
    }

    private void ImportCode()
    {
        try
        {
            var (game, pack) = PackCode.Decode(CodeText);
            _codeText = "";
            _main.Game = _main.Games.First(g => g.Def == game);
            var state = _main.Settings.Game(game.Id);
            var same = state.Packs.FindIndex(p => p.Mods.SequenceEqual(pack.Mods));
            if (same >= 0) { state.SelectedPack = same; Finish(); Message = "Tu as déjà ce modpack, il est sélectionné."; return; }
            pack.Name = Unique(game, pack.Name);
            Add(game, pack);
            var missing = Missing(game).Count;
            Message = missing == 0 ? "Modpack ajouté, tu as déjà tous les mods." : $"Modpack ajouté. Il reste {missing} mod{(missing > 1 ? "s" : "")} à télécharger.";
        }
        catch (LauncherException e) { Message = e.Message; }
    }

    // ---------- Ajout et téléchargement ----------

    public async Task AddModAsync()
    {
        var (game, pack) = (Game, Pack);
        if (pack is null || PickArchive(game) is not { } file) return;
        await RunAsync(() => AddFileAsync(game, pack, file));
    }

    /// <summary>Ouvre la page du mod sur Nexus, puis ajoute au modpack le fichier que le joueur y télécharge.</summary>
    public async Task AddFromNexusAsync(int id, string title)
    {
        var (game, pack) = (Game, Pack);
        if (!IsIdle || !game.SupportsMods) return;
        using var work = new CancellationTokenSource();
        _work = work;
        await RunAsync(async () =>
        {
            var since = DateTime.UtcNow;
            _host.OpenUrl(NexusLinks.Page(game, id));
            Message = $"Sur la page Nexus, télécharge « {title} ». Je le repère dans Téléchargements et je l'ajoute.";
            var file = await DownloadWatcher.WaitNexusAsync(_paths.Downloads, game, id, since, _main.PollEvery, work.Token);
            if (pack is not null) { await AddFileAsync(game, pack, file, id, title); return; }
            // Le modpack n'est créé que si le mod est bon.
            pack = new Modpack { Name = Unique(game, "Mon modpack") };
            await AddFileAsync(game, pack, file, id, title);
            if (pack.Mods.Count == 0) return;
            var state = _main.Settings.Game(game.Id);
            state.Packs.Add(pack);
            state.SelectedPack = state.Packs.Count - 1;
            if (Game == game) Reload();
        });
        _work = null;
        Refresh();
    }

    private async Task AddFileAsync(GameDef game, Modpack pack, string file, int nexusId = 0, string? title = null)
    {
        Message = "Lecture du mod.";
        var hash = await Task.Run(() => ModLibrary.Hash(file));
        // Le fichier est peut-être justement un mod que le modpack attend.
        var expected = pack.Mods.Where(m => m.Hash == hash && !Library.Has(game, m)).ToList();
        if (expected.Count == 0)
        {
            var roots = await Task.Run(() => ModLibrary.FindRoots(file, game));
            var root = roots.Count == 1 ? roots[0] : PickVariant(Path.GetFileName(file), roots);
            if (root is null) { Message = ""; return; }
            var (name, id) = NexusLinks.FromFileName(file);
            if (id == 0 && nexusId > 0) (name, id) = (title ?? name, nexusId);
            if (roots.Count > 1) name += $" ({root.TrimEnd('/').Split('/')[^1]})";
            var mod = new ModRef(hash, name, Path.GetFileName(file), id, root);
            if (pack.Mods.Any(m => m.SameAs(mod))) { Message = "Ce mod est déjà dans le modpack."; return; }
            await Task.Run(() => Library.Install(game, mod, file));
            pack.Mods.Add(mod);
        }
        else foreach (var m in expected) await Task.Run(() => Library.Install(game, m, file));
        _message = title is null ? "Mod ajouté." : $"« {title} » est ajouté à « {pack.Name} ».";
    }

    public async Task DownloadMissingAsync()
    {
        var game = Game;
        using var work = new CancellationTokenSource();
        _work = work;
        await RunAsync(async () =>
        {
            var since = DateTime.UtcNow;
            ModRef? opened = null;
            while (Missing(game) is { Count: > 0 } missing)
            {
                var next = missing[0];
                if (next != opened)
                {
                    opened = next;
                    if (next.NexusId > 0) _host.OpenUrl(NexusLinks.Page(game, next.NexusId));
                    Message = next.NexusId > 0
                        ? $"Sur la page Nexus, télécharge « {next.FileName} ». Je le repère dans Téléchargements."
                        : $"« {next.Name} » n'a pas de lien. Demande « {next.FileName} » à ton ami et mets-le dans Téléchargements.";
                }
                var (mod, file) = await DownloadWatcher.WaitModAsync(_paths.Downloads, missing, since, _main.PollEvery,
                    (m, name) => Message = $"« {name} » n'est pas la version du modpack. Il faut exactement « {m.FileName} ».", work.Token);
                await Task.Run(() => Library.Install(game, mod, file));
                if (Game == game) Refresh();
            }
            _message = "Tous les mods sont installés.";
        });
        _work = null;
        Refresh();
    }

    private async Task RunAsync(Func<Task> action)
    {
        IsBusy = true;
        Refresh();
        try { await action(); }
        catch (OperationCanceledException) { _message = "Téléchargement arrêté."; }
        catch (LauncherException e) { _message = e.Message; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _message = "Un fichier est inaccessible, ou le disque est plein. Réessaie.";
        }
        finally { IsBusy = false; }
        _main.SaveSettings();
        Refresh();
        _main.ModsChanged();
    }
}
