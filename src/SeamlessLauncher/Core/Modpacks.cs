using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SeamlessLauncher.Core;

/// <summary>Un mod précis : l'empreinte désigne exactement un fichier, pour que tout le groupe ait le même.</summary>
/// <param name="Hash">16 premiers octets du SHA-256 de l'archive, en hexadécimal.</param>
/// <param name="NexusId">Numéro de la page Nexus, 0 s'il est inconnu.</param>
/// <param name="Root">Dossier utilisé dans l'archive, quand elle propose plusieurs variantes.</param>
public sealed record ModRef(string Hash, string Name, string FileName, int NexusId, string Root)
{
    public bool SameAs(ModRef other) => Hash == other.Hash && Root == other.Root;
}

public sealed class Modpack
{
    public string Name { get; set; } = "";
    /// <summary>Du moins au plus prioritaire : en cas de conflit, le dernier l'emporte.</summary>
    public List<ModRef> Mods { get; set; } = [];
}

/// <summary>
/// Transforme un modpack en code à coller dans une discussion, et inversement.
/// Le code ne contient que la liste : ni fichiers, ni mot de passe, ni adresse internet libre.
/// </summary>
public static class PackCode
{
    private const string Prefix = "SEAMLESS1-";
    private const int MaxMods = 200, MaxText = 200;

    public static string Encode(GameDef game, Modpack pack)
    {
        using var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.UTF8, true))
        {
            w.Write(game.Id);
            w.Write(Clip(pack.Name));
            w.Write7BitEncodedInt(pack.Mods.Count);
            foreach (var m in pack.Mods)
            {
                w.Write(Convert.FromHexString(m.Hash));
                w.Write7BitEncodedInt(m.NexusId);
                w.Write(Clip(m.Name));
                w.Write(Clip(m.FileName));
                w.Write(m.Root);
            }
        }
        return ShareText.Seal(Prefix, raw.ToArray());
    }

    public static (GameDef Game, Modpack Pack) Decode(string text)
    {
        var raw = ShareText.Open(Prefix, text, "un code de modpack");
        try
        {
            using var r = new BinaryReader(new MemoryStream(raw), Encoding.UTF8);
            var id = r.ReadString();
            var game = Games.All.FirstOrDefault(g => g.Id == id && g.SupportsMods)
                ?? throw new LauncherException("Ce modpack est pour un jeu que cette version du launcher ne gère pas.");
            var pack = new Modpack { Name = Text(r, false) };
            var count = r.Read7BitEncodedInt();
            if (count is < 0 or > MaxMods) throw new InvalidDataException();
            for (var i = 0; i < count; i++)
            {
                var hash = r.ReadBytes(16);
                if (hash.Length != 16) throw new InvalidDataException();
                var nexus = r.Read7BitEncodedInt();
                if (nexus < 0) throw new InvalidDataException();
                pack.Mods.Add(new ModRef(Convert.ToHexStringLower(hash), Text(r, false), Text(r, true), nexus, Text(r, true, 1000)));
            }
            return (game, pack);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or FormatException or ArgumentException)
        {
            throw new LauncherException("Ce code de modpack est illisible.", e);
        }
    }

    private static string Text(BinaryReader r, bool canBeEmpty, int max = MaxText)
    {
        var s = r.ReadString();
        if (s.Length > max || s.Any(char.IsControl) || (!canBeEmpty && string.IsNullOrWhiteSpace(s))) throw new InvalidDataException();
        return s;
    }

    private static string Clip(string s) => s.Length <= MaxText ? s : s[..MaxText];
}

/// <summary>Compresse des données en un texte facile à coller, avec une somme de contrôle contre les copies incomplètes.</summary>
public static class ShareText
{
    private const int MaxSize = 256 * 1024;

