using System.Globalization;
using Urar.Application.Steam;

namespace Urar.Application.Discover;

/// <summary>
/// One shared copy of what Steam's store says. Metadata, Discover and prices all read from it, so a game is fetched once.
/// </summary>
public interface ISteamCatalog
{
    /// <summary>Every Steam listing whose name could be this game: same name, with or without edition words.</summary>
    Task<IReadOnlyList<StoreCandidate>> FindAsync(string name, CancellationToken ct = default);

    /// <summary>The raw store page data for one app, in the user's country, from disk when it is recent. Null when Steam gave nothing.</summary>
    Task<string?> DetailsJsonAsync(string appId, CancellationToken ct = default);
}

/// <summary>The country prices are shown for: the linked Steam account's, else the Windows region, else the US.</summary>
public interface IStoreRegion
{
    /// <summary>A two-letter lower-case country code such as "ma" or "us".</summary>
    Task<string> CountryAsync(CancellationToken ct = default);
}

public sealed class StoreRegion(ISteamAccountStore account, ISteamWebApi steam, Func<string?>? systemRegion = null) : IStoreRegion
{
    private string? _fromSteam;

    public async Task<string> CountryAsync(CancellationToken ct = default)
    {
        if (_fromSteam is not null)
        {
            return _fromSteam;
        }

        var data = account.Load();
        if (data.IsConnected)
        {
            try
            {
                if (Valid(await steam.GetCountryAsync(data.ApiKey!, data.SteamId!, ct)) is { } code)
                {
                    return _fromSteam = code;
                }
            }
            catch (SteamApiException)
            {
                // Fall back to the computer's region below.
            }
        }

        var system = systemRegion is not null ? systemRegion() : RegionOfThisComputer();
        return Valid(system) ?? "us";
    }

    private static string? RegionOfThisComputer()
    {
        try
        {
            return RegionInfo.CurrentRegion.TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Two letters, lower case. "IV" (no region) and anything else is refused.</summary>
    public static string? Valid(string? code)
    {
        if (code is null || code.Length != 2 || !code.All(char.IsLetter))
        {
            return null;
        }

        var lower = code.ToLowerInvariant();
        return lower == "iv" ? null : lower;
    }
}
