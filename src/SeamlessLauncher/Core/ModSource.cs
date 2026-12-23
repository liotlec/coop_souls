using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace SeamlessLauncher.Core;

/// <summary>Erreur dont le message peut être montré tel quel.</summary>
public sealed class LauncherException(string message, Exception? inner = null) : Exception(message, inner);

public sealed record LatestMod(string Version, string? Url = null, string? Sha256 = null);

public interface IModSource
{
    Task<LatestMod> GetLatestAsync(GameDef game, CancellationToken ct);
    Task DownloadAsync(LatestMod mod, string target, IProgress<double>? progress, CancellationToken ct);
}

public sealed class ModSource : IModSource
{
    private readonly HttpClient _http;

    public ModSource(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("SeamlessLauncher/1.0");
    }

    public async Task<LatestMod> GetLatestAsync(GameDef game, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        if (!game.IsAutomatic)
            return new LatestMod(ParseVersionFile(await _http.GetStringAsync(
                $"https://raw.githubusercontent.com/{game.Repo}/HEAD/VERSION", limit.Token)));

        var release = await _http.GetFromJsonAsync<JsonElement>(
            $"https://api.github.com/repos/{game.Repo}/releases/latest", limit.Token);
        return ParseRelease(release, game);
    }

    /// <summary>La version courante est la ligne qui commence par « > », par exemple « >0.11 1 ».</summary>
    public static string ParseVersionFile(string text)
    {
        var line = text.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.StartsWith('>'))
            ?? throw new LauncherException("La version publiée par l'auteur du mod est illisible.");
        return line[1..].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
    }

    public static LatestMod ParseRelease(JsonElement release, GameDef game)
    {
        foreach (var asset in release.GetProperty("assets").EnumerateArray())
        {
            if (!asset.GetProperty("name").GetString()!.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) continue;
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            var url = asset.GetProperty("browser_download_url").GetString()!;
            return new LatestMod(
                release.GetProperty("tag_name").GetString()!.TrimStart('v', 'V'),
                url,
                digest?.StartsWith("sha256:") == true ? digest[7..] : game.KnownHashes.GetValueOrDefault(url));
        }
        throw new LauncherException("Aucun zip dans la dernière version publiée par l'auteur du mod.");
    }

    public async Task DownloadAsync(LatestMod mod, string target, IProgress<double>? progress, CancellationToken ct)
    {
        if (mod.Url?.StartsWith("https://github.com/", StringComparison.Ordinal) != true || mod.Sha256 is null)
            throw new LauncherException("Le téléchargement ne peut pas être vérifié, il est donc annulé.");

        using var response = await _http.GetAsync(mod.Url, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await response.Content.ReadAsStreamAsync(ct))
        await using (var output = File.Create(target))
        {
            var buffer = new byte[81920];
            long done = 0;
            for (int n; (n = await input.ReadAsync(buffer, ct)) > 0;)
            {
                await output.WriteAsync(buffer.AsMemory(0, n), ct);
                sha.AppendData(buffer, 0, n);
                done += n;
                if (total > 0) progress?.Report((double)done / total.Value);
            }
        }
        if (!Convert.ToHexString(sha.GetHashAndReset()).Equals(mod.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(target);
            throw new LauncherException("Le fichier téléchargé est abîmé ou modifié. Rien n'a été installé, réessaie.");
        }
    }
}
