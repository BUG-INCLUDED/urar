using System.Text.RegularExpressions;
using Urar.Application.Metadata;

namespace Urar.Application.Discover;

/// <summary>A game as a store lists it: its id there and its name.</summary>
public sealed record StoreCandidate(string Id, string Name);

public enum ItemKind { Game, Dlc }

public enum StoreAvailability { Unknown, Available, ComingSoon, NotForSale }

/// <summary>
/// The rules for reading store listings, kept apart from any network code so they can be tested. They answer: is this
/// listing the same game, which edition is the latest, can it be bought, and is it really a game or an add-on.
/// The word lists are data at the top, so a new edition word is one line.
/// </summary>
public static partial class StoreRules
{
    /// <summary>Edition words and how new they are. A higher rank is a later version of the same game.</summary>
    private static readonly (string Words, int Rank)[] EditionRanks =
    [
        ("redux", 3), ("remastered", 3), ("remaster", 3), ("definitive", 3), ("enhanced", 3), ("anniversary", 3), ("hd", 3),
        ("complete", 2), ("game of the year", 2), ("goty", 2), ("deluxe", 2), ("ultimate", 2), ("gold", 2), ("special", 2),
        ("legendary", 2), ("collectors", 2), ("directors cut", 2), ("collection", 2),
    ];

    /// <summary>Steam types that are not a game of their own.</summary>
    private static readonly string[] AddOnTypes = ["dlc", "music", "demo", "mod", "advertising", "video", "episode", "series"];

