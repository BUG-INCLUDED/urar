using Urar.Domain.Games;

namespace Urar.Application.Metadata;

/// <summary>The merged answer, and which source each field came from.</summary>
public sealed record MergedMetadata(GameMetadata Meta, IReadOnlyDictionary<string, string> Sources);

/// <summary>Picks, field by field, which source's answer a game uses. No network, no database.</summary>
public static class MetadataMerger
{
    /// <summary>Every field the user can choose a source for, with the name shown in the interface.</summary>
    public static readonly IReadOnlyList<(string Field, string Label)> Fields =
    [
        (Game.Fields.Name, "Title"),
        (Game.Fields.Description, "Description"),
        (Game.Fields.Developer, "Developer"),
        (Game.Fields.Publisher, "Publisher"),
        (Game.Fields.ReleaseDate, "Release date"),
        (Game.Fields.Genres, "Genres"),
        (Game.Fields.Series, "Series"),
        (Game.Fields.Franchise, "Franchise"),
        (Game.Fields.Cover, "Cover"),
        (Game.Fields.Hero, "Banner"),
        (Game.Fields.Logo, "Logo"),
        (Game.Fields.Screenshots, "Screenshots"),
    ];

    /// <summary>The order the "Best quality" preset tries sources in, per field.</summary>
    private static readonly Dictionary<string, string[]> BestOrder = new()
    {
        [Game.Fields.Name] = ["igdb", "steam", "gog"],
        [Game.Fields.Description] = ["igdb", "steam", "gog"],
        [Game.Fields.Developer] = ["steam", "igdb", "gog"],
        [Game.Fields.Publisher] = ["steam", "igdb", "gog"],
        [Game.Fields.ReleaseDate] = ["igdb", "steam", "gog"],
        [Game.Fields.Genres] = ["igdb", "gog", "steam"],
        [Game.Fields.Series] = ["igdb", "steam", "gog"],
        [Game.Fields.Franchise] = ["igdb", "steam", "gog"],
        [Game.Fields.Cover] = ["steam", "gog", "igdb"],
        [Game.Fields.Hero] = ["steam", "igdb", "gog"],
        [Game.Fields.Logo] = ["steam", "igdb", "gog"],
        [Game.Fields.Screenshots] = ["steam", "gog", "igdb"],
    };

    /// <summary>The sources in the order a field should be tried, before the user's per-game pin.</summary>
    public static IReadOnlyList<string> OrderFor(string field, MetadataPreferences prefs)
    {
        var order = BestOrder.TryGetValue(field, out var o) ? o.ToList() : [];

        var front = prefs.Preset switch
        {
            MetadataPreferences.PreferSteam => "steam",
            MetadataPreferences.PreferIgdb => "igdb",
            _ => null,
        };
        if (front is not null)
        {
            MoveToFront(order, front);
        }

        if (prefs.Preset == MetadataPreferences.Custom && prefs.Preferred.TryGetValue(field, out var chosen))
        {
            MoveToFront(order, chosen);
        }

        return order;
    }

