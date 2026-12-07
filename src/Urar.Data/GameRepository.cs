using Microsoft.EntityFrameworkCore;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Data;

public sealed class GameRepository(IDbContextFactory<UrarDbContext> factory) : IGameRepository
{
    public async Task<Game?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
    }

    public async Task<IReadOnlyList<Game>> ListAsync(GameQuery query, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        IQueryable<Game> q = db.Games.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Text))
        {
            var pattern = $"%{query.Text.Trim()}%";
            q = q.Where(g => EF.Functions.Like(g.Name, pattern));
        }

        q = query.Filter switch
        {
            LibraryFilter.Installed => q.Where(g => g.IsInstalled && !g.IsMissing),
            LibraryFilter.Favorites => q.Where(g => g.IsFavorite),
            LibraryFilter.Playing => q.Where(g => g.Status == PlayStatus.Playing),
            LibraryFilter.Completed => q.Where(g => g.Status == PlayStatus.Completed),
            LibraryFilter.Backlog => q.Where(g => g.Status == PlayStatus.Backlog),
            LibraryFilter.Missing => q.Where(g => g.IsMissing),
            _ => q,
        };

        q = query.Sort switch
        {
            LibrarySort.RecentlyPlayed => q.OrderByDescending(g => g.LastPlayedAtUtc).ThenBy(g => g.Name),
            LibrarySort.RecentlyAdded => q.OrderByDescending(g => g.CreatedAtUtc).ThenBy(g => g.Name),
            LibrarySort.Playtime => q.OrderByDescending(g => g.TotalPlaytime).ThenBy(g => g.Name),
            _ => q.OrderBy(g => g.Name),
        };

        return await q.ToListAsync(ct);
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.CountAsync(ct);
    }

    public async Task AddAsync(Game game, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Games.Add(game);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Game game, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Games.Update(game);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Games.Where(g => g.Id == id).ExecuteDeleteAsync(ct);
    }
}
