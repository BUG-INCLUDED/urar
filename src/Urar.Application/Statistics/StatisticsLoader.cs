using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Application.Statistics;

/// <summary>The games and sessions Statistics works from, read together.</summary>
public sealed record StatisticsSource(IReadOnlyList<Game> Games, IReadOnlyList<SessionSlice> Sessions);

/// <summary>
/// Reads what Statistics needs in one piece. The games and the sessions are published together or not at all, and
/// when two loads overlap only the newest one publishes, so an older, slower read can never replace newer numbers.
/// </summary>
public sealed class StatisticsLoader(IGameRepository games, ISessionStore sessions)
{
    private int _latest;

    /// <summary>The data, or null when a newer load started meanwhile (that one publishes instead). A failed read throws.</summary>
    public async Task<StatisticsSource?> LoadAsync(CancellationToken ct = default)
    {
        var mine = Interlocked.Increment(ref _latest);
        var loadedGames = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        var loadedSessions = await sessions.ListAsync(ct);
        return mine == Volatile.Read(ref _latest) ? new StatisticsSource(loadedGames, loadedSessions) : null;
    }
}
