using Urar.Domain.Games;

namespace Urar.Application.Statistics;

/// <summary>One finished play session, as far as statistics care.</summary>
public sealed record SessionSlice(Guid GameId, DateTime StartedAtUtc, TimeSpan Duration);

public interface ISessionStore
{
    Task<IReadOnlyList<SessionSlice>> ListAsync(CancellationToken ct = default);
}

/// <summary>A labelled amount. Fraction is the amount relative to the largest in its list, for drawing a bar.</summary>
public sealed record StatRow(string Label, double Amount, double Fraction);

public sealed record LibraryStatistics(
    int GameCount,
    int GamesPlayed,
    int Launches,
    TimeSpan TotalPlaytime,
    TimeSpan ThisWeek,
    TimeSpan ThisMonth,
    IReadOnlyList<StatRow> TopGames,
    IReadOnlyList<StatRow> GenresByHours,
    IReadOnlyList<StatRow> StudiosByHours,
    IReadOnlyList<StatRow> GenreMakeup,
    IReadOnlyList<StatRow> StatusMakeup);

/// <summary>All statistics come from what URAR itself saw: the library and the sessions it recorded. Nothing is fetched.</summary>
public static class StatisticsCalculator
{
    public static LibraryStatistics Compute(IReadOnlyList<Game> games, IReadOnlyList<SessionSlice> sessions, DateTime nowUtc, int top = 6)
    {
        var played = games.Where(g => g.TotalPlaytime > TimeSpan.Zero || g.LaunchCount > 0).ToList();
        var weekAgo = nowUtc.AddDays(-7);
        var monthAgo = nowUtc.AddDays(-30);

        var week = Sum(sessions.Where(s => s.StartedAtUtc >= weekAgo));
        var month = Sum(sessions.Where(s => s.StartedAtUtc >= monthAgo));

        var topGames = Rows(games.Where(g => g.TotalPlaytime > TimeSpan.Zero).Select(g => (g.Name, g.TotalPlaytime.TotalHours)), top);

        var genreHours = games
            .Where(g => g.TotalPlaytime > TimeSpan.Zero)
            .SelectMany(g => g.Genres.Distinct().Select(x => (x, g.TotalPlaytime.TotalHours)));
        var studioHours = games
            .Where(g => g.TotalPlaytime > TimeSpan.Zero && !string.IsNullOrWhiteSpace(g.Developer))
            .Select(g => (g.Developer!, g.TotalPlaytime.TotalHours));
        var genreCount = games.SelectMany(g => g.Genres.Distinct()).Select(x => (x, 1.0));

        var status = games
            .GroupBy(g => StatusRules.Of(g, nowUtc))
            .Select(x => (Label: x.Key switch
            {
                EffectiveStatus.Finished => "Finished",
                EffectiveStatus.Playing => "Playing",
                EffectiveStatus.Abandoned => "Abandoned",
                _ => "Not played lately",
            }, Count: (double)x.Count()));

        return new LibraryStatistics(
            games.Count,
            played.Count,
            games.Sum(g => g.LaunchCount),
            TimeSpan.FromTicks(games.Sum(g => g.TotalPlaytime.Ticks)),
            week,
            month,
            topGames,
            Rows(genreHours, top),
            Rows(studioHours, top),
            Rows(genreCount, top + 2),
            Rows(status, 5));
    }

    private static TimeSpan Sum(IEnumerable<SessionSlice> sessions) => TimeSpan.FromTicks(sessions.Sum(s => s.Duration.Ticks));

    /// <summary>Adds up amounts per label, keeps the biggest, and scales each against the largest.</summary>
    private static IReadOnlyList<StatRow> Rows(IEnumerable<(string Label, double Amount)> items, int take)
    {
        var grouped = items
            .GroupBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Label: g.First().Label, Amount: g.Sum(i => i.Amount)))
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Take(take)
            .ToList();
        var max = grouped.Count == 0 ? 1 : grouped[0].Amount;
        return grouped.Select(i => new StatRow(i.Label, i.Amount, max <= 0 ? 0 : i.Amount / max)).ToList();
    }
}
