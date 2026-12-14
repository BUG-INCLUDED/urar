namespace Urar.Application.Discover;

/// <summary>
/// Orders candidate games for one user. Genre comes first (how much of what you play is in the candidate's genres),
/// then series, developer and publisher shared with games you play, and how well known the game is settles the rest.
/// </summary>
public static class DiscoverRanker
{
    public const double GenreWeight = 10;
    public const double SeriesBonus = 3;
    public const double DeveloperBonus = 2;
    public const double PublisherBonus = 1;

    public static List<DiscoverItem> Rank(
        IEnumerable<WikidataHit> hits,
        IReadOnlyDictionary<string, WikidataFacts> facts,
        IReadOnlyDictionary<string, double> genreWeights,
        int take)
    {
        var groups = hits.GroupBy(h => h.QId).ToList();
        if (groups.Count == 0)
        {
            return [];
        }

        var maxLinks = Math.Max(1, groups.Max(g => g.Max(h => h.Links)));
        var topWeight = genreWeights.Values.OrderByDescending(w => w).Take(3).Sum();
        var items = new List<DiscoverItem>();

        foreach (var group in groups)
        {
            var first = group.First();
            facts.TryGetValue(first.QId, out var f);
            List<string> genres = f is null ? [] : DiscoverGenres.Map(f.Genres).ToList();

            var genreScore = 0.0;
            if (topWeight > 0)
            {
                genreScore = Math.Min(1.0, genres.Sum(g => genreWeights.GetValueOrDefault(g)) / topWeight);
            }

            var bonus = 0.0;
            var reasons = new List<string>();
            AddReason(group, "series", "Same series as", SeriesBonus, ref bonus, reasons);
            AddReason(group, "developer", "Same developer as", DeveloperBonus, ref bonus, reasons);
            AddReason(group, "publisher", "Same publisher as", PublisherBonus, ref bonus, reasons);

            if (genreScore > 0)
            {
                var liked = genres.OrderByDescending(g => genreWeights.GetValueOrDefault(g)).First();
                reasons.Add($"You play a lot of {liked}");
            }

            if (genreScore <= 0 && bonus <= 0)
            {
                continue;
            }

            var popularity = Math.Log10(group.Max(h => h.Links) + 1) / Math.Log10(maxLinks + 1);
            items.Add(new DiscoverItem
            {
                Key = first.QId,
                Name = first.Name,
                SteamAppId = group.Select(h => h.SteamAppId).FirstOrDefault(s => s is not null),
                GogSlug = group.Select(h => h.GogSlug).FirstOrDefault(s => s is not null),
                EpicSlug = group.Select(h => h.EpicSlug).FirstOrDefault(s => s is not null),
                Developer = f?.Developer,
                Publisher = f?.Publisher,
                Series = f?.Series,
                Year = f?.Year ?? f?.Released?.Year,
                ReleaseDate = f?.Released,
                Genres = genres,
                Reasons = reasons,
                Score = genreScore * GenreWeight + bonus + popularity,
            });
        }

        // Editions and re-releases of one game come up as separate entries. Keep the best-ranked one.
        var best = items
            .OrderByDescending(i => i.Score)
            .ThenByDescending(i => i.SteamAppId is not null)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .GroupBy(i => Metadata.MetadataMatcher.BaseKey(i.Name))
            .Select(g => g.First())
            .OrderByDescending(i => i.Score)
            .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // One genre (Shooter, say) must not fill the page.
        return StoreRules.LimitPerGenre(best, take);
    }

    private static void AddReason(IEnumerable<WikidataHit> group, string relation, string text, double points, ref double bonus, List<string> reasons)
    {
        var hit = group.FirstOrDefault(h => h.Relation == relation);
        if (hit is null)
        {
            return;
        }

        bonus += points;
        reasons.Add(string.IsNullOrWhiteSpace(hit.Because) ? $"{text} a game you play" : $"{text} {hit.Because}");
    }
}
