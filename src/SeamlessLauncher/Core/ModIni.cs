using System.Text;
using System.Text.RegularExpressions;

namespace SeamlessLauncher.Core;

/// <summary>Modifie le .ini du mod ligne par ligne : commentaires, ordre et octets inconnus restent intacts.</summary>
public static partial class ModIni
{
    public const string PasswordKey = "cooppassword";

    public static string Load(string path) => Encoding.Latin1.GetString(File.ReadAllBytes(path));

    public static void Save(string path, string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) return;
        File.WriteAllBytes(path, bytes);
    }

    public static string? Get(string text, string key) =>
        Entries().Matches(text).FirstOrDefault(m => Is(m, key))?.Groups["value"].Value.Trim();

    public static string Set(string text, string key, string value)
    {
        var found = false;
        var result = Entries().Replace(text, m =>
        {
            if (!Is(m, key)) return m.Value;
            found = true;
            return m.Groups["head"].Value + " " + value;
        });
        return found ? result : throw new LauncherException($"Le réglage « {key} » est introuvable dans le fichier du mod.");
    }

    /// <summary>Reporte les réglages de l'ancien fichier dans le nouveau, pour les clés qui existent encore.</summary>
    public static string Merge(string fresh, string old)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in Entries().Matches(old)) values[m.Groups["key"].Value] = m.Groups["value"].Value.Trim();
        return Entries().Replace(fresh, m =>
            values.TryGetValue(m.Groups["key"].Value, out var v) ? m.Groups["head"].Value + " " + v : m.Value);
    }

    /// <summary>Null si le mot de passe convient, sinon la raison à afficher.</summary>
    public static string? CheckPassword(string pw) =>
        pw.Length == 0 ? "Choisis un mot de passe, ou clique sur Générer."
        : pw.Length > 64 ? "Le mot de passe est trop long (64 caractères au plus)."
        : pw.Any(c => c is <= ' ' or > '~' or ';' or '#' or '"' or '=')
            ? "Pas d'accents, d'espaces, ni de ; # \" = dans le mot de passe."
        : null;

    private static bool Is(Match m, string key) => m.Groups["key"].Value.Equals(key, StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^(?<head>[ \t]*(?<key>[A-Za-z0-9_]+)[ \t]*=)(?<value>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Entries();
}