    /// <summary>
    /// Merges what the sources answered. A pinned source wins its field when it has a value; otherwise the
    /// field goes to the first source in its order that has one. Returns null when nobody answered.
    /// </summary>
    public static MergedMetadata? Merge(
        IReadOnlyList<SourceAnswer> answers,
        MetadataPreferences prefs,
        IReadOnlyDictionary<string, string>? pins = null,
        IReadOnlySet<string>? pinnedOnly = null)
    {
        if (answers.Count == 0)
        {
            return null;
        }

        var picks = new Dictionary<string, SourceAnswer>();
        foreach (var (field, _) in Fields)
        {
            var ranked = Rank(field, answers, prefs, pins, pinnedOnly);
            var winner = ranked.FirstOrDefault(a => HasValue(field, a.Meta));
            if (winner is not null)
            {
                picks[field] = winner;
            }
        }

        // The game's identity (which source and id are saved on it) follows its title.
        var identity = picks.GetValueOrDefault(Game.Fields.Name) ?? answers[0];

        SourceAnswer? P(string field) => picks.GetValueOrDefault(field);

        var coverWinner = P(Game.Fields.Cover);
        var coverFallback = coverWinner?.Meta.CoverFallbackUrl
            ?? Rank(Game.Fields.Cover, answers, prefs, pins, pinnedOnly)
                .Where(a => a != coverWinner)
                .Select(a => a.Meta.CoverUrl ?? a.Meta.CoverFallbackUrl)
                .FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));

        var meta = new GameMetadata
        {
            Source = identity.Meta.Source,
            ExternalId = identity.ExternalId,
            Name = P(Game.Fields.Name)?.Meta.Name,
            Description = P(Game.Fields.Description)?.Meta.Description,
            Developer = P(Game.Fields.Developer)?.Meta.Developer,
            Publisher = P(Game.Fields.Publisher)?.Meta.Publisher,
            ReleaseDate = P(Game.Fields.ReleaseDate)?.Meta.ReleaseDate,
            Genres = P(Game.Fields.Genres) is { } g ? GenreVocabulary.MapAll(g.Meta.Genres) : null,
            Series = P(Game.Fields.Series)?.Meta.Series,
            Franchise = P(Game.Fields.Franchise)?.Meta.Franchise,
            CoverUrl = coverWinner?.Meta.CoverUrl,
            CoverFallbackUrl = coverFallback,
            HeroUrl = P(Game.Fields.Hero)?.Meta.HeroUrl,
            LogoUrl = P(Game.Fields.Logo)?.Meta.LogoUrl,
            ScreenshotUrls = P(Game.Fields.Screenshots)?.Meta.ScreenshotUrls,
        };

        var sources = picks.ToDictionary(kv => kv.Key, kv => kv.Value.SourceId);
        return new MergedMetadata(meta, sources);
    }

    /// <summary>A short text for how a source answered a field, for the side-by-side view. Null when it has nothing.</summary>
    public static string? Describe(string field, GameMetadata m) => field switch
    {
        Game.Fields.Name => Text(m.Name),
        Game.Fields.Description => Text(m.Description),
        Game.Fields.Developer => Text(m.Developer),
        Game.Fields.Publisher => Text(m.Publisher),
        Game.Fields.ReleaseDate => m.ReleaseDate?.ToString("d MMMM yyyy"),
        Game.Fields.Genres => GenreVocabulary.MapAll(m.Genres) is { Count: > 0 } g ? string.Join(", ", g) : null,
        Game.Fields.Series => Text(m.Series),
        Game.Fields.Franchise => Text(m.Franchise),
        Game.Fields.Cover => Text(m.CoverUrl) is null && Text(m.CoverFallbackUrl) is null ? null : "Cover picture",
        Game.Fields.Hero => Text(m.HeroUrl) is null ? null : "Banner picture",
        Game.Fields.Logo => Text(m.LogoUrl) is null ? null : "Logo picture",
        Game.Fields.Screenshots => m.ScreenshotUrls is { Count: > 0 } s ? $"{s.Count} screenshots" : null,
        _ => null,
    };

    public static bool HasValue(string field, GameMetadata m) => Describe(field, m) is not null;

    private static IEnumerable<SourceAnswer> Rank(
        string field,
        IReadOnlyList<SourceAnswer> answers,
        MetadataPreferences prefs,
        IReadOnlyDictionary<string, string>? pins,
        IReadOnlySet<string>? pinnedOnly = null)
    {
        var order = OrderFor(field, prefs).ToList();
        if (pins is not null && pins.TryGetValue(field, out var pinned))
        {
            MoveToFront(order, pinned);
        }

        // A source that is switched off only counts for the details the user chose from it.
        return answers
            .Where(a => pinnedOnly is null || !pinnedOnly.Contains(a.SourceId) || (pins is not null && pins.GetValueOrDefault(field) == a.SourceId))
            .OrderBy(a =>
            {
                var i = order.IndexOf(a.SourceId);
                return i < 0 ? int.MaxValue : i;
            })
            .ThenBy(a => a.SourceId, StringComparer.Ordinal);
    }

    private static void MoveToFront(List<string> order, string id)
    {
        order.Remove(id);
        order.Insert(0, id);
    }

    private static string? Text(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
