using System.Text;

namespace Urar.Application.Metadata;

/// <summary>
/// Decides whether a search result is clearly the same game. Being wrong is worse than being
/// unsure: an unsure game stays as it is and the user can pick the match by hand.
/// </summary>
public static class MetadataMatcher
{
    public static string Normalize(string name)
    {
        var text = name.Replace("&", " and ", StringComparison.Ordinal);
        var sb = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        var result = sb.ToString();
        return result.StartsWith("the", StringComparison.Ordinal) && result.Length > 5 ? result[3..] : result;
    }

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
