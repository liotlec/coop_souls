using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SeamlessLauncher.Core;

namespace SeamlessLauncher;

public sealed class CatalogRowViewModel(NexusMod mod, ICommand add, ICommand open) : Observable
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");
    private ImageSource? _image;
    private bool _isInPack;

    public NexusMod Mod => mod;
    public string Name => mod.Name;
    public string Summary => mod.Summary;
    public string Detail => string.Join(" · ", new[]
    {
        mod.Downloads.ToString("N0", French) + " téléchargements",
        "mis à jour " + mod.UpdatedUtc.ToLocalTime().ToString("MMM yyyy", French),
        mod.Author == "" ? "" : "par " + mod.Author,
    }.Where(s => s != ""));
    public string AddName => $"Ajouter {mod.Name}";
    public string OpenName => $"Voir {mod.Name} sur Nexus";
    public ICommand Add => add;
    public ICommand Open => open;
    public ImageSource? Image { get => _image; set { _image = value; Changed(); } }
    public bool IsInPack { get => _isInPack; set { _isInPack = value; Changed(); Changed(nameof(AddLabel)); } }
    public string AddLabel => IsInPack ? "Ajouté" : "Ajouter";
}

/// <summary>L'onglet Catalogue : cherche sur Nexus Mods, et confie l'ajout au modpack à <see cref="ModsViewModel"/>.</summary>
public sealed class CatalogViewModel : Observable
{
    private readonly MainViewModel _main;
    private readonly INexusCatalog _nexus;
    private readonly IGameHost _host;
    private string _text = "", _asked = "", _status = "";
    private int _read, _total;
    private CancellationTokenSource? _work;

    public ObservableCollection<CatalogRowViewModel> Rows { get; } = [];
    public ICommand Search { get; }
    public ICommand Popular { get; }
    public ICommand More { get; }

    public CatalogViewModel(MainViewModel main, INexusCatalog nexus, IGameHost host)
    {
        (_main, _nexus, _host) = (main, nexus, host);
        Search = new Command(() => _ = SearchAsync(Text), () => IsSupported);
        Popular = new Command(() => { Text = ""; _ = SearchAsync(""); }, () => IsSupported);
        More = new Command(() => _ = LoadAsync(), () => HasMore);
    }

    private GameDef Game => _main.Game.Def;
    public string Text { get => _text; set { _text = value; Changed(); } }
    private const string Intro = "Cherche un mod par son nom. Tu le télécharges sur le site de Nexus, et le launcher l'ajoute à ton modpack.";
    public string Status { get => _status == "" ? Intro : _status; private set { _status = value; Changed(); } }
    public bool IsSupported => Game.SupportsMods;
    public bool IsUnsupported => !IsSupported;
    public bool IsSearching => _work is not null;
    public bool HasMore => !IsSearching && _read < _total;
    public string Target => (_main.Mods.Pack is null ? "Le premier mod ajouté crée un modpack." : $"Les mods ajoutés vont dans « {_main.Mods.Selected!.Label} ».")
        + " Lis la page du mod : tous ne marchent pas avec Seamless Co-op.";

    public void OnGameSwitched()
    {
        _work?.Cancel();
        _work = null;
        Rows.Clear();
        (_text, _asked, _status, _read, _total) = ("", "", "", 0, 0);
        AllChanged();
    }

    /// <summary>Le modpack a changé : les fiches disent ce qu'il contient déjà.</summary>
    public void OnPackChanged()
    {
        var ids = _main.Mods.Pack?.Mods.Select(m => m.NexusId).ToHashSet() ?? [];
        foreach (var r in Rows) r.IsInPack = ids.Contains(r.Mod.Id);
        Changed(nameof(Target));
    }

    public Task SearchAsync(string text)
    {
        text = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (text.Length is 1 or > 100) { Status = text.Length == 1 ? "Écris au moins deux lettres." : "Ce texte est trop long."; return Task.CompletedTask; }
        Rows.Clear();
        (_asked, _read, _total) = (text, 0, 0);
        return LoadAsync();
    }

    private async Task LoadAsync()
    {
        _work?.Cancel();
        using var work = new CancellationTokenSource();
        _work = work;
        Status = "Recherche sur Nexus Mods.";
        AllChanged();
        var status = "";
        try
        {
            var page = await _nexus.SearchAsync(Game, _asked, _read, work.Token);
            if (_work != work) return;
            _read += page.Read;
            _total = page.Read == 0 ? _read : page.Total;
            var known = Rows.Select(r => r.Mod.Id).ToHashSet();
            var added = page.Mods.Where(m => !known.Contains(m.Id)).Select(Row).ToList();
            foreach (var r in added) Rows.Add(r);
            OnPackChanged();
            status = Rows.Count == 0 && !(_read < _total) ? "Aucun mod trouvé. Les noms sont le plus souvent en anglais : essaie « armor » plutôt que « armure »."
                : _asked == "" ? "Les mods les plus téléchargés." : _total == 1 ? "1 mod trouvé." : $"{_total.ToString("N0", CultureInfo.GetCultureInfo("fr-FR"))} mods trouvés, les plus téléchargés d'abord.";
            _ = LoadImagesAsync(added);
        }
        catch (OperationCanceledException) { }
        catch (LauncherException e) { status = e.Message; }
        if (_work != work) return; // une autre recherche a pris la suite
        _work = null;
        _status = status;
        AllChanged();
        CommandManager.InvalidateRequerySuggested();
    }

    private CatalogRowViewModel Row(NexusMod m)
    {
        var game = Game;
        return new(m, new Command(() => _ = _main.Mods.AddFromNexusAsync(m.Id, m.Name), () => _main.Mods.IsIdle),
            new Command(() => { try { _host.OpenUrl(NexusLinks.Page(game, m.Id)); } catch (LauncherException e) { Status = e.Message; } }));
    }

    private async Task LoadImagesAsync(IReadOnlyList<CatalogRowViewModel> rows)
    {
        using var few = new SemaphoreSlim(4);
        await Task.WhenAll(rows.Where(r => r.Mod.Image is not null).Select(async r =>
        {
            await few.WaitAsync();
            try
            {
                if (Rows.Contains(r) && await _nexus.ImageAsync(r.Mod.Image!, default) is { } bytes) r.Image = await Task.Run(() => Decode(bytes));
            }
            finally { few.Release(); }
        }));
    }

    /// <summary>Null si Windows ne sait pas lire ce format : Nexus envoie du WebP.</summary>
    private static BitmapImage? Decode(byte[] bytes)
    {
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            image.DecodePixelWidth = 320;
            image.StreamSource = new MemoryStream(bytes);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception e) when (e is NotSupportedException or IOException or ArgumentException or InvalidOperationException
            or OverflowException or System.Runtime.InteropServices.COMException) { return null; }
    }
}
