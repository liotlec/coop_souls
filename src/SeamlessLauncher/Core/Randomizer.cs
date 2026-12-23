using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SeamlessLauncher.Core;

/// <summary>Le randomizer d'un jeu. C'est lui qui mélange ; le launcher l'installe, le partage et le charge.</summary>
/// <param name="Exes">Noms possibles de son programme.</param>
/// <param name="Engine">Nom du jeu pour le Mod Engine fourni avec lui. Null : il se charge depuis le dossier du jeu.</param>
/// <param name="LaunchFile">Fichier qu'il écrit quand un mélange a réussi, et efface dès qu'il n'est plus valable.</param>
public sealed record RandomizerDef(string[] Exes, int NexusId, string? Engine, string LaunchFile, string Note)
{
    /// <summary>DLL du randomizer à ne pas charger avec Seamless Co-op.</summary>
    public string? SkippedDll { get; init; }
    public bool InGame => Engine is null;
}

/// <summary>Un mélange terminé.</summary>
/// <param name="Id">Identique chez deux joueurs qui ont la même graine et les mêmes options.</param>
/// <param name="Parts">Options, préréglage d'ennemis, préréglage d'objets ; pour Dark Souls II, ses deux fichiers d'options.</param>
public sealed record RandomizerRun(string Id, string Seed, DateTime WhenUtc, string Version, string[] Parts);

/// <summary>Ce qu'un ami doit reproduire : la même archive et les mêmes options.</summary>
public sealed record RandomizerShare(ModRef Archive, string Version, string Run, string[] Parts);

public sealed class RandomizerState
{
    public ModRef? Archive { get; set; }
    public bool Enabled { get; set; }
    public RandomizerShare? Wanted { get; set; }
    public DateTime WantedUtc { get; set; }
}

public sealed partial class Randomizer(AppPaths paths)
{
    private const long MaxSize = 8L << 30;
    private const string SettingsSection = "RandomizerCommon.Properties.Settings", ConfigLibrary = "System.Configuration.ConfigurationManager";
    private const string EngineExe = "modengine2_launcher.exe";
    private const string OtherLaunchFile = "randomizer-launcher.me3"; // écrit à la place du premier si l'option me3 est cochée
    private static readonly string[] ConfigFiles = ["er_config.txt", "ir_config.txt"];

    /// <summary>L'archive extraite. Pour un randomizer « dans le jeu », sert de copie de référence.</summary>
    private string Dir(GameDef game) => Path.Combine(paths.Data, "Randomizer", game.Id);

    public string? Exe(GameDef game, string? gameDir)
    {
        if (game.Randomizer is not { } def || !Directory.Exists(Dir(game))) return null;
        return def.InGame ? gameDir is null ? null : FindExe(Path.Combine(gameDir, "randomizer"), def) : FindExe(Dir(game), def);
    }

    /// <summary>Faux s'il manque quelque chose, par exemple après le passage d'un antivirus : il faut alors réinstaller.</summary>
    public bool IsComplete(GameDef game, string? gameDir) => Exe(game, gameDir) is { } exe
        && (game.Randomizer!.InGame ? File.Exists(Path.Combine(Root(FindExe(Dir(game), game.Randomizer) ?? exe), "dinput8.dll")) : Find(Path.GetDirectoryName(exe)!, EngineExe) is not null);

    private static string? FindExe(string root, RandomizerDef def) => Find(root, def.Exes);

