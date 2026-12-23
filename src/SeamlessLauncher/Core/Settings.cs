using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SeamlessLauncher.Core;

public sealed class Group
{
    public string Name { get; set; } = "";
    /// <summary>Mot de passe chiffré par Windows pour ce compte (DPAPI).</summary>
    public string Secret { get; set; } = "";
}

public sealed class GameState
{
    public string? CustomDir { get; set; }
    public string? Version { get; set; }
    public string? Fingerprint { get; set; }
    public LatestMod? Latest { get; set; }
    public DateTime LatestCheckedUtc { get; set; }
    public List<Modpack> Packs { get; set; } = [];
    /// <summary>-1 : jouer sans mods.</summary>
    public int SelectedPack { get; set; } = -1;
    public RandomizerState Randomizer { get; set; } = new();
}

public sealed class Settings
{
    public List<Group> Groups { get; set; } = [];
    public int SelectedGroup { get; set; }
    public string SelectedGame { get; set; } = "er";
    public bool BackupSaves { get; set; } = true;
    public Dictionary<string, GameState> Games { get; set; } = [];

    public GameState Game(string id) => Games.TryGetValue(id, out var g) ? g : Games[id] = new();
}

public sealed class SettingsStore(string dataDir)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path = Path.Combine(dataDir, "reglages.json");

    public Settings Load()
    {
        if (!File.Exists(_path)) return new();
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(_path)) ?? new(); }
        catch (JsonException)
        {
            File.Move(_path, _path + ".illisible", true);
            return new();
        }
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(settings, Options));
        File.Move(_path + ".tmp", _path, true);
    }
}

public static class Secrets
{
    private static readonly string[] Words =
    [
        "braise", "corbeau", "lanterne", "rempart", "cendre", "racine", "clocher", "brume", "heaume", "falaise",
        "armure", "bouclier", "caverne", "chapelle", "chevalier", "couronne", "crypte", "dague", "donjon", "dragon",
        "eclipse", "enclume", "epine", "flamme", "forge", "gargouille", "glacier", "gouffre", "grotte", "hache",
        "herse", "ivoire", "jardin", "labyrinthe", "lame", "loup", "lune", "marais", "marteau", "miroir",
        "moulin", "muraille", "nuage", "obsidienne", "orage", "ossuaire", "palais", "pelerin", "phare", "pierre",
        "plume", "poterne", "relique", "ronce", "sablier", "sentier", "serpent", "statue", "talisman", "tempete",
        "torche", "tour", "vallon", "voute",
    ];

    public static string Generate()
    {
        string Word() => Words[RandomNumberGenerator.GetInt32(Words.Length)];
        return $"{Word()}-{Word()}-{Word()}-{RandomNumberGenerator.GetInt32(100, 1000)}";
    }

    public static string Protect(string text) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));

    /// <summary>Vide si le fichier vient d'un autre compte ou d'un autre PC.</summary>
    public static string Unprotect(string secret)
    {
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or FormatException) { return ""; }
    }
}
