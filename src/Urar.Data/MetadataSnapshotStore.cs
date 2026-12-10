using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data;

/// <summary>Saves each source's answer about each game in the library database.</summary>
public sealed class MetadataSnapshotStore(IDbContextFactory<UrarDbContext> factory) : IMetadataSnapshotStore
{
    public async Task<IReadOnlyList<SourceAnswer>> ListAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.MetadataSnapshots.AsNoTracking().Where(s => s.GameId == gameId).ToListAsync(ct);
        var answers = new List<SourceAnswer>();
        foreach (var row in rows.OrderBy(r => r.SourceId, StringComparer.Ordinal))
        {
            try
            {
                if (JsonSerializer.Deserialize<GameMetadata>(row.Json) is { } meta)
                {
                    answers.Add(new SourceAnswer(row.SourceId, row.ExternalId, meta, row.FetchedAtUtc));
                }
            }
            catch (JsonException)
            {
                // An unreadable old answer is skipped; the next fetch replaces it.
            }
        }

        return answers;
    }

    public async Task SaveAsync(Guid gameId, string sourceId, string externalId, GameMetadata meta, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = await db.MetadataSnapshots.FirstOrDefaultAsync(s => s.GameId == gameId && s.SourceId == sourceId, ct);
        if (row is null)
        {
            row = new MetadataSnapshot { GameId = gameId, SourceId = sourceId };
            db.MetadataSnapshots.Add(row);
        }

        row.ExternalId = externalId;
        row.Json = JsonSerializer.Serialize(meta);
        row.FetchedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteAsync(Guid gameId, string sourceId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.MetadataSnapshots.Where(s => s.GameId == gameId && s.SourceId == sourceId).ExecuteDeleteAsync(ct);
    }
}
