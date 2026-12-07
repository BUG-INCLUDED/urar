namespace Urar.Domain.Games;

/// <summary>Metadata returned by a provider such as IGDB. Provider-neutral.</summary>
public sealed record GameMetadata
{
    public required MetadataSourceKind Source { get; init; }
    public required string ExternalId { get; init; }
    public string? Name { get; init; }
    public string? Developer { get; init; }
    public string? Publisher { get; init; }
    public string? Description { get; init; }
    public DateOnly? ReleaseDate { get; init; }
    public IReadOnlyList<string>? Genres { get; init; }
    public string? Series { get; init; }
    public string? Franchise { get; init; }
    public string? CoverUrl { get; init; }
    public string? HeroUrl { get; init; }
    public string? LogoUrl { get; init; }
    public IReadOnlyList<string>? ScreenshotUrls { get; init; }
}
