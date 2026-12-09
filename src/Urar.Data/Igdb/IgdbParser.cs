using System.Text.Json;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data.Igdb;

/// <summary>Turns IGDB's JSON into URAR's own types. Kept apart from the network code so it can be tested alone.</summary>
public static class IgdbParser
{
    private const int MaxScreenshots = 5;

    public static string ImageUrl(string imageId, string size) =>
        $"https://images.igdb.com/igdb/image/upload/t_{size}/{imageId}.jpg";

    public static IReadOnlyList<MetadataMatch> ParseSearch(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<MetadataMatch>();
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var g in doc.RootElement.EnumerateArray())
        {
            if (Id(g) is not { } id || Text(g, "name") is not { } name)
            {
                continue;
            }

            list.Add(new MetadataMatch(
                MetadataSourceKind.Igdb,
                id,
                name,
                Release(g)?.Year,
                Company(g, "developer"),
                ImageId(g, "cover") is { } cover ? ImageUrl(cover, "cover_small") : null));
        }

        return list;
    }

    public static GameMetadata? ParseGame(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
        {
            return null;
        }

        var g = doc.RootElement[0];
        if (Id(g) is not { } id)
        {
            return null;
        }

        var heroId = FirstImageId(g, "artworks") ?? FirstImageId(g, "screenshots");
        var genres = Names(g, "genres");

        return new GameMetadata
        {
            Source = MetadataSourceKind.Igdb,
            ExternalId = id,
            Name = Text(g, "name"),
            Developer = Company(g, "developer"),
            Publisher = Company(g, "publisher"),
            Description = Text(g, "summary"),
            ReleaseDate = Release(g),
            Genres = genres.Count > 0 ? genres : null,
            Series = Names(g, "collections").FirstOrDefault(),
            Franchise = Names(g, "franchises").FirstOrDefault(),
            CoverUrl = ImageId(g, "cover") is { } cover ? ImageUrl(cover, "cover_big") : null,
            HeroUrl = heroId is null ? null : ImageUrl(heroId, "1080p"),
            ScreenshotUrls = ImageIds(g, "screenshots").Take(MaxScreenshots).Select(id => ImageUrl(id, "screenshot_big")).ToList() is { Count: > 0 } shots ? shots : null,
        };
    }

    private static string? Id(JsonElement g) =>
        g.TryGetProperty("id", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64().ToString() : null;

    private static string? Text(JsonElement g, string name) =>
        g.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static DateOnly? Release(JsonElement g) =>
        g.TryGetProperty("first_release_date", out var v) && v.ValueKind == JsonValueKind.Number
            ? DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeSeconds(v.GetInt64()).UtcDateTime)
            : null;

    private static string? ImageId(JsonElement g, string property) =>
        g.TryGetProperty(property, out var v) ? Text(v, "image_id") : null;

    private static string? FirstImageId(JsonElement g, string property)
    {
        if (g.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (Text(item, "image_id") is { } id)
                {
                    return id;
                }
            }
        }

        return null;
    }

    private static List<string> ImageIds(JsonElement g, string property)
    {
        var ids = new List<string>();
        if (g.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (Text(item, "image_id") is { } id)
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    private static List<string> Names(JsonElement g, string property)
    {
        var names = new List<string>();
        if (g.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (Text(item, "name") is { } name)
                {
                    names.Add(name);
                }
            }
        }

        return names;
    }

    /// <summary>The first company flagged as developer or publisher, as IGDB lists them in involved_companies.</summary>
    private static string? Company(JsonElement g, string role)
    {
        if (g.TryGetProperty("involved_companies", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.TryGetProperty(role, out var flag) && flag.ValueKind == JsonValueKind.True
                    && item.TryGetProperty("company", out var company) && Text(company, "name") is { } name)
                {
                    return name;
                }
            }
        }

        return null;
    }
}