    public static string Seal(string prefix, byte[] raw)
    {
        using var packed = new MemoryStream();
        using (var z = new BrotliStream(packed, CompressionLevel.SmallestSize, true)) z.Write(raw);
        var body = packed.ToArray();
        return prefix + Convert.ToBase64String([.. Check(body), .. body]).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    public static byte[] Open(string prefix, string text, string what)
    {
        // Le code peut être entouré de texte, ou coupé par des retours à la ligne.
        foreach (var candidate in new[] { text, Regex.Replace(text, @"\s+", "") })
        {
            var m = Regex.Match(candidate, prefix + "([A-Za-z0-9_-]+)");
            if (m.Success && m.Length < MaxSize && Unwrap(m.Groups[1].Value) is { } body) return Unpack(body);
        }
        throw new LauncherException(text.Contains(prefix, StringComparison.Ordinal)
            ? "Ce code est incomplet ou abîmé. Demande à ton ami de le copier de nouveau."
            : $"Ce n'est pas {what}. Il commence par {prefix}");
    }

    private static byte[]? Unwrap(string code)
    {
        try
        {
            var bytes = Convert.FromBase64String(code.Replace('-', '+').Replace('_', '/') + new string('=', (4 - code.Length % 4) % 4));
            return bytes.Length > 4 && Check(bytes[4..]).AsSpan().SequenceEqual(bytes.AsSpan(0, 4)) ? bytes[4..] : null;
        }
        catch (FormatException) { return null; }
    }

    private static byte[] Unpack(byte[] body)
    {
        try
        {
            using var z = new BrotliStream(new MemoryStream(body), CompressionMode.Decompress);
            var raw = new byte[MaxSize];
            var size = z.ReadAtLeast(raw, MaxSize, false);
            return size < MaxSize ? raw[..size] : throw new InvalidDataException();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or InvalidOperationException) { throw new LauncherException("Ce code est illisible.", e); }
    }

    private static byte[] Check(byte[] body) => SHA256.HashData(body)[..4];
}

public static partial class NexusLinks
{
    public static string Page(GameDef game, int id) => $"https://www.nexusmods.com/{game.NexusSlug}/mods/{id}?tab=files";

    /// <summary>Accepte l'adresse d'une page de ce jeu ou un simple numéro. Renvoie 0 si ce n'est pas valable.</summary>
    public static int Parse(GameDef game, string text)
    {
        text = text.Trim();
        var m = Link().Match(text);
        if (m.Success && !m.Groups["game"].Value.Equals(game.NexusSlug, StringComparison.OrdinalIgnoreCase)) return 0;
        return int.TryParse(m.Success ? m.Groups["id"].Value : text, out var id) && id > 0 ? id : 0;
    }

    /// <summary>Nexus met le numéro de la page dans le nom des fichiers téléchargés.</summary>
    public static (string Name, int Id) FromFileName(string file)
    {
        var stem = Copy().Replace(Path.GetFileNameWithoutExtension(file), "");
        foreach (var format in new[] { Classic(), Dotted() })
        {
            var m = format.Match(stem);
            if (m.Success && int.TryParse(m.Groups["id"].Value, out var id))
                return (Clean(m.Groups["name"].Value), id);
        }
        return (Clean(stem), 0);
    }

    private static string Clean(string s)
    {
        s = s.Contains(' ') ? s : s.Replace('.', ' ').Replace('_', ' ');
        s = Regex.Replace(s, @"\s+", " ").Trim(' ', '-');
        return s.Length == 0 ? "Mod" : s;
    }

    [GeneratedRegex(@"^(?:https?://)?(?:www\.)?nexusmods\.com/(?<game>[a-z0-9]+)/mods/(?<id>\d+)", RegexOptions.IgnoreCase)] private static partial Regex Link();
    // « Nom-1234-1-0-1700000000 »
    [GeneratedRegex(@"^(?<name>.+?)-(?<id>\d{1,6})-(?:[\w.]+-)*\d{9,11}$")] private static partial Regex Classic();
    // « Nom.v1.0.1234.1.0.2026-11-16T00-00Z.AbCdEf.3 »
    [GeneratedRegex(@"^(?<name>.+)\.(?<id>\d{3,6})\.\d+(?:\.\d+)*\.\d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z\..+$")] private static partial Regex Dotted();
    [GeneratedRegex(@" \(\d+\)$")] private static partial Regex Copy();
}
