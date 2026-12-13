using System.Text;

namespace Urar.Application.Metadata;

/// <summary>
/// Decides whether a search result is clearly the same game. Being wrong is worse than being
/// unsure: an unsure game stays as it is and the user can pick the match by hand.
/// </summary>
public static class MetadataMatcher
{
    private static readonly Dictionary<string, string> Romans = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8",
        ["ix"] = "9", ["x"] = "10", ["xi"] = "11", ["xii"] = "12", ["xiii"] = "13", ["xiv"] = "14", ["xv"] = "15",
    };

    public static string Normalize(string name)
    {
        var text = name.Replace("&", " and ", StringComparison.Ordinal).Normalize(NormalizationForm.FormD);
        var tokens = new List<string>();
        var current = new StringBuilder();
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(char.ToLowerInvariant(ch));
            }
            else if (current.Length > 0 && !char.IsLetterOrDigit(ch) && !IsMark(ch))
            {
                tokens.Add(current.ToString());
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            tokens.Add(current.ToString());
        }

        // A numeral after the first word is a sequel number: "Diablo IV" and "Diablo 4" are the same game.
        for (var i = 1; i < tokens.Count; i++)
        {
            if (Romans.TryGetValue(tokens[i], out var digits))
            {
                tokens[i] = digits;
            }
        }

        var result = string.Concat(tokens);
        return result.StartsWith("the", StringComparison.Ordinal) && result.Length > 5 ? result[3..] : result;
    }

    private static readonly string[] EditionSuffixes =
    [
        "definitiveedition", "completeedition", "enhancededition", "remasterededition", "ultimateedition", "deluxeedition",
        "gameoftheyearedition", "directorscut", "gameoftheyear", "anniversaryedition", "legendaryedition", "collectorsedition",
        "specialedition", "standardedition", "definitive", "remastered", "remaster", "complete", "enhanced", "ultimate", "deluxe",
        "anniversary", "legendary", "redux", "goty", "edition", "hd",
    ];

    /// <summary>
    /// The name without edition words at its end, so "Metro: Last Light Redux" and "Metro: Last Light" are the same game.
    /// A remake is not an edition: it stays a different game.
    /// </summary>
    public static string BaseKey(string name)
    {
        var key = Normalize(name);
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var suffix in EditionSuffixes)
            {
                if (key.Length - suffix.Length >= 3 && key.EndsWith(suffix, StringComparison.Ordinal))
                {
                    key = key[..^suffix.Length];
                    changed = true;
                    break;
                }
            }
        }

        return key;
    }

    private static bool IsMark(char ch) =>
        System.Globalization.CharUnicodeInfo.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.NonSpacingMark;

    public static MetadataMatch? Best(string gameName, IReadOnlyList<MetadataMatch> matches)
    {
        var wanted = Normalize(gameName);
        if (wanted.Length == 0)
        {
            return null;
        }

        var exact = matches.FirstOrDefault(m => Normalize(m.Name) == wanted);
        if (exact is not null)
        {
            return exact;
        }

        // "Hades" may match "Hades: Definitive Edition", but never "Hades II" or "Portal Stories".
        foreach (var match in matches)
        {
            var candidate = Normalize(match.Name);
            var (shorter, longer) = candidate.Length <= wanted.Length ? (candidate, wanted) : (wanted, candidate);
            if (shorter.Length > 0 && longer.StartsWith(shorter, StringComparison.Ordinal) && IsOnlyEditionWords(longer[shorter.Length..]))
            {
                return match;
            }
        }

        return null;
    }

    private static readonly string[] EditionWords =
    [
        "definitive", "edition", "remastered", "remaster", "remake", "goty", "gameoftheyear", "deluxe", "complete",
        "enhanced", "directorscut", "anniversary", "ultimate", "legendary", "collectors", "standard", "special",
    ];

    private static bool IsOnlyEditionWords(string rest)
    {
        var left = rest;
        var progressed = true;
        while (left.Length > 0 && progressed)
        {
            progressed = false;
            foreach (var word in EditionWords)
            {
                if (left.StartsWith(word, StringComparison.Ordinal))
                {
                    left = left[word.Length..];
                    progressed = true;
                    break;
                }
            }
        }

        return rest.Length > 0 && left.Length == 0;
    }
}
