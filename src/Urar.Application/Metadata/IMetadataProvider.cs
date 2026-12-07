using Urar.Domain.Games;

namespace Urar.Application.Metadata;

public sealed record MetadataMatch(
    MetadataSourceKind Source,
    string ExternalId,
    string Name,
    int? Year = null,
    string? Developer = null,
    string? CoverUrl = null);

/// <summary>A source of game metadata (IGDB first). New sources are new implementations of this.</summary>
public interface IMetadataProvider
{
    string Name { get; }
    Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default);
    Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default);
}
