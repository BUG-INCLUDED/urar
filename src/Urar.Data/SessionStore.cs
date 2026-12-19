using Microsoft.EntityFrameworkCore;
using Urar.Application.Statistics;

namespace Urar.Data;

public sealed class SessionStore(IDbContextFactory<UrarDbContext> factory) : ISessionStore, IPlaytimeWriter
{
    public async Task<IReadOnlyList<SessionSlice>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var sessions = await db.PlaySessions.AsNoTracking().ToListAsync(ct);
        return sessions.Select(s => new SessionSlice(s.GameId, s.StartedAtUtc, s.Duration)).ToList();
    }

    public async Task RemoveForGameAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.PlaySessions.Where(s => s.GameId == gameId).ExecuteDeleteAsync(ct);
    }

    public async Task UpdateAsync(Urar.Domain.Sessions.PlaySession session, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.PlaySessions.Update(session);
        await db.SaveChangesAsync(ct);
    }

    public async Task AddAsync(IReadOnlyList<Urar.Domain.Sessions.PlaySession> sessions, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.PlaySessions.AddRange(sessions);
        await db.SaveChangesAsync(ct);
    }

    public async Task SaveSessionAsync(
        Urar.Domain.Sessions.PlaySession session, bool isNew, TimeSpan playtimeChange, bool countsAsLaunch, DateTime? lastPlayedUtc, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var game = await db.Games.FirstOrDefaultAsync(g => g.Id == session.GameId, ct);
        if (game is null)
        {
            return;
        }

        // The game is read fresh, so only its play time columns change and everything else stays as it is now.
        game.TotalPlaytime += playtimeChange;
        if (game.TotalPlaytime < TimeSpan.Zero)
        {
            game.TotalPlaytime = TimeSpan.Zero;
        }

        if (countsAsLaunch)
        {
            game.LaunchCount++;
        }

        if (lastPlayedUtc is { } last && (game.LastPlayedAtUtc is null || last > game.LastPlayedAtUtc))
        {
            game.LastPlayedAtUtc = last;
        }

        // A session that was deleted meanwhile (play time was reset while the game ran) is saved again as a new one.
        var exists = !isNew && await db.PlaySessions.AnyAsync(s => s.Id == session.Id, ct);
        if (exists)
        {
            db.PlaySessions.Update(session);
        }
        else
        {
            db.PlaySessions.Add(session);
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task ResetAsync(Guid gameId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var game = await db.Games.FirstOrDefaultAsync(g => g.Id == gameId, ct);
        if (game is null)
        {
            return;
        }

        game.ResetPlaytime();
        await db.SaveChangesAsync(ct);
        await db.PlaySessions.Where(s => s.GameId == gameId).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task ResetAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        foreach (var game in await db.Games.ToListAsync(ct))
        {
            game.ResetPlaytime();
        }

        await db.SaveChangesAsync(ct);
        await db.PlaySessions.ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
    }
}
