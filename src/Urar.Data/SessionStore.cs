using Microsoft.EntityFrameworkCore;
using Urar.Application.Statistics;

namespace Urar.Data;

public sealed class SessionStore(IDbContextFactory<UrarDbContext> factory) : ISessionStore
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
}
