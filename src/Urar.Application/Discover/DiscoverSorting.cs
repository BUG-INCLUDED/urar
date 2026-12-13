namespace Urar.Application.Discover;

public enum DiscoverSort { BestMatch, Newest, Oldest, PriceLow, PriceHigh, Name }

public static class DiscoverSorting
{
    /// <summary>Orders recommendations. Games with no known date or price always come last; ties keep the best match first.</summary>
    public static IReadOnlyList<DiscoverItem> Apply(IEnumerable<DiscoverItem> items, DiscoverSort sort)
    {
        var byMatch = items.OrderByDescending(i => i.Score).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return sort switch
        {
            DiscoverSort.Newest => byMatch.Where(i => Date(i) is not null).OrderByDescending(Date).Concat(byMatch.Where(i => Date(i) is null)).ToList(),
            DiscoverSort.Oldest => byMatch.Where(i => Date(i) is not null).OrderBy(Date).Concat(byMatch.Where(i => Date(i) is null)).ToList(),
            DiscoverSort.PriceLow => byMatch.Where(i => i.PriceCents is not null).OrderBy(i => i.PriceCents).Concat(byMatch.Where(i => i.PriceCents is null)).ToList(),
            DiscoverSort.PriceHigh => byMatch.Where(i => i.PriceCents is not null).OrderByDescending(i => i.PriceCents).Concat(byMatch.Where(i => i.PriceCents is null)).ToList(),
            DiscoverSort.Name => byMatch.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            _ => byMatch,
        };
    }

    private static DateOnly? Date(DiscoverItem item) => item.ReleaseDate ?? (item.Year is { } y ? new DateOnly(y, 1, 1) : null);
}
