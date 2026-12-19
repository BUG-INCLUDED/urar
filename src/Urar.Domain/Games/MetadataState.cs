namespace Urar.Domain.Games;

/// <summary>
/// The details and artwork a metadata fetch can change, and nothing else.
/// Used to undo a fetch without touching play time, favourites, status or paths the user set.
/// </summary>
public sealed record MetadataState(
    string Name,
    string? Developer,
    string? Publisher,
    string? Description,
    DateOnly? ReleaseDate,
    IReadOnlyList<string> Genres,
    string? Series,
    string? Franchise,
    MetadataSourceKind MetadataSource,
    string? MetadataExternalId,
    IReadOnlyList<string> FieldSources,
    string? CoverPath,
    string? HeroPath,
    string? LogoPath,
    IReadOnlyList<string> ScreenshotPaths);
