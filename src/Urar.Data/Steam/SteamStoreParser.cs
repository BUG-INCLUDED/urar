using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data.Steam;

/// <summary>Turns the Steam Store's JSON into URAR's own types. Kept apart from the network code so it can be tested alone.</summary>
public static partial class SteamStoreParser
{
    private const int MaxScreenshots = 5;

    private static readonly string[] DateFormats =
        ["MMM d, yyyy", "d MMM, yyyy", "MMMM d, yyyy", "d MMMM, yyyy", "MMM yyyy", "yyyy"];

    private static string Cdn(string id, string file) => $"https://cdn.cloudflare.steamstatic.com/steam/apps/{id}/{file}";

    public static IReadOnlyList<MetadataMatch> ParseSearch(string json)
    {
        var list = new List<MetadataMatch>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return list;
        }

        foreach (var item in items.EnumerateArray())
        {
            // Bundles and packages are not games. DLC and soundtracks still show up as "app"; the matcher sorts those out.
            if (item.TryGetProperty("type", out var type) && type.GetString() is { } kind
                && !string.Equals(kind, "app", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (item.TryGetProperty("id", out var idElement) && idElement.ValueKind == JsonValueKind.Number
                && item.TryGetProperty("name", out var nameElement) && nameElement.GetString() is { Length: > 0 } name)
            {
                var id = idElement.GetInt64().ToString(CultureInfo.InvariantCulture);
                list.Add(new MetadataMatch(MetadataSourceKind.SteamStore, id, name, null, null, Cdn(id, "library_600x900.jpg")));
            }
        }

        return list;
    }

    public static GameMetadata? ParseDetails(string json, string id)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(id, out var entry)
            || !entry.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True
            || !entry.TryGetProperty("data", out var data))
        {
            return null;
        }

        var genres = Descriptions(data, "genres");
        var shots = Shots(data);

        return new GameMetadata
        {
            Source = MetadataSourceKind.SteamStore,
            ExternalId = id,
            Name = Text(data, "name"),
            Developer = Strings(data, "developers").FirstOrDefault(),
            Publisher = Strings(data, "publishers").FirstOrDefault(),
            Description = Clean(Text(data, "short_description")),
            ReleaseDate = ReleaseDate(data),
            Genres = genres.Count > 0 ? genres : null,
            CoverUrl = Cdn(id, "library_600x900.jpg"),
            CoverFallbackUrl = Text(data, "header_image"),
            HeroUrl = Cdn(id, "library_hero.jpg"),
            LogoUrl = Cdn(id, "logo.png"),
            ScreenshotUrls = shots.Count > 0 ? shots : null,
        };
    }

    public static DateOnly? ParseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return DateTime.TryParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? DateOnly.FromDateTime(date)
            : null;
    }

    /// <summary>Steam descriptions carry HTML entities and the odd tag.</summary>
    public static string? Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var text = Tags().Replace(WebUtility.HtmlDecode(html), " ");
        text = Spaces().Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static DateOnly? ReleaseDate(JsonElement data)
    {
        if (!data.TryGetProperty("release_date", out var release))
        {
            return null;
        }

        if (release.TryGetProperty("coming_soon", out var soon) && soon.ValueKind == JsonValueKind.True)
        {
            return null;
        }

        return ParseDate(Text(release, "date"));
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;

    private static List<string> Strings(JsonElement e, string name)
    {
        var list = new List<string>();
        if (e.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            list.AddRange(array.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x))!);
        }

        return list;
    }

    private static List<string> Descriptions(JsonElement e, string name)
    {
        var list = new List<string>();
        if (e.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray())
            {
                if (Text(item, "description") is { } d)
                {
                    list.Add(d);
                }
            }
        }

        return list;
    }

    private static List<string> Shots(JsonElement e)
    {
        var list = new List<string>();
        if (e.TryGetProperty("screenshots", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in array.EnumerateArray().Take(MaxScreenshots))
            {
                if (Text(item, "path_full") is { } url)
                {
                    list.Add(url);
                }
            }
        }

        return list;
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
