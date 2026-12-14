namespace Urar.Application.Discover;

/// <summary>A game the user plays (or owns on Steam), used to find games like it.</summary>
public sealed record DiscoverSeed(string Name, string? SteamAppId, double Hours);

/// <summary>
/// A game a source offers. Relation says why it came up: "series", "developer" or "publisher" with the seed game's name
/// in Because, or "genre" with the genre label.
/// </summary>
public sealed record WikidataHit(string QId, string Name, string? SteamAppId, string? GogSlug, int Links, string Relation, string? Because, string? SeedQId = null, string? EpicSlug = null);

public sealed record WikidataFacts(string QId, IReadOnlyList<string> Genres, string? Developer, string? Publisher, string? Series, int? Year, DateOnly? Released = null);

/// <summary>What Steam's store says about a game: a line about it, its picture and its price.</summary>
public sealed record StoreCard(
    string? Description, string? ImageUrl, string? Price, int? PriceCents = null, DateOnly? Released = null,
    string? Name = null, string? Type = null, string? FullGameName = null, bool ComingSoon = false, bool NoPurchaseOption = false,
    IReadOnlyList<string>? Developers = null, IReadOnlyList<string>? Publishers = null, IReadOnlyList<string>? Genres = null);

public sealed class DiscoverException(string message) : Exception(message);

/// <summary>One recommendation, with the reasons it was picked.</summary>
public sealed record DiscoverItem
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? SteamAppId { get; init; }
    public string? GogSlug { get; init; }
    public string? EpicSlug { get; init; }
    public string? Developer { get; init; }
    public string? Publisher { get; init; }
    public string? Series { get; init; }
    public int? Year { get; init; }
    public DateOnly? ReleaseDate { get; init; }
    public int? PriceCents { get; init; }
    public List<string> Genres { get; init; } = [];
    public List<string> Reasons { get; init; } = [];
    public double Score { get; init; }
    public string? Description { get; init; }
    public string? ImageFile { get; init; }

    /// <summary>True when the picture is the tall store cover; false for a wide store banner.</summary>
    public bool Portrait { get; init; }
    public string? Price { get; init; }

    /// <summary>A game, or an add-on (DLC, expansion, soundtrack) that is marked rather than hidden.</summary>
    public ItemKind Kind { get; init; }

    /// <summary>The game an add-on belongs to, when known.</summary>
    public string? BaseGame { get; init; }

    /// <summary>The latest edition's own name when it differs from the name above ("Metro: Last Light Redux").</summary>
    public string? EditionName { get; init; }

    public StoreAvailability SteamAvailability { get; init; }
}

public sealed record DiscoverResult
{
    public DateTime GeneratedAtUtc { get; init; }
    public int SeedCount { get; init; }
    public int LeftOutOwned { get; init; }
    public string? Note { get; init; }
    public string? Stats { get; init; }
    public List<DiscoverItem> Items { get; init; } = [];
}

public interface IWikidataClient
{
    /// <summary>Games sharing a series, developer or publisher with the seeds.</summary>
    Task<IReadOnlyList<WikidataHit>> RelativesAsync(IReadOnlyList<DiscoverSeed> seeds, CancellationToken ct = default);

    /// <summary>The best-known games of each of our genres.</summary>
    Task<IReadOnlyList<WikidataHit>> PopularInGenresAsync(IReadOnlyList<string> genres, CancellationToken ct = default);

    Task<IReadOnlyList<WikidataFacts>> FactsAsync(IReadOnlyList<string> qids, CancellationToken ct = default);
}

public interface ISteamStoreCards
{
    Task<StoreCard?> GetAsync(string appId, CancellationToken ct = default);
}

public interface IDiscoverStore
{
    DiscoverResult? Load();
    void Save(DiscoverResult result);
    HashSet<string> LoadDismissed();
    void SaveDismissed(IReadOnlyCollection<string> keys);
}

/// <summary>Finds a game on a store by its exact name, so a link only exists when the game does.</summary>
public interface IStoreLinks
{
    Task<string?> FindSteamAppIdAsync(string name, CancellationToken ct = default);
    Task<string?> FindGogSlugAsync(string name, CancellationToken ct = default);
    Task<string?> FindEpicSlugAsync(string name, CancellationToken ct = default);

    /// <summary>Why the last Epic lookup failed, or null when it did not.</summary>
    string? EpicProblem => null;
}

public interface IDiscoverImages
{
    /// <summary>Saves a picture for a recommendation and returns where, or null when it could not be fetched.</summary>
    Task<string?> DownloadAsync(string key, string url, CancellationToken ct = default);
}
