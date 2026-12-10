using System.Net;
using Urar.Application.Metadata;
using Urar.Data.Steam;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class SteamStoreParserTests
{
    private const string SearchJson = """
        { "total": 3, "items": [
          { "type": "app", "name": "Hades", "id": 1145360, "tiny_image": "x" },
          { "type": "bundle", "name": "Hades Bundle", "id": 5 },
          { "type": "app", "name": "Hades II", "id": 1145350 } ] }
        """;

    private const string DetailsJson = """
        { "1145360": { "success": true, "data": {
            "name": "Hades", "short_description": "Defy the god of the dead &amp; <b>escape</b> the Underworld.",
            "header_image": "https://img.test/header.jpg",
            "developers": [ "Supergiant Games" ], "publishers": [ "Supergiant Games" ],
            "genres": [ { "id": "1", "description": "Action" }, { "id": "23", "description": "Indie" } ],
            "release_date": { "coming_soon": false, "date": "Sep 17, 2020" },
            "screenshots": [ { "path_full": "https://img.test/1.jpg" }, { "path_full": "https://img.test/2.jpg" } ] } } }
        """;

    [Fact]
    public void Search_keeps_apps_and_builds_a_cover_address()
    {
        var results = SteamStoreParser.ParseSearch(SearchJson);

        Assert.Equal(["Hades", "Hades II"], results.Select(r => r.Name));
        Assert.Equal("1145360", results[0].ExternalId);
        Assert.Equal(MetadataSourceKind.SteamStore, results[0].Source);
        Assert.EndsWith("/1145360/library_600x900.jpg", results[0].CoverUrl);
    }

    [Fact]
    public void Details_give_text_artwork_and_screenshots()
    {
        var meta = SteamStoreParser.ParseDetails(DetailsJson, "1145360");

        Assert.NotNull(meta);
        Assert.Equal("Supergiant Games", meta.Developer);
        Assert.Equal("Defy the god of the dead & escape the Underworld.", meta.Description);
        Assert.Equal(new DateOnly(2020, 9, 17), meta.ReleaseDate);
        Assert.Equal(["Action", "Indie"], meta.Genres);
        Assert.EndsWith("/library_hero.jpg", meta.HeroUrl);
        Assert.EndsWith("/logo.png", meta.LogoUrl);
        Assert.Equal("https://img.test/header.jpg", meta.CoverFallbackUrl);
        Assert.Equal(2, meta.ScreenshotUrls!.Count);
    }

    [Fact]
    public void An_unsuccessful_answer_means_no_game()
    {
        Assert.Null(SteamStoreParser.ParseDetails("""{ "5": { "success": false } }""", "5"));
    }

    [Theory]
    [InlineData("Sep 17, 2020", 2020, 9, 17)]
    [InlineData("17 Sep, 2020", 2020, 9, 17)]
    [InlineData("September 17, 2020", 2020, 9, 17)]
    public void Release_dates_in_steams_formats_are_read(string text, int y, int m, int d)
    {
        Assert.Equal(new DateOnly(y, m, d), SteamStoreParser.ParseDate(text));
    }

    [Theory]
    [InlineData("Coming soon")]
    [InlineData("To be announced")]
    [InlineData("")]
    public void Unknown_release_dates_are_left_empty(string text)
    {
        Assert.Null(SteamStoreParser.ParseDate(text));
    }

    [Fact]
    public void An_upcoming_game_has_no_release_date()
    {
        var json = """{ "9": { "success": true, "data": { "name": "X", "release_date": { "coming_soon": true, "date": "Dec 1, 2030" } } } }""";

        Assert.Null(SteamStoreParser.ParseDetails(json, "9")!.ReleaseDate);
    }
}

public sealed class SteamStoreProviderTests
{
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!.ToString());
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public async Task Search_escapes_the_name_and_needs_no_key()
    {
        var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{ "items": [ { "type": "app", "id": 7, "name": "Dead Cells" } ] }"""),
        });
        var provider = new SteamStoreMetadataProvider(new HttpClient(handler));

        var results = await provider.SearchAsync("Dead Cells & more");

        Assert.True(provider.IsConfigured);
        Assert.False(provider.NeedsKey);
        Assert.Equal("Dead Cells", results[0].Name);
        Assert.Contains("term=Dead%20Cells%20%26%20more", handler.Urls[0]);
    }

    [Fact]
    public async Task A_busy_store_gives_a_readable_message()
    {
        var provider = new SteamStoreMetadataProvider(new HttpClient(new Handler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests))));

        var ex = await Assert.ThrowsAsync<MetadataException>(() => provider.SearchAsync("x"));

        Assert.Contains("slow down", ex.Message);
    }
}

public sealed class MetadataProviderCatalogTests
{
    private sealed class Settings : IMetadataSettings
    {
        public string? DefaultProviderId { get; set; }
    }

    private sealed class Fake(string id, bool needsKey, bool configured) : IMetadataProvider
    {
        public string Name => id.ToUpperInvariant();
        public string Id => id;
        public bool NeedsKey => needsKey;
        public bool IsConfigured => configured;
        public Task<string?> CheckConnectionAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MetadataMatch>>([new MetadataMatch(MetadataSourceKind.None, id, id)]);
        public Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default) => Task.FromResult<GameMetadata?>(null);
    }

    [Fact]
    public void Automatic_prefers_a_source_whose_key_is_set_up()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("igdb", true, true)], new Settings());

        Assert.Equal("igdb", catalog.Default.Id);
    }

    [Fact]
    public void Automatic_uses_the_keyless_source_when_there_is_no_key()
    {
        var catalog = new MetadataProviderCatalog([new Fake("igdb", true, false), new Fake("steam", false, true)], new Settings());

        Assert.Equal("steam", catalog.Default.Id);
    }

    [Fact]
    public void An_explicit_choice_wins_even_when_the_other_is_richer()
    {
        var settings = new Settings { DefaultProviderId = "steam" };
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("igdb", true, true)], settings);

        Assert.Equal("steam", catalog.Default.Id);

        settings.DefaultProviderId = "igdb";
        Assert.Equal("igdb", catalog.Default.Id);
    }

    [Fact]
    public async Task The_active_provider_follows_the_current_choice()
    {
        var settings = new Settings { DefaultProviderId = "steam" };
        var active = new ActiveMetadataProvider(new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("igdb", true, true)], settings));

        Assert.Equal("steam", (await active.SearchAsync("x"))[0].ExternalId);

        settings.DefaultProviderId = "igdb";

        Assert.Equal("igdb", (await active.SearchAsync("x"))[0].ExternalId);
        Assert.True(active.NeedsKey);
    }

    [Fact]
    public void An_unknown_saved_choice_falls_back_to_automatic()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true)], new Settings { DefaultProviderId = "gone" });

        Assert.Equal("steam", catalog.Default.Id);
    }
}