    [GeneratedRegex(@"\b(expansion|dlc|season pass|soundtrack|ost|demo|playtest|mod|artbook|art book|add-?on|upgrade pack|bonus content)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AddOnPattern();

    [GeneratedRegex(@"\s*[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Bracketed();

    private static string Words(string name)
    {
        var text = name.Replace("'", string.Empty, StringComparison.Ordinal).Replace("’", string.Empty, StringComparison.Ordinal).ToLowerInvariant();
        var chars = text.Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray();
        return " " + string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
    }

    /// <summary>The keys a name can be looked up by: as written, without edition words, and without a bracketed year or note.</summary>
    public static IReadOnlyList<string> NameKeys(string name)
    {
        var keys = new List<string>();
        foreach (var variant in new[] { name, Bracketed().Replace(name, string.Empty).Trim() })
        {
            foreach (var key in new[] { MetadataMatcher.Normalize(variant), MetadataMatcher.BaseKey(variant) })
            {
                if (key.Length > 0 && !keys.Contains(key))
                {
                    keys.Add(key);
                }
            }
        }

        return keys;
    }

    /// <summary>How late a version is: 0 for the plain game, up to 3 for Redux, Remastered, Definitive and the like.</summary>
    public static int EditionRank(string name)
    {
        var words = Words(name);
        var rank = 0;
        foreach (var (word, value) in EditionRanks)
        {
            if (words.Contains(" " + word + " ", StringComparison.Ordinal))
            {
                rank = Math.Max(rank, value);
            }
        }

        return rank;
    }

    public static bool IsRemake(string name) => Words(name).Contains(" remake ", StringComparison.Ordinal);

    /// <summary>True when the name itself says it is not the game: Expansion, DLC, Season Pass, Soundtrack, Demo, Mod.</summary>
    public static bool LooksLikeAddOn(string name) => AddOnPattern().IsMatch(name);

    /// <summary>1 for the same name, 0.9 for the same game apart from edition words, 0 for anything else.</summary>
    public static double Confidence(string requested, string candidate)
    {
        var a = Bracketed().Replace(requested, string.Empty).Trim();
        var b = Bracketed().Replace(candidate, string.Empty).Trim();
        if (MetadataMatcher.Normalize(a) == MetadataMatcher.Normalize(b))
        {
            return 1;
        }

        return MetadataMatcher.BaseKey(a) == MetadataMatcher.BaseKey(b) && MetadataMatcher.BaseKey(a).Length >= 3 ? 0.9 : 0;
    }

    public const double Accepted = 0.9;

    /// <summary>
    /// Of every listing that is the same game, the latest edition. Add-ons, remakes (a different game) and weak matches are
    /// passed over. Null when nothing is clearly the game.
    /// </summary>
    public static StoreCandidate? PickLatest(string requested, IEnumerable<StoreCandidate> candidates)
    {
        var wantsAddOn = LooksLikeAddOn(requested);
        var wantsRemake = IsRemake(requested);
        return candidates
            .Where(c => Confidence(requested, c.Name) >= Accepted)
            .Where(c => wantsAddOn || !LooksLikeAddOn(c.Name))
            .Where(c => wantsRemake || !IsRemake(c.Name))
            .OrderByDescending(c => EditionRank(c.Name))
            .ThenByDescending(c => Confidence(requested, c.Name))
            .ThenBy(c => c.Name.Length)
            .ThenBy(c => c.Id, StringComparer.Ordinal)
            .FirstOrDefault();
    }

    /// <summary>
    /// Whether a listing is an add-on, and for which game. Steam's own type decides when it is known; otherwise the name does:
    /// words such as Expansion, or a title that starts with a game the user owns ("Half-Life 2: Episode One").
    /// </summary>
    public static (ItemKind Kind, string? BaseGame) Classify(string name, string? steamType, string? fullGameName, ISet<string> ownedBaseKeys)
    {
        if (!string.IsNullOrWhiteSpace(steamType))
        {
            if (AddOnTypes.Contains(steamType.Trim().ToLowerInvariant()))
            {
                return (ItemKind.Dlc, string.IsNullOrWhiteSpace(fullGameName) ? null : fullGameName);
            }

            return (ItemKind.Game, null);
        }

        if (LooksLikeAddOn(name))
        {
            return (ItemKind.Dlc, PrefixBeforeSubtitle(name));
        }

        if (PrefixBeforeSubtitle(name) is { } prefix && MetadataMatcher.BaseKey(prefix).Length >= 3
            && ownedBaseKeys.Contains(MetadataMatcher.BaseKey(prefix)) && !ownedBaseKeys.Contains(MetadataMatcher.BaseKey(name)))
        {
            return (ItemKind.Dlc, prefix);
        }

        return (ItemKind.Game, null);
    }

    /// <summary>"Half-Life 2: Episode One" gives "Half-Life 2". Null when there is no subtitle.</summary>
    public static string? PrefixBeforeSubtitle(string name)
    {
        var cut = name.IndexOf(':', StringComparison.Ordinal);
        if (cut < 0)
        {
            cut = name.IndexOf(" - ", StringComparison.Ordinal);
        }

        return cut > 2 ? name[..cut].Trim() : null;
    }

    /// <summary>Whether a store sells the game: it has a price (or is free), is coming soon, or is no longer on sale.</summary>
    public static StoreAvailability Availability(StoreCard? card)
    {
        if (card is null)
        {
            return StoreAvailability.Unknown;
        }

        if (card.ComingSoon)
        {
            return StoreAvailability.ComingSoon;
        }

        // A missing price is not proof: only a page with no way to buy at all counts as not for sale.
        return card.NoPurchaseOption && card.PriceCents is null ? StoreAvailability.NotForSale : StoreAvailability.Available;
    }

    public static bool ShowsButton(StoreAvailability availability) => availability != StoreAvailability.NotForSale;

    /// <summary>
    /// The final list: every other place is one of your best matches, the others branch out to games outside your top
    /// genre. Then no genre may hold more than a quarter of the list.
    /// </summary>
    public static List<DiscoverItem> Mix(IReadOnlyList<DiscoverItem> ranked, string? topGenre, int take)
    {
        var best = ranked.OrderByDescending(i => i.Score).ToList();
        var branch = topGenre is null
            ? []
            : best.Where(i => i.Genres.Count > 0 && !i.Genres.Contains(topGenre, StringComparer.OrdinalIgnoreCase)).ToList();

        var mixed = new List<DiscoverItem>();
        var used = new HashSet<string>();
        int m = 0, b = 0;
        while (mixed.Count < take && (m < best.Count || b < branch.Count))
        {
            while (m < best.Count && used.Contains(best[m].Key))
            {
                m++;
            }

            if (m < best.Count)
            {
                used.Add(best[m].Key);
                mixed.Add(best[m]);
            }

            while (b < branch.Count && used.Contains(branch[b].Key))
            {
                b++;
            }

            if (mixed.Count < take && b < branch.Count)
            {
                used.Add(branch[b].Key);
                mixed.Add(branch[b]);
            }
        }

        return LimitPerGenre(mixed, take, 4.0);
    }

    /// <summary>
    /// Keeps one genre from filling the list: at most a third of the places go to any one first genre. The rest
    /// follow after the others, so nothing is lost when the list would otherwise be short.
    /// </summary>
    public static List<DiscoverItem> LimitPerGenre(IReadOnlyList<DiscoverItem> ordered, int take, double divisor = 3.0)
    {
        var cap = Math.Max(3, (int)Math.Ceiling(take / divisor));
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var chosen = new List<DiscoverItem>();
        var later = new List<DiscoverItem>();
        foreach (var item in ordered)
        {
            // An item counts against each of its first two genres, so "Action, Shooter" cannot sneak past a Shooter limit.
            var genres = item.Genres.Take(2).ToList();
            if (genres.All(g => counts.GetValueOrDefault(g) < cap))
            {
                foreach (var g in genres)
                {
                    counts[g] = counts.GetValueOrDefault(g) + 1;
                }

                chosen.Add(item);
            }
            else
            {
                later.Add(item);
            }
        }

        return chosen.Concat(later).Take(take).ToList();
    }
}
