using System.Text.Json;
using Urar.Application.Discover;
using Urar.Application.Metadata;

namespace Urar.Data.Discover;

/// <summary>Looks a game up on Steam and GOG by name. Only an exact name (ignoring case and punctuation) counts as the game.</summary>
public sealed class StoreLinks(HttpClient http) : IStoreLinks
{
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(350);

    public async Task<string?> FindSteamAppIdAsync(string name, CancellationToken ct = default)
    {
        var json = await GetAsync($"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(name)}&l=english&cc=us", ct);
        return json is null ? null : Try(() => ParseSteamSearch(json, name));
    }

    public async Task<string?> FindGogSlugAsync(string name, CancellationToken ct = default)
    {
        var json = await GetAsync(
            $"https://catalog.gog.com/v1/catalog?limit=10&query=like%3A{Uri.EscapeDataString(name)}&order=desc%3Ascore&productType=in%3Agame%2Cpack&page=1&countryCode=US&locale=en-US&currencyCode=USD", ct);
        return json is null ? null : Try(() => ParseGogCatalog(json, name));
    }

    public static string? ParseSteamSearch(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var wanted = MetadataMatcher.Normalize(name);
        foreach (var item in items.EnumerateArray())
        {
            if (item.TryGetProperty("name", out var n) && n.GetString() is { } title
                && MetadataMatcher.Normalize(title) == wanted
                && item.TryGetProperty("id", out var id) && id.TryGetInt64(out var appId))
            {
                return appId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    public static string? ParseGogCatalog(string json, string name)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("products", out var products) || products.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var wanted = MetadataMatcher.Normalize(name);
        foreach (var p in products.EnumerateArray())
        {
            if (!p.TryGetProperty("title", out var t) || t.GetString() is not { } title || MetadataMatcher.Normalize(title) != wanted)
            {
                continue;
            }

            if (p.TryGetProperty("slug", out var slug) && slug.GetString() is { Length: > 0 } s)
            {
                return s;
            }

            if (p.TryGetProperty("storeLink", out var link) && link.GetString() is { Length: > 0 } l)
            {
                var last = l.TrimEnd('/')[(l.TrimEnd('/').LastIndexOf('/') + 1)..];
                return last.Length > 0 ? last : null;
            }
        }

        return null;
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
