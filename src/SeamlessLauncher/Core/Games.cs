namespace SeamlessLauncher.Core;

/// <summary>Tout ce qui distingue un jeu d'un autre. Ajouter un jeu = ajouter une entrée ici.</summary>
public sealed record GameDef(
    string Id,
    string Name,
    int SteamAppId,
    string ExePath,        // exécutable du jeu, relatif au dossier Steam du jeu
    string LauncherExe,
    string IniName,
    string Repo,           // dépôt GitHub de l'auteur du mod
    string? NexusUrl,      // null : téléchargement automatique depuis GitHub
    Environment.SpecialFolder SaveRoot,
    string SavePath)
{
    /// <summary>Dossier du mod, à côté de l'exécutable du jeu.</summary>
    public string ModFolder { get; init; } = "SeamlessCoop";
    /// <summary>Faux si les joueurs se rejoignent depuis le jeu, sans mot de passe dans le .ini.</summary>
    public bool UsesPassword { get; init; } = true;
    /// <summary>Empreintes relevées à la main (adresse du zip → SHA-256), pour les versions que GitHub publie sans empreinte.</summary>
    public IReadOnlyDictionary<string, string> KnownHashes { get; init; } = new Dictionary<string, string>();

    /// <summary>Nom du jeu pour me3, le chargeur de mods. Null : me3 ne gère pas ce jeu.</summary>
    public string? Me3Id { get; init; }
    public string NexusSlug { get; init; } = "";
    public bool SupportsMods => Me3Id is not null;

    public string ProcessName => Path.GetFileNameWithoutExtension(ExePath);
    public string ExeName => Path.GetFileName(ExePath);
    public bool IsAutomatic => NexusUrl is null;
}

public static class Games
{
    public static readonly GameDef EldenRing = new("er", "Elden Ring", 1245620,
        @"Game\eldenring.exe", "ersc_launcher.exe", "ersc_settings.ini",
        "yuiamoroll/EldenRingSeamlessCoopRelease", null,
        Environment.SpecialFolder.ApplicationData, "EldenRing") { Me3Id = "eldenring", NexusSlug = "eldenring" };

    public static readonly GameDef DarkSouls3 = new("ds3", "Dark Souls III", 374320,
        @"Game\DarkSoulsIII.exe", "ds3sc_launcher.exe", "ds3sc_settings.ini",
        "yuiamoroll/DarkSouls3SeamlessCoopRelease", "https://www.nexusmods.com/darksouls3/mods/1895?tab=files",
        Environment.SpecialFolder.ApplicationData, "DarkSoulsIII") { Me3Id = "darksouls3", NexusSlug = "darksouls3" };

    public static readonly GameDef DarkSoulsRemastered = new("dsr", "Dark Souls Remastered", 570940,
        "DarkSoulsRemastered.exe", "ds1sc_launcher.exe", "ds1sc_settings.ini",
        "yuiamoroll/DarkSouls1SeamlessCoopRelease", "https://www.nexusmods.com/darksoulsremastered/mods/899?tab=files",
        Environment.SpecialFolder.MyDocuments, @"NBGI\DARK SOULS REMASTERED");

    // Seule l'édition Scholar of the First Sin est prise en charge par le mod.
    public static readonly GameDef DarkSouls2 = new("ds2", "Dark Souls II", 335300,
        @"Game\DarkSoulsII.exe", "ds2sc_launcher.exe", "ds2sc_settings.ini",
        "yuiamoroll/DarkSouls2SeamlessCoopRelease", null,
        Environment.SpecialFolder.ApplicationData, "DarkSoulsII");

    public static readonly GameDef ArmoredCore6 = new("ac6", "Armored Core VI", 1888160,
        @"Game\armoredcore6.exe", "ac6_for_coop_launcher.exe", "ac6_coop_settings.ini",
        "yuiamoroll/ArmoredCoreVICoopRelease", null,
        Environment.SpecialFolder.ApplicationData, "ArmoredCore6")
    {
        ModFolder = "AC6Coop",
        Me3Id = "armoredcore6",
        NexusSlug = "armoredcore6firesofrubicon",
        UsesPassword = false,
        KnownHashes = new Dictionary<string, string>
        {
            ["https://github.com/yuiamoroll/ArmoredCoreVICoopRelease/releases/download/v0.2.0/ac6_coop_alpha_ver_0.2.0.zip"] =
                "6dd89d30197d8315544fde5210029fd12f24e2dd4e71820b4a92978790325089",
        },
    };

    public static readonly IReadOnlyList<GameDef> All = [EldenRing, DarkSouls3, DarkSoulsRemastered, DarkSouls2, ArmoredCore6];
}
