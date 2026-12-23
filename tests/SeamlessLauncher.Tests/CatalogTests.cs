using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SeamlessLauncher.Tests;

public sealed class FakeNexus : INexusCatalog
{
    public List<(string Game, string Text, int Offset)> Asked = [];
    public Func<string, int, Task<CatalogPage>> Answer = (_, offset) => Task.FromResult(new CatalogPage(3, 2, [Mod(offset + 1), Mod(offset + 2)]));
    public static NexusMod Mod(int id) => new(id, $"Mod {id}", "Résumé", "Auteur", "1.0", 1234567, new DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc), null);
    public Task<CatalogPage> SearchAsync(GameDef game, string text, int offset, CancellationToken ct) { Asked.Add((game.Id, text, offset)); return Answer(text, offset); }
    public Task<byte[]?> ImageAsync(string url, CancellationToken ct) => Task.FromResult<byte[]?>(null);
}

public sealed class CatalogTests : IDisposable
{
    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => reply(r, r.Content is null ? "" : await r.Content.ReadAsStringAsync(ct));
    }

    private static readonly GameDef Er = Games.EldenRing;
    private readonly Sandbox _box = new();
    private readonly FakeHost _host = new();
    private readonly FakeNexus _nexus = new();
    private readonly MainViewModel _vm;
    private CatalogViewModel Catalog => _vm.Catalog;

    public CatalogTests() => _vm = new(_box.Paths, new FakeSource(_box), _host, _nexus) { PollEvery = TimeSpan.FromMilliseconds(20), StartTimeout = TimeSpan.Zero };
    public void Dispose() => _box.Dispose();

    private static async Task Until(Func<bool> ok)
    {
        for (var i = 0; i < 300 && !ok(); i++) await Task.Delay(20);
        Assert.True(ok());
    }

    private static NexusCatalog Replying(HttpStatusCode code, string body) => new(new Handler((_, _) => new(code) { Content = new StringContent(body) }));
    private static string Node(int id, string adult = "false", string author = "\"Tom &amp; Co\"") =>
        $$$"""{"modId":{{{id}}},"name":"Un <b>mod</b>","summary":null,"author":{{{author}}},"version":"1","downloads":5,"updatedAt":"2026-11-25T17:55:30Z","adultContent":{{{adult}}},"thumbnailUrl":null,"uploader":{"name":"Zoé"}}""";
    private static string Page(params string[] nodes) => """{"data":{"mods":{"totalCount":40,"nodes":[""" + string.Join(",", nodes) + "]}}}";

    [Fact] public async Task La_requete_s_identifie_et_masque_le_contenu_adulte()
    {
        HttpRequestMessage? sent = null; var body = "";
        var nexus = new NexusCatalog(new Handler((r, b) => { (sent, body) = (r, b); return new(HttpStatusCode.OK) { Content = new StringContent(Page()) }; }));
        await nexus.SearchAsync(Er, "black \"armor", 12, default);
        Assert.Equal("https://api.nexusmods.com/v2/graphql", sent!.RequestUri!.ToString());
        Assert.Equal("SeamlessLauncher", Assert.Single(sent.Headers.GetValues("Application-Name")));
        Assert.Matches(@"^\d+\.\d+\.\d+$", Assert.Single(sent.Headers.GetValues("Application-Version")));
        Assert.False(sent.Headers.Contains("apikey"));
        var v = JsonDocument.Parse(body).RootElement.GetProperty("variables");
        var f = v.GetProperty("filter");
        Assert.False(f.GetProperty("adultContent")[0].GetProperty("value").GetBoolean());
        Assert.Equal("eldenring", f.GetProperty("gameDomainName")[0].GetProperty("value").GetString());
        Assert.Equal("black \"armor", f.GetProperty("name")[0].GetProperty("value").GetString());
        Assert.Equal(12, v.GetProperty("offset").GetInt32());
    }

    [Fact] public async Task Les_fiches_sont_nettoyees_et_triees()
    {
        var page = await Replying(HttpStatusCode.OK, Page(Node(7), Node(8, author: "null"), Node(9, adult: "true"), Node(Er.HiddenMods[0]))).SearchAsync(Er, "", 0, default);
        Assert.Equal((40, 4), (page.Total, page.Read));
        Assert.Equal([7, 8], page.Mods.Select(m => m.Id));
        Assert.Equal(("Un mod", "", "Tom & Co"), (page.Mods[0].Name, page.Mods[0].Summary, page.Mods[0].Author));
        Assert.Equal("Zoé", page.Mods[1].Author);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "", "ne répond pas")]
    [InlineData(HttpStatusCode.TooManyRequests, "", "Trop de recherches")]
    [InlineData(HttpStatusCode.OK, "<html>", "illisible")]
    [InlineData(HttpStatusCode.OK, """{"errors":[{"message":"x"}],"data":null}""", "illisible")]
    [InlineData(HttpStatusCode.OK, """{"data":{"mods":{"totalCount":1,"nodes":[{"modId":"x"}]}}}""", "illisible")]
    public async Task Une_panne_de_Nexus_donne_un_message_clair(HttpStatusCode code, string body, string message) =>
        Assert.Contains(message, (await Assert.ThrowsAsync<LauncherException>(() => Replying(code, body).SearchAsync(Er, "", 0, default))).Message);

    [Fact] public async Task Une_image_d_un_autre_site_n_est_pas_demandee()
    {
        var asked = 0;
        var nexus = new NexusCatalog(new Handler((_, _) => { asked++; return new(HttpStatusCode.OK) { Content = new ByteArrayContent([1]) }; }));
        Assert.Null(await nexus.ImageAsync("https://evil.example/a.png", default));
        Assert.Null(await nexus.ImageAsync("http://staticdelivery.nexusmods.com/a.png", default));
        Assert.Equal(0, asked);
        Assert.NotNull(await nexus.ImageAsync("https://staticdelivery.nexusmods.com/a.png", default));
    }

    [Fact] public async Task Nexus_n_est_interroge_que_sur_demande()
    {
        _vm.ShowCatalog = true;
        _vm.Game = _vm.Games.First(g => g.Def == Games.DarkSouls3);
        _vm.Game = _vm.Games.First(g => g.Def == Er);
        Assert.Empty(_nexus.Asked);
        await Catalog.SearchAsync(" a ");
        Assert.Empty(_nexus.Asked);
        Assert.Contains("deux lettres", Catalog.Status);

        await Catalog.SearchAsync("  black   armor ");
        Assert.Equal(("er", "black armor", 0), Assert.Single(_nexus.Asked));
        Assert.True(Catalog.HasMore);
        Assert.Contains("1 234 567", Catalog.Rows[0].Detail.Replace('\u202f', ' ').Replace('\u00a0', ' '));
        _nexus.Answer = (_, _) => Task.FromResult(new CatalogPage(3, 1, [FakeNexus.Mod(3)]));
        Catalog.More.Execute(null);
        await Until(() => Catalog.Rows.Count == 3);
        Assert.Equal(2, _nexus.Asked[1].Offset);
        Assert.False(Catalog.HasMore);

        _vm.Game = _vm.Games.First(g => g.Def == Games.DarkSouls3);
        Assert.Empty(Catalog.Rows);
    }

    [Fact] public async Task Une_ancienne_recherche_ne_remplace_pas_la_nouvelle()
    {
        var slow = new TaskCompletionSource<CatalogPage>();
        _nexus.Answer = (text, _) => text == "lente" ? slow.Task : Task.FromResult(new CatalogPage(1, 1, [FakeNexus.Mod(2)]));
        var first = Catalog.SearchAsync("lente");
        await Catalog.SearchAsync("rapide");
        slow.SetResult(new(1, 1, [FakeNexus.Mod(1)]));
        await first;
        Assert.Equal(2, Assert.Single(Catalog.Rows).Mod.Id);
        Assert.False(Catalog.IsSearching);

        _nexus.Answer = (_, _) => throw new LauncherException("Nexus Mods ne répond pas.");
        await Catalog.SearchAsync("panne");
        Assert.Contains("ne répond pas", Catalog.Status);
        Assert.False(Catalog.HasMore);
    }

    [Fact] public async Task Ajouter_ouvre_Nexus_puis_range_le_fichier_dans_le_modpack()
    {
        await Catalog.SearchAsync("mod");
        var row = Catalog.Rows[0];
        row.Add.Execute(null);
        await Until(() => _vm.Mods.IsWaiting && _host.Urls.Count == 1);
        Assert.Equal("https://www.nexusmods.com/eldenring/mods/1?tab=files", _host.Urls[0]);
        Assert.False(row.Add.CanExecute(null));

        // Ni le fichier d'une autre page, ni un zip sans rapport.
        File.Copy(_box.Mod("autre.zip", "regulation.bin"), Path.Combine(_box.Paths.Downloads, "Autre-99-1-0-1800000000.zip"));
        File.Copy(_box.Mod("photos.zip", "photo.txt"), Path.Combine(_box.Paths.Downloads, "photos.zip"));
        await Task.Delay(200);
        Assert.True(_vm.Mods.IsWaiting);

        File.Copy(_box.Mod("bon.zip", "parts/a.dcx"), Path.Combine(_box.Paths.Downloads, "Mod 1-1-1-0-1800000000.zip"));
        await Until(() => !_vm.Mods.IsWaiting);
        var pack = _vm.Mods.Pack!;
        Assert.Equal(1, Assert.Single(pack.Mods).NexusId);
        Assert.Empty(_vm.Mods.Missing(Er));
        Assert.True(row.IsInPack);
        Assert.False(Catalog.Rows[1].IsInPack);
        Assert.Contains("est ajouté", _vm.Mods.Message);
        Assert.True(row.Add.CanExecute(null));

        // Un nom sans numéro : la page ouverte donne le lien.
        Catalog.Rows[1].Add.Execute(null);
        await Until(() => _host.Urls.Count == 2);
        File.Copy(_box.Mod("sans.zip", "parts/b.dcx"), Path.Combine(_box.Paths.Downloads, "sans numero.zip"));
        await Until(() => !_vm.Mods.IsWaiting);
        Assert.Equal(["Mod 1", "Mod 2"], pack.Mods.Select(m => m.Name));
        Assert.Equal(2, pack.Mods[1].NexusId);
    }

    [Fact] public async Task Arreter_ou_un_mauvais_fichier_ne_cree_pas_de_modpack()
    {
        await Catalog.SearchAsync("mod");
        Catalog.Rows[0].Add.Execute(null);
        await Until(() => _vm.Mods.IsWaiting);
        _vm.Mods.Cancel.Execute(null);
        await Until(() => !_vm.Mods.IsWaiting);
        Assert.Contains("arrêté", _vm.Mods.Message);

        Catalog.Rows[0].Add.Execute(null);
        await Until(() => _vm.Mods.IsWaiting);
        File.Copy(_box.Mod("vide.zip", "notes.txt"), Path.Combine(_box.Paths.Downloads, "Mod 1-1-1-0-1800000000.zip"));
        await Until(() => !_vm.Mods.IsWaiting);
        Assert.Null(_vm.Mods.Pack);
        Assert.Single(_vm.Mods.Packs);
        Assert.NotEqual("", _vm.Mods.Message);
    }
}
