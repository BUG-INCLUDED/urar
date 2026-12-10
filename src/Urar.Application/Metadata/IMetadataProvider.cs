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

    /// <summary>A short stable id, saved in settings.</summary>
    string Id => Name.ToLowerInvariant().Replace(' ', '-');

    /// <summary>True when the user must supply their own key before this source works.</summary>
    bool NeedsKey => false;

    /// <summary>True once the user has entered the keys this source needs.</summary>
    bool IsConfigured { get; }

    /// <summary>Tries to sign in. Returns null when it works, otherwise a message the user can read.</summary>
    Task<string?> CheckConnectionAsync(CancellationToken ct = default);

    Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default);
    Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default);
}

/// <summary>A problem talking to a metadata source, with a message fit to show the user.</summary>
public sealed class MetadataException(string message, Exception? inner = null) : Exception(message, inner);
