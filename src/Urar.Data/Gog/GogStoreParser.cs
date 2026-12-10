using System.Globalization;
using System.Text.Json;
using Urar.Application.Metadata;
using Urar.Data.Steam;
using Urar.Domain.Games;

namespace Urar.Data.Gog;

/// <summary>One game from GOG's catalog: the entry for the search list, and the facts it carries.</summary>
public sealed record GogCatalogEntry(MetadataMatch Match, GameMetadata Facts);

/// <summary>
/// Turns GOG's JSON into URAR's own types. GOG has no official public API, so the field names are read
/// loosely: several spellings are accepted and anything missing is simply left empty.
/// </summary>
public static class GogStoreParser
{
    private const int MaxScreenshots = 5;
    private const int MaxDescription = 1500;

    public static IReadOnlyList<GogCatalogEntry> ParseCatalog(string json)
    {
        var entries = new List<GogCatalogEntry>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("products", out var products) || products.ValueKind != JsonValueKind.Array)
        {
            return entries;
        }

        foreach (var p in products.EnumerateArray())
        {
            var id = Id(p);
            var title = Text(p, "title");
            if (id is null || title is null)
            {
                continue;
            }

            if (Text(p, "productType") is { } type
                && !string.Equals(type, "game", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(type, "pack", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var cover = Url(Text(p, "coverVertical") ?? Text(p, "coverVerticalImage"));
            var wide = Url(Text(p, "coverHorizontal") ?? Text(p, "coverHorizontalImage"));
            var release = ParseDate(Text(p, "releaseDate"));
            var developers = Strings(p, "developers");
            var publishers = Strings(p, "publishers");
            var genres = Names(p, "genres");

            var facts = new GameMetadata
            {
                Source = MetadataSourceKind.Gog,
                ExternalId = id,
                Name = title,
                Developer = developers.FirstOrDefault(),
                Publisher = publishers.FirstOrDefault(),
                ReleaseDate = release,
                Genres = genres.Count > 0 ? genres : null,
                CoverUrl = cover,
                CoverFallbackUrl = wide,
            };

            entries.Add(new GogCatalogEntry(
                new MetadataMatch(MetadataSourceKind.Gog, id, title, release?.Year, developers.FirstOrDefault(), cover),
                facts));
        }

        return entries;
    }

    /// <summary>The product page data: description, background and screenshots.</summary>
    public static GameMetadata? ParseProduct(string json, string id)
    {
        using var doc = JsonDocument.Parse(json);
        var p = doc.RootElement;
        if (p.ValueKind != JsonValueKind.Object || Text(p, "title") is not { } title)
        {
            return null;
        }

        string? description = null;
        if (p.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.Object)
        {
            description = SteamStoreParser.Clean(Text(d, "lead")) ?? SteamStoreParser.Clean(Text(d, "full"));
            if (description is { Length: > MaxDescription })
            {
                description = description[..MaxDescription].TrimEnd() + "…";
            }
        }

        string? background = null;
        if (p.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Object)
        {
            background = Url(Text(images, "background"));
        }

        var shots = new List<string>();
        if (p.TryGetProperty("screenshots", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var shot in list.EnumerateArray().Take(MaxScreenshots))
            {
                if (Text(shot, "formatter_template_url") is { } template)
                {
                    // ggvgl is GOG's large screenshot size.
                    shots.Add(Url(template.Replace("{formatter}", "ggvgl", StringComparison.Ordinal))!);
                }
            }
        }

        return new GameMetadata
        {
            Source = MetadataSourceKind.Gog,
            ExternalId = id,
            Name = title,
            Description = description,
            ReleaseDate = ParseDate(Text(p, "release_date")),
            HeroUrl = background,
            ScreenshotUrls = shots.Count > 0 ? shots : null,
        };
    }

    /// <summary>The catalog knows the people, genres and cover; the product page knows the words and pictures.</summary>
    public static GameMetadata? Combine(GameMetadata? catalog, GameMetadata? product)
    {
        if (catalog is null)
        {
            return product;
        }

        if (product is null)
        {
            return catalog;
        }

        return catalog with
        {
            Description = product.Description ?? catalog.Description,
            ReleaseDate = catalog.ReleaseDate ?? product.ReleaseDate,
            HeroUrl = product.HeroUrl ?? catalog.HeroUrl,
            ScreenshotUrls = product.ScreenshotUrls ?? catalog.ScreenshotUrls,
        };
    }

    public static DateOnly? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length < 10)
        {
            return null;
        }

        var day = text[..10].Replace('.', '-').Replace('/', '-');
        return DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
    }

    /// <summary>GOG often writes image addresses without a scheme ("//images.gog-statics.com/...").</summary>
    public static string? Url(string? address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        return address.StartsWith("//", StringComparison.Ordinal) ? "https:" + address : address;
    }

    private static string? Id(JsonElement p) =>
        p.TryGetProperty("id", out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.Number => v.GetInt64().ToString(CultureInfo.InvariantCulture),
                JsonValueKind.String when !string.IsNullOrWhiteSpace(v.GetString()) => v.GetString(),
                _ => null,
            }
            : null;

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static List<string> Strings(JsonElement e, string name)
    {
        var list = new List<string>();
        if (e.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                var text = item.ValueKind == JsonValueKind.String ? item.GetString() : Text(item, "name");
                if (!string.IsNullOrWhiteSpace(text))
                {
                    list.Add(text.Trim());
                }
            }
        }

        return list;
    }

    private static List<string> Names(JsonElement e, string name) => Strings(e, name);
}