    private static string? Find(string root, params string[] names) => !Directory.Exists(root) ? null
        : Directory.EnumerateFiles(root, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4 })
            .Where(f => names.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)).OrderBy(f => f.Length).FirstOrDefault();

    public static bool IsArchive(string zip, RandomizerDef def)
    {
        try
        {
            using var stream = new FileStream(zip, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            return archive.Entries.Any(e => def.Exes.Contains(e.Name, StringComparer.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return false; }
    }

    // ---------- Installation ----------

    /// <summary>Installe l'archive. L'ancienne version est gardée à côté, avec ses préréglages.</summary>
    public void Install(GameDef game, string gameDir, string zip)
    {
        var def = game.Randomizer!;
        var temp = Path.Combine(paths.Data, "Temp", Guid.NewGuid().ToString("N"));
        try
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                if (archive.Entries.Sum(e => e.Length) > MaxSize) throw new LauncherException("Ce zip est anormalement gros. Rien n'a été installé.");
                try { archive.ExtractToDirectory(temp); }
                catch (NotSupportedException e) { throw new LauncherException("Ce zip est d'un format inconnu.", e); }
            }
            var exe = FindExe(temp, def) ?? throw new LauncherException($"Ce zip n'est pas le randomizer de {game.Name}.");
            if (def.InGame)
            {
                CheckForeignLoader(Root(exe), gameDir);
                CopyAll(Path.GetDirectoryName(exe)!, Path.Combine(gameDir, "randomizer"));
            }
            var old = Dir(game) + ".ancien";
            if (Directory.Exists(Dir(game)))
            {
                if (Directory.Exists(old)) Directory.Delete(old, true);
                Directory.Move(Dir(game), old);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Dir(game))!);
            Directory.Move(temp, Dir(game));
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void CopyAll(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, f));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(f, target, true);
        }
    }

    /// <summary>
    /// Donne au randomizer le chemin du jeu : sans lui, il ne cherche que dans le dossier Steam habituel.
    /// C'est la valeur par défaut de son réglage « Exe » ; un choix que le joueur y a déjà enregistré reste prioritaire.
    /// </summary>
    public void SetGamePath(GameDef game, string gameDir)
    {
        if (game.Randomizer is not { InGame: false } || Exe(game, gameDir) is not { } exe) return;
        // Selon la façon dont le programme est publié, .NET lit l'un ou l'autre.
        foreach (var file in new[] { Path.ChangeExtension(exe, ".dll.config"), exe + ".config" })
        {
            XDocument xml;
            try { xml = File.Exists(file) ? XDocument.Load(file) : new XDocument(new XElement("configuration")); }
            catch (XmlException) { continue; } // illisible : le randomizer demandera le chemin, comme avant
            if (xml.Root is not { } root) continue;

            // .NET exige que les déclarations soient en tête du fichier.
            if (root.Element("configSections") is not { } sections) root.AddFirst(sections = new XElement("configSections"));
            var group = Child(sections, "sectionGroup", "userSettings", ("type", "System.Configuration.UserSettingsGroup, " + ConfigLibrary));
            Child(group, "section", SettingsSection, ("type", "System.Configuration.ClientSettingsSection, " + ConfigLibrary),
                ("allowExeDefinition", "MachineToLocalUser"), ("requirePermission", "false"));
            var user = Only(root, "userSettings");
            var setting = Child(Only(user, SettingsSection), "setting", "Exe", ("serializeAs", "String"));
            setting.SetElementValue("value", Path.Combine(gameDir, game.ExeName));
            xml.Save(file);
        }

        static XElement Only(XElement parent, string name)
        {
            if (parent.Element(name) is not { } e) parent.Add(e = new XElement(name));
            return e;
        }
        static XElement Child(XElement parent, string tag, string name, params (string Key, string Value)[] attributes)
        {
            if (parent.Elements(tag).FirstOrDefault(e => (string?)e.Attribute("name") == name) is { } found) return found;
            var e = new XElement(tag, new XAttribute("name", name), attributes.Select(a => new XAttribute(a.Key, a.Value)));
            parent.Add(e);
            return e;
        }
    }

    // ---------- Le mélange ----------

    /// <summary>Le mélange actuel, ou null s'il reste à faire.</summary>
    public RandomizerRun? ReadRun(GameDef game, string? gameDir)
    {
        if (Exe(game, gameDir) is not { } exe) return null;
        var home = Path.GetDirectoryName(exe)!;
        try { return game.Randomizer!.InGame ? ReadConfigs(game, home) : ReadLog(game.Randomizer, home); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? LaunchFile(RandomizerDef def, string home) =>
        new[] { def.LaunchFile, OtherLaunchFile }.Select(f => Path.Combine(home, f)).FirstOrDefault(File.Exists);

    private static RandomizerRun? ReadLog(RandomizerDef def, string home)
    {
        var logs = Path.Combine(home, "spoiler_logs");
        if (LaunchFile(def, home) is not { } launch || !Directory.Exists(logs)) return null;
        // Le nom commence par la date : le dernier par ordre alphabétique est le plus récent.
        var log = Directory.EnumerateFiles(logs, "*.txt").Where(f => LogName().IsMatch(Path.GetFileName(f))).Max(StringComparer.Ordinal);
        if (log is null) return null;
        var name = LogName().Match(Path.GetFileName(log));

        string options = "", version = "";
        StringBuilder enemies = new(), items = new();
        StringBuilder? section = null;
        using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        for (var blank = 0; blank < 10 && reader.ReadLine() is { } line;)
        {
            blank = line == "" ? blank + 1 : 0;
            if (line == "") section = null;
            else if (line == "-- Enemy preset") section = enemies;
            else if (line == "-- Item preset") section = items;
            else if (section is not null) section.Append(line).Append('\n');
            else if (options == "" && line.StartsWith("Options and seed: ", StringComparison.Ordinal)) options = line["Options and seed: ".Length..];
            else if (version == "" && line.StartsWith("Version: ", StringComparison.Ordinal)) version = line["Version: ".Length..];
        }
        if (options == "") return null;
        return new($"{name.Groups["seed"].Value}_{name.Groups["hash"].Value}", name.Groups["seed"].Value.Replace('_', '/'),
            File.GetLastWriteTimeUtc(launch), version, [options, enemies.ToString(), items.ToString()]);
    }

    private RandomizerRun? ReadConfigs(GameDef game, string home)
    {
        var output = Path.Combine(home, "Param");
        var configs = ConfigFiles.Select(f => Path.Combine(home, f)).ToList();
        if (!Directory.Exists(output) || !configs.Any(File.Exists)) return null;
        var when = Directory.EnumerateFiles(output, "*", SearchOption.AllDirectories).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max();
        if (when <= Directory.GetCreationTimeUtc(Dir(game))) return null; // fichiers d'origine, pas un mélange
        string[] parts = [.. configs.Select(f => File.Exists(f) ? File.ReadAllText(f).ReplaceLineEndings("\n") : "")];
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\0", parts))))[..12];
        var seeds = parts.Select(p => ConfigSeed().Match(p)).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct();
        return new(id, string.Join('/', seeds), when, "", parts);
    }

    /// <summary>Dépose les options d'un ami là où le randomizer sait les lire. Renvoie la suite à afficher et le texte à copier.</summary>
    public (string Next, string? Clipboard) Apply(GameDef game, string gameDir, RandomizerShare share)
    {
        var home = Path.GetDirectoryName(Exe(game, gameDir) ?? throw new LauncherException("Le randomizer est introuvable. Réinstalle-le."))!;
        if (game.Randomizer!.InGame)
        {
            for (var i = 0; i < ConfigFiles.Length; i++)
                if (share.Parts[i] != "") File.WriteAllText(Path.Combine(home, ConfigFiles[i]), share.Parts[i]);
            return ("Les options de ton ami sont en place. Dans le randomizer, ne change rien et clique sur « Randomize ».", null);
        }
        if (game == Games.EldenRing)
        {
            var file = Path.Combine(home, $"Groupe {share.Run}.randomizeopt");
            var text = $"Game: \"ER\"\nVersion: {JsonSerializer.Serialize(share.Version)}\nOptions: {JsonSerializer.Serialize(share.Parts[0])}\n";
            if (share.Parts[1] != "") text += $"EnemyPreset: {JsonSerializer.Serialize(share.Parts[1])}\n";
            if (share.Parts[2] != "") text += $"ItemPreset: {JsonSerializer.Serialize(share.Parts[2])}\n";
            File.WriteAllText(file, text);
            return ("Dans le randomizer : menu Options, « Import options file ». Colle le chemin du fichier (déjà copié) et ouvre-le, puis clique sur « Randomize ».", file);
        }
        var preset = PresetName().Match(share.Parts[0]);
        if (preset.Success && share.Parts[1] != "")
        {
            var file = Path.Combine(home, "presets", preset.Groups[1].Value + ".txt");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            if (!File.Exists(file)) File.WriteAllText(file, share.Parts[1]);
        }
        return ("Dans le randomizer : « Share or reset options ». Remplace le texte par celui de ton ami (déjà copié), valide, puis clique sur « Randomize ».", share.Parts[0]);
    }

    // ---------- Lancement ----------

    /// <summary>Commande du Mod Engine fourni avec le randomizer, le seul que son auteur garantit.</summary>
    public (string Exe, string[] Args) Launch(GameDef game, string gameDir, Modpack? pack, ModLibrary library)
    {
        var def = game.Randomizer!;
        var exe = Exe(game, gameDir);
        var home = exe is null ? null : Path.GetDirectoryName(exe)!;
        if (home is null || LaunchFile(def, home) is not { } launch) throw new LauncherException("Le mélange n'est plus valable. Ouvre le randomizer et relance-le.");
        var engine = Find(home, EngineExe) ?? throw new LauncherException("Il manque Mod Engine dans le randomizer. Réinstalle-le depuis l'onglet Randomizer.");

        var written = File.ReadAllText(launch);
        var isMe3 = Path.GetFileName(launch) == OtherLaunchFile;
        var dlls = isMe3 ? Me3Native().Matches(written).Select(m => m.Groups[1].Value).ToList()
            : Unquote(DllList().Match(written).Groups[1].Value);
        var mods = isMe3 ? Me3Package().Matches(written).Select(m => m.Groups[1].Value).ToList()
            : ModPath().Matches(written).SelectMany(m => Unquote(m.Groups[1].Value)).ToList();
        if (mods.Count == 0) mods.Add(home);

        var seamless = ModInstaller.FindDll(game, gameDir);
        dlls.RemoveAll(d => Same(d, seamless) || (def.SkippedDll is not null && Same(d, def.SkippedDll)) || !File.Exists(d));
        dlls.Add(seamless);
        foreach (var mod in pack?.Mods ?? [])
        {
            dlls.AddRange(library.Natives(game, mod));
        }
        // Pour Mod Engine, le premier de la liste l'emporte : l'ordre du modpack est donc inversé.
        foreach (var mod in Enumerable.Reverse(pack?.Mods ?? []))
            if (library.AssetDir(game, mod) is { } assets) mods.Add(assets);

        var text = new StringBuilder("[modengine]\ndebug = false\nexternal_dlls = [\n");
        foreach (var d in dlls) text.Append($"    {Me3.Quote(d)},\n");
        text.Append("]\n\n[extension.mod_loader]\nenabled = true\nloose_params = false\nmods = [\n");
        for (var i = 0; i < mods.Count; i++) text.Append($"    {{ enabled = true, name = \"mod{i}\", path = {Me3.Quote(mods[i])} }},\n");
        text.Append("]\n");
        var file = Path.Combine(paths.Data, "Profils", game.Id + "-randomizer.toml");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text.ToString());
        return (engine, ["-t", def.Engine!, "-p", Path.Combine(gameDir, game.ExeName), "-c", file]);

        static bool Same(string a, string b) => Path.GetFileName(a).Equals(Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> Unquote(string text) =>
        [.. JsonText().Matches(text).Select(m => JsonSerializer.Deserialize<string>(m.Value)!)];

    /// <summary>
    /// Pour un randomizer qui se charge depuis le dossier du jeu : met son chargeur en place juste pour la partie,
    /// et le retire ensuite. Sinon le jeu lancé depuis Steam irait en ligne avec des fichiers modifiés.
    /// </summary>
    public void SetLoader(GameDef game, string gameDir, bool on)
    {
        if (game.Randomizer is not { InGame: true } def || FindExe(Dir(game), def) is not { } exe) return;
        var root = Root(exe);
        if (on) CheckForeignLoader(root, gameDir);
        foreach (var source in Directory.EnumerateFiles(root).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".dll" or ".ini"))
        {
            var target = Path.Combine(gameDir, Path.GetFileName(source));
            if (!source.EndsWith(".ini", StringComparison.OrdinalIgnoreCase))
            {
                if (on) File.Copy(source, target, true);
                else if (SameContent(source, target)) File.Delete(target);
                continue;
            }
            // Un .ini que le joueur a adapté est gardé ; seul l'accès au réseau, nécessaire à la co-op, est ouvert.
            var ours = ModIni.Set(ModIni.Load(source), "blockNetworkAccess", "0");
            if (on) ModIni.Save(target, File.Exists(target) ? ModIni.Set(ModIni.Load(target), "blockNetworkAccess", "0") : ours);
            else if (File.Exists(target) && ModIni.Load(target) == ours) File.Delete(target);
        }
    }

    private static string Root(string exe) => Path.GetDirectoryName(Path.GetDirectoryName(exe)!)!;

    private static void CheckForeignLoader(string root, string gameDir)
    {
        var (ours, theirs) = (Path.Combine(root, "dinput8.dll"), Path.Combine(gameDir, "dinput8.dll"));
        if (File.Exists(theirs) && !SameContent(ours, theirs))
            throw new LauncherException("Un autre mod utilise déjà dinput8.dll dans le dossier du jeu. Retire-le pour utiliser le randomizer.");
    }

    private static bool SameContent(string a, string b) =>
        File.Exists(a) && File.Exists(b) && new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    // « 2026-12-23_14.10.05_log_12345_678_54321.txt » : graine, seconde graine éventuelle, empreinte des options.
    [GeneratedRegex(@"^[\d._-]+_log_(?<seed>\d+(?:_\d+)?)_(?<hash>-?\d+)\.txt$")] private static partial Regex LogName();
    [GeneratedRegex(@"^#SEED\s+(\d+)", RegexOptions.Multiline)] private static partial Regex ConfigSeed();
    [GeneratedRegex(@"--preset ([\w][\w .()'-]*)$")] private static partial Regex PresetName();
    [GeneratedRegex(@"external_dlls\s*=\s*\[(.*?)^\s*\]", RegexOptions.Singleline | RegexOptions.Multiline)] private static partial Regex DllList();
    [GeneratedRegex("""\bpath\s*=\s*("(?:[^"\\]|\\.)*")""")] private static partial Regex ModPath();
    [GeneratedRegex("""
        "(?:[^"\\]|\\.)*"
        """)] private static partial Regex JsonText();
    [GeneratedRegex(@"\[\[natives\]\]\s*path = '''(.*?)'''")] private static partial Regex Me3Native();
    [GeneratedRegex(@"\[\[packages\]\]\s*id = [^\r\n]*\s*path = '''(.*?)'''")] private static partial Regex Me3Package();
}

/// <summary>Code à coller dans une discussion : version exacte du randomizer et options. Ni fichiers, ni mot de passe.</summary>
public static partial class RandomizerCode
{
    private const string Prefix = "SEAMLESSR1-";
    private const int MaxOptions = 4000, MaxPart = 100_000;

    public static string Encode(GameDef game, RandomizerShare share)
    {
        using var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.UTF8, true))
        {
            w.Write(game.Id);
            w.Write(Convert.FromHexString(share.Archive.Hash));
            w.Write(share.Archive.FileName);
            w.Write(share.Version);
            w.Write(share.Run);
            w.Write7BitEncodedInt(share.Parts.Length);
            foreach (var p in share.Parts) w.Write(p);
        }
        return ShareText.Seal(Prefix, raw.ToArray());
    }

    public static (GameDef Game, RandomizerShare Share) Decode(string text)
    {
        var raw = ShareText.Open(Prefix, text, "un code de randomizer");
        try
        {
            using var r = new BinaryReader(new MemoryStream(raw), Encoding.UTF8);
            var id = r.ReadString();
            var game = Games.All.FirstOrDefault(g => g.Id == id && g.Randomizer is not null)
                ?? throw new LauncherException("Ce code est pour un jeu dont cette version du launcher ne gère pas le randomizer.");
            var hash = r.ReadBytes(16);
            var file = r.ReadString();
            var version = r.ReadString();
            var run = r.ReadString();
            var parts = new string[r.Read7BitEncodedInt() is var n && n == (game.Randomizer!.InGame ? 2 : 3) ? n : throw new InvalidDataException()];
            for (var i = 0; i < parts.Length; i++) parts[i] = r.ReadString();
            var engine = !game.Randomizer.InGame;
            if (hash.Length != 16 || file.Length is 0 or > 200 || file.Any(char.IsControl) || version.Length > 40 || version.Any(char.IsControl)
                || !RunId().IsMatch(run) || parts.Any(p => p.Length > MaxPart || p.Any(c => char.IsControl(c) && c is not ('\n' or '\t')))
                || (engine && (parts[0].Length is 0 or > MaxOptions || parts[0].Any(char.IsControl))) || parts.All(p => p == ""))
                throw new InvalidDataException();
            return (game, new(new ModRef(Convert.ToHexStringLower(hash), "Randomizer", file, game.Randomizer.NexusId, ""), version, run, parts));
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new LauncherException("Ce code de randomizer est illisible.", e);
        }
    }

    [GeneratedRegex(@"^[a-z0-9_-]{1,60}$")] private static partial Regex RunId();
}
