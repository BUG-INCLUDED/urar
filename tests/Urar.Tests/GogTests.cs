using System.Net;
using Urar.Application.Metadata;
using Urar.Data.Gog;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class GogParserTests
{
    private const string CatalogJson = """
        { "pages": 1, "productCount": 3, "products": [
          { "id": "1207658930", "title": "Hades", "productType": "game", "releaseDate": "2020.09.17",
            "developers": [ "Supergiant Games" ], "publishers": [ "Supergiant Games" ],
            "genres": [ { "name": "Action", "slug": "action" }, { "name": "Role-playing", "slug": "role-playing" } ],
            "coverVertical": "https://images.gog-statics.com/v.jpg", "coverHorizontal": "https://images.gog-statics.com/h.jpg" },
          { "id": 1207658931, "title": "Hades Soundtrack", "productType": "extras" },
          { "id": 12, "title": "Old Game", "productType": "game", "releaseDate": "1998-11-25T00:00:00+0200",
            "developers": [ "Studio" ], "genres": [ "Strategy" ], "coverVerticalImage": "//images.gog-statics.com/old.jpg" } ] }
        """;

    private const string ProductJson = """
        { "title": "Hades", "release_date": "2020-09-17T00:00:00+0200",
          "description": { "lead": "<b>Defy</b> the god of the dead &amp; escape.", "full": "Long text" },
          "images": { "background": "//images-4.gog-statics.com/bg.jpg", "logo2x": "//x/logo.jpg" },
          "screenshots": [
            { "image_id": "a", "formatter_template_url": "https://images-4.gog-statics.com/a_{formatter}.jpg" },
            { "image_id": "b", "formatter_template_url": "//images-4.gog-statics.com/b_{formatter}.jpg" } ] }
        """;

    [Fact]
    public void Catalog_keeps_games_and_reads_people_genres_and_covers()
    {
        var entries = GogStoreParser.ParseCatalog(CatalogJson);

        Assert.Equal(["Hades", "Old Game"], entries.Select(e => e.Match.Name));
        var hades = entries[0];
        Assert.Equal("1207658930", hades.Match.ExternalId);
        Assert.Equal(MetadataSourceKind.Gog, hades.Match.Source);
        Assert.Equal(2020, hades.Match.Year);
        Assert.Equal("Supergiant Games", hades.Facts.Developer);
        Assert.Equal(["Action", "Role-playing"], hades.Facts.Genres);
        Assert.Equal("https://images.gog-statics.com/v.jpg", hades.Facts.CoverUrl);
        Assert.Equal("https://images.gog-statics.com/h.jpg", hades.Facts.CoverFallbackUrl);
    }

    [Fact]
    public void Other_spellings_and_scheme_less_addresses_are_accepted()
    {
        var old = GogStoreParser.ParseCatalog(CatalogJson)[1];

        Assert.Equal("12", old.Match.ExternalId);
        Assert.Equal(new DateOnly(1998, 11, 25), old.Facts.ReleaseDate);
        Assert.Equal(["Strategy"], old.Facts.Genres);
        Assert.Equal("https://images.gog-statics.com/old.jpg", old.Facts.CoverUrl);
    }

    [Fact]
    public void Product_gives_description_background_and_large_screenshots()
    {
        var product = GogStoreParser.ParseProduct(ProductJson, "1207658930");

        Assert.NotNull(product);
        Assert.Equal("Defy the god of the dead & escape.", product.Description);
        Assert.Equal("https://images-4.gog-statics.com/bg.jpg", product.HeroUrl);
        Assert.Equal(
            ["https://images-4.gog-statics.com/a_ggvgl.jpg", "https://images-4.gog-statics.com/b_ggvgl.jpg"],
            product.ScreenshotUrls);
    }

    [Fact]
    public void Combining_keeps_catalog_facts_and_adds_the_product_words()
    {
        var catalog = GogStoreParser.ParseCatalog(CatalogJson)[0].Facts;
        var product = GogStoreParser.ParseProduct(ProductJson, "1207658930");

        var merged = GogStoreParser.Combine(catalog, product)!;

        Assert.Equal("Supergiant Games", merged.Developer);
        Assert.Equal("Defy the god of the dead & escape.", merged.Description);
        Assert.Equal("https://images.gog-statics.com/v.jpg", merged.CoverUrl);
        Assert.NotNull(merged.ScreenshotUrls);
    }

    [Fact]
    public void Missing_pieces_never_throw()
    {
        Assert.Empty(GogStoreParser.ParseCatalog("""{ "products": [ { "title": "no id" } ] }"""));
        Assert.Empty(GogStoreParser.ParseCatalog("{}"));
        Assert.Null(GogStoreParser.ParseProduct("{}", "1"));
        Assert.Null(GogStoreParser.Combine(null, null));
    }

    [Theory]
    [InlineData("2020.09.17", 2020, 9, 17)]
    [InlineData("2020-09-17", 2020, 9, 17)]
    [InlineData("2020-09-17T06:00:00+0200", 2020, 9, 17)]
    public void Release_dates_are_read(string text, int y, int m, int d)
    {
        Assert.Equal(new DateOnly(y, m, d), GogStoreParser.ParseDate(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("soon")]
    public void Unreadable_dates_are_left_empty(string text)
    {
        Assert.Null(GogStoreParser.ParseDate(text));
    }
}

public sealed class GogProviderTests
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

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json) };

    private const string Catalog = """
        { "products": [ { "id": "5", "title": "Hades", "productType": "game", "releaseDate": "2020.09.17",
          "developers": [ "Supergiant Games" ], "coverVertical": "https://i.test/v.jpg" } ] }
        """;

    [Fact]
    public async Task Search_then_get_combines_catalog_facts_with_the_product_page()
    {
        var handler = new Handler(r => r.RequestUri!.Host == "catalog.gog.com"
            ? Json(Catalog)
            : Json("""{ "title": "Hades", "description": { "lead": "Escape." } }"""));
        var provider = new GogMetadataProvider(new HttpClient(handler));

        var found = await provider.SearchAsync("Hades");
        var meta = await provider.GetAsync(found[0].ExternalId);

        Assert.False(provider.NeedsKey);
        Assert.Equal("gog", provider.Id);
        Assert.Contains("query=like%3AHades", handler.Urls[0]);
        Assert.Equal("Supergiant Games", meta!.Developer);
        Assert.Equal("Escape.", meta.Description);
        Assert.Equal("https://i.test/v.jpg", meta.CoverUrl);
    }

    [Fact]
    public async Task A_failing_product_page_still_gives_the_catalog_facts()
    {
        var handler = new Handler(r => r.RequestUri!.Host == "catalog.gog.com" ? Json(Catalog) : Json("{}", HttpStatusCode.InternalServerError));
        var provider = new GogMetadataProvider(new HttpClient(handler));
        await provider.SearchAsync("Hades");

        var meta = await provider.GetAsync("5");

        Assert.Equal("Supergiant Games", meta!.Developer);
    }

    [Fact]
    public async Task Without_a_prior_search_the_catalog_is_found_by_the_product_title()
    {
        var handler = new Handler(r => r.RequestUri!.Host == "catalog.gog.com" ? Json(Catalog) : Json("""{ "title": "Hades" }"""));
        var provider = new GogMetadataProvider(new HttpClient(handler));

        var meta = await provider.GetAsync("5");

        Assert.Equal("Supergiant Games", meta!.Developer);
    }

    [Fact]
    public async Task A_blocked_request_gives_a_readable_message()
    {
        var provider = new GogMetadataProvider(new HttpClient(new Handler(_ => Json("{}", HttpStatusCode.Forbidden))));

        var ex = await Assert.ThrowsAsync<MetadataException>(() => provider.SearchAsync("x"));

        Assert.Contains("slow down", ex.Message);
    }
}
