using Urar.Domain.Games;

namespace Urar.Application.Metadata;

/// <summary>One source's answer about one game.</summary>
public sealed record SourceAnswer(string SourceId, string ExternalId, GameMetadata Meta, DateTime FetchedAtUtc);

/// <summary>Keeps what each source said about each game, so merging never needs the network.</summary>
public interface IMetadataSnapshotStore
{
    Task<IReadOnlyList<SourceAnswer>> ListAsync(Guid gameId, CancellationToken ct = default);
    Task SaveAsync(Guid gameId, string sourceId, string externalId, GameMetadata meta, CancellationToken ct = default);
    Task DeleteAsync(Guid gameId, string sourceId, CancellationToken ct = default);
}

public sealed class InMemoryMetadataSnapshotStore : IMetadataSnapshotStore
{
    private readonly Dictionary<(Guid, string), SourceAnswer> _items = [];

    public Task<IReadOnlyList<SourceAnswer>> ListAsync(Guid gameId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SourceAnswer>>(_items.Where(kv => kv.Key.Item1 == gameId).Select(kv => kv.Value).ToList());

    public Task SaveAsync(Guid gameId, string sourceId, string externalId, GameMetadata meta, CancellationToken ct = default)
    {
        _items[(gameId, sourceId)] = new SourceAnswer(sourceId, externalId, meta, DateTime.UtcNow);
        return Task.CompletedTask;
    }

    public Task DeleteAsync(Guid gameId, string sourceId, CancellationToken ct = default)
    {
        _items.Remove((gameId, sourceId));
        return Task.CompletedTask;
    }
}
