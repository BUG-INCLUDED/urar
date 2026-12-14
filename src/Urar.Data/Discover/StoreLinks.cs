using System.Text.Json;
using Urar.Application.Discover;
using Urar.Application.Metadata;

namespace Urar.Data.Discover;

/// <summary>Looks a game up on Steam and GOG by name. Only an exact name (ignoring case and punctuation) counts as the game.</summary>
public sealed class StoreLinks(HttpClient http) : IStoreLinks
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(350);

    public string? EpicProblem { get; private set; }

    public async Task<string?> FindSteamAppIdAsync(string name, CancellationToken ct = default)
    {
        var json = await GetAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(name)}&l=english&cc=us", ct);
        return json is null ? null : Try(() => ParseSteamSearch(json, name));
    }

    public async Task<string?> FindGogSlugAsync(string name, CancellationToken ct = default)
    {
        var json = await GetAsync(
            $"https://catalog.gog.com/v1/catalog?limit=10&query=like%3A{Uri.EscapeDataString(name)}&order=desc%3Ascore&productType=in%3Agame%2Cpack&page=1&countryCode=US&locale=en-US&currencyCode=USD", ct);
        if (json is not null && Try(() => ParseGogCatalog(json, name)) is { } slug)
        {
            return slug;
        }

        // GOG's older public search answers with the same shape and sometimes knows games the catalog search misses.
        var older = await GetAsync($"https://embed.gog.com/games/ajax/filtered?mediaType=game&search={Uri.EscapeDataString(name)}&sort=popularity", ct);
        return older is null ? null : Try(() => ParseGogCatalog(older, name));
    }

    /// <summary>Epic has no public lookup. This asks the same store-front feed its own website uses; where that refuses, there is simply no Epic link.</summary>
    public async Task<string?> FindEpicSlugAsync(string name, CancellationToken ct = default)
    {
        try
        {
            await Task.Delay(Pause, ct);
            var body = JsonSerializer.Serialize(new
            {
                query = "query searchStoreQuery($keywords: String, $country: String!, $locale: String) { Catalog { searchStore(keywords: $keywords, country: $country, locale: $locale, count: 10) { elements { title productSlug urlSlug catalogNs { mappings(pageType: \"productHome\") { pageSlug pageType } } offerMappings { pageSlug pageType } } } } }",
                variables = new { keywords = name, country = "US", locale = "en-US" },
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://store.epicgames.com/graphql") { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36");
            request.Headers.Accept.ParseAdd("application/json, text/plain, */*");
            request.Headers.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
            request.Headers.Referrer = new Uri("https://store.epicgames.com/en-US/browse");
            request.Headers.TryAddWithoutValidation("Origin", "https://store.epicgames.com");
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                EpicProblem = $"Epic refused the lookup ({(int)response.StatusCode}), so Epic links may be missing.";
                return null;
            }

            EpicProblem = null;

            var json = await response.Content.ReadAsStringAsync(ct);
            return Try(() => ParseEpicSearch(json, name));
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            EpicProblem = "Could not reach Epic, so Epic links may be missing.";
            return null;
        }
    }

    public static string? ParseEpicSearch(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || !data.TryGetProperty("Catalog", out var catalog)
            || !catalog.TryGetProperty("searchStore", out var store) || !store.TryGetProperty("elements", out var elements)
            || elements.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var found = new List<(string, string)>();
        foreach (var e in elements.EnumerateArray())
        {
            if (!e.TryGetProperty("title", out var t) || t.GetString() is not { } title)
            {
                continue;
            }

            var slug = PageSlug(e, "catalogNs") ?? PageSlug(e, "offerMappings");
            if (slug is null && e.TryGetProperty("productSlug", out var ps) && ps.GetString() is { Length: > 0 } product)
            {
                slug = product;
            }

            slug = slug?.Replace("/home", string.Empty, StringComparison.Ordinal).Trim('/');
            if (!string.IsNullOrEmpty(slug))
            {
                found.Add((title, slug));
            }
        }

        return Pick(found, name);
    }

    private static string? PageSlug(JsonElement element, string container)
    {
        if (!element.TryGetProperty(container, out var c))
        {
            return null;
        }

        var list = c.ValueKind == JsonValueKind.Object && c.TryGetProperty("mappings", out var m) ? m : c;
        if (list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var mapping in list.EnumerateArray())
        {
            if (mapping.TryGetProperty("pageType", out var type) && type.GetString() == "productHome"
                && mapping.TryGetProperty("pageSlug", out var slug) && slug.GetString() is { Length: > 0 } s)
            {
                return s;
            }
        }

        return null;
    }

    /// <summary>
    /// The game with this name. An exact name wins; failing that, the same game under an edition name
    /// ("Metro: Last Light Redux" for "Metro: Last Light"). A different game with a similar name never matches.
    /// </summary>
    public static T? Pick<T>(IEnumerable<(string Title, T Value)> candidates, string name) where T : class
    {
        var list = candidates.ToList();
        var exact = MetadataMatcher.Normalize(name);
        var edition = MetadataMatcher.BaseKey(name);
        return list.FirstOrDefault(c => MetadataMatcher.Normalize(c.Title) == exact).Value
            ?? list.FirstOrDefault(c => MetadataMatcher.BaseKey(c.Title) == edition).Value;
    }

    public static string? ParseSteamSearch(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var found = new List<(string, string)>();
        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("name", out var n) && n.GetString() is { } title
                && item.TryGetProperty("id", out var id) && id.TryGetInt64(out var appId))
            {
                found.Add((title, appId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        return Pick(found, name);
    }

    public static string? ParseGogCatalog(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("products", out var products) || products.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var found = new List<(string, string)>();
        foreach (var p in products.EnumerateArray())
        {
            if (!p.TryGetProperty("title", out var t) || t.GetString() is not { } title)
            {
                continue;
            }

            string? slug = null;
            if (p.TryGetProperty("slug", out var sl) && sl.GetString() is { Length: > 0 } s)
            {
                slug = s;
            }
            else if (p.TryGetProperty("storeLink", out var link) && link.GetString() is { Length: > 0 } l)
            {
                slug = DiscoverLinks.GogSlug(l);
            }

            if (slug is not null)
            {
                found.Add((title, slug));
            }
        }

        return Pick(found, name);
    }

    private static string? Try(Func<string?> parse)
    {
        try
        {
            return parse();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<string?> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Pause, ct);
            return await http.GetStringAsync(url, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }
}
