using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SeamlessLauncher.Core;

/// <summary>Une fiche de Nexus Mods, telle qu'affichée dans le catalogue.</summary>
public sealed record NexusMod(int Id, string Name, string Summary, string Author, string Version, int Downloads, DateTime UpdatedUtc, string? Image);

/// <param name="Read">Nombre de fiches lues, y compris celles que le launcher ne montre pas.</param>
public sealed record CatalogPage(int Total, int Read, IReadOnlyList<NexusMod> Mods);

public interface INexusCatalog
{
    Task<CatalogPage> SearchAsync(GameDef game, string text, int offset, CancellationToken ct);
    Task<byte[]?> ImageAsync(string url, CancellationToken ct);
}

/// <summary>
/// Recherche publique de Nexus Mods (API GraphQL v2), sans compte ni clé. Le launcher n'y télécharge aucun mod.
/// Règles à respecter : help.nexusmods.com/article/114-api-acceptable-use-policy. Une requête n'est faite
/// que si le joueur la demande, et chacune dit quelle application la fait.
/// </summary>
public sealed partial class NexusCatalog : INexusCatalog
{
    public const int PageSize = 12;
    private const string Endpoint = "https://api.nexusmods.com/v2/graphql", ImageHost = "staticdelivery.nexusmods.com";
    private const int MaxImage = 4 << 20;
    private const string Query = """
        query Catalogue($filter: ModsFilter, $sort: [ModsSort!], $count: Int, $offset: Int) {
          mods(filter: $filter, sort: $sort, count: $count, offset: $offset) {
            totalCount
            nodes { modId name summary author version downloads updatedAt adultContent thumbnailUrl uploader { name } }
          }
        }
        """;
    private readonly HttpClient _http;

    public NexusCatalog(HttpMessageHandler? handler = null)
    {
        _http = handler is null ? new HttpClient() : new HttpClient(handler);
        _http.Timeout = TimeSpan.FromSeconds(20);
        var version = typeof(NexusCatalog).Assembly.GetName().Version!.ToString(3);
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SeamlessLauncher", version));
        _http.DefaultRequestHeaders.Add("Application-Name", "SeamlessLauncher");
        _http.DefaultRequestHeaders.Add("Application-Version", version);
    }

    /// <summary>Sans texte : les mods les plus téléchargés.</summary>
    public async Task<CatalogPage> SearchAsync(GameDef game, string text, int offset, CancellationToken ct)
    {
        object[] Equal(object value) => [new { value, op = "EQUALS" }];
        var filter = new Dictionary<string, object>
        {
            ["gameDomainName"] = Equal(game.NexusSlug), ["adultContent"] = Equal(false), ["status"] = Equal("published"),
        };
        if (text != "") filter["name"] = new[] { new { value = text, op = "WILDCARD" } };
        var variables = new { filter, sort = new[] { new { downloads = new { direction = "DESC" } } }, count = PageSize, offset };
        try
        {
            using var response = await _http.PostAsJsonAsync(Endpoint, new { query = Query, variables }, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) throw new LauncherException("Trop de recherches d'un coup. Attends une minute et réessaie.");
            response.EnsureSuccessStatusCode();
            return Read(await response.Content.ReadFromJsonAsync<JsonElement>(ct), game);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested))
        {
            throw new LauncherException("Nexus Mods ne répond pas. Vérifie ta connexion et réessaie.", e);
        }
        // L'API est encore en développement chez Nexus : sa forme peut changer sans prévenir.
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new LauncherException("La réponse de Nexus Mods est illisible. Leur recherche a peut-être changé : vérifie s'il existe une nouvelle version du launcher.", e);
        }
    }

    private static CatalogPage Read(JsonElement json, GameDef game)
    {
        var mods = json.GetProperty("data").GetProperty("mods");
        var nodes = mods.GetProperty("nodes").EnumerateArray().ToList();
        return new(mods.GetProperty("totalCount").GetInt32(), nodes.Count, [.. nodes
            .Where(n => !(n.GetProperty("adultContent").ValueKind == JsonValueKind.True) && !game.HiddenMods.Contains(n.GetProperty("modId").GetInt32()))
            .Select(n => new NexusMod(n.GetProperty("modId").GetInt32(), Text(n, "name", "Mod sans nom"), Text(n, "summary"),
                Text(n, "author") is { Length: > 0 } author ? author : n.GetProperty("uploader").ValueKind == JsonValueKind.Object ? Text(n.GetProperty("uploader"), "name") : "",
                Text(n, "version"), n.GetProperty("downloads").GetInt32(), n.GetProperty("updatedAt").GetDateTime().ToUniversalTime(),
                n.GetProperty("thumbnailUrl").GetString()))]);
    }

    private static string Text(JsonElement node, string name, string missing = "")
    {
        var s = node.GetProperty(name).GetString() ?? "";
        s = Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(s, " ")), " ").Trim();
        return s == "" ? missing : s;
    }

    /// <summary>Null si l'image n'est pas disponible : elle n'est pas indispensable.</summary>
    public async Task<byte[]?> ImageAsync(string url, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != ImageHost) return null;
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is not (> 0 and <= MaxImage)) return null;
            return await response.Content.ReadAsByteArrayAsync(ct);
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !ct.IsCancellationRequested)) { return null; }
    }

    [GeneratedRegex("<[^>]+>")] private static partial Regex Tags();
    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
}
