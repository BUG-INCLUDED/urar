using Urar.Domain.Games;

namespace Urar.Application.Statistics;

/// <summary>One finished play session, as far as statistics care.</summary>
public sealed record SessionSlice(Guid GameId, DateTime StartedAtUtc, TimeSpan Duration);

public interface ISessionStore
{
    Task<IReadOnlyList<SessionSlice>> ListAsync(CancellationToken ct = default);

    /// <summary>Saves finished sessions, for sample games.</summary>
    Task AddAsync(IReadOnlyList<Urar.Domain.Sessions.PlaySession> sessions, CancellationToken ct = default);

    /// <summary>Saves the new end of a session that is still being timed (a game that restarted within a few seconds).</summary>
    Task UpdateAsync(Urar.Domain.Sessions.PlaySession session, CancellationToken ct = default) => Task.CompletedTask;

    /// <summary>Deletes every saved session of one game.</summary>
    Task RemoveForGameAsync(Guid gameId, CancellationToken ct = default) => Task.CompletedTask;
}

public enum StatsRange { Week, Month, Year, All }

/// <summary>A labelled amount. Fraction is relative to the largest in its list (for a bar), Share is its part of the whole.</summary>
public sealed record StatRow(string Label, double Amount, double Fraction, double Share = 0, Guid? GameId = null);

/// <summary>A number now and the same number for the period just before it.</summary>
public sealed record PeriodChange(double Current, double Previous)
{
    public double Difference => Current - Previous;
}

/// <summary>One column of the hours-over-time chart. ByGenre lines up with the chart's genre list.</summary>
public sealed record TimeBucket(string Label, string Title, double Hours, IReadOnlyList<double> ByGenre);

public sealed record LibraryStatistics(
    StatsRange Range,
    int GameCount,
    int GamesPlayed,
    int Launches,
    TimeSpan Playtime,
    PeriodChange? PlaytimeChange,
    PeriodChange? GamesPlayedChange,
    PeriodChange? LaunchesChange,
    IReadOnlyList<StatRow> TopGames,
    IReadOnlyList<StatRow> GenresByHours,
    IReadOnlyList<StatRow> StudiosByHours,
    IReadOnlyList<StatRow> GenreMakeup,
    IReadOnlyList<StatRow> StatusMakeup,
    IReadOnlyList<string> ChartGenres,
    IReadOnlyList<TimeBucket> Chart,
    IReadOnlyList<CompareRow>? GenreCompare = null,
    TimeSpan AverageSession = default,
    TimeSpan LongestSession = default,
    PeriodChange? AverageSessionChange = null,
    int RecordedSessions = 0,
    DateTime? FirstSessionUtc = null,
    int GamesWithoutHours = 0,
    bool HasEarlierData = true);

/// <summary>One genre in the comparison: hours now, share of all hours, and hours in the period before (null for all time).</summary>
public sealed record CompareRow(string Label, double Hours, double Fraction, double Share, double? PreviousHours);

/// <summary>
/// All statistics come from what URAR itself saw: the library and the sessions it recorded, plus the lifetime
/// playtime brought in from Steam. "All time" uses each game's total; a shorter range uses recorded sessions only,
/// because Steam's lifetime hours have no dates.
/// Two different questions are answered from the same list of games. What was played (hours, games played, launches,
/// genres and studios by hours, sessions, comparisons) is history: it counts every retained game, whether it is hidden,
/// removed, missing or uninstalled now. What the library holds (the number of games, the genre and status make-up)
/// describes the current collection: games that are neither hidden nor removed.
/// </summary>
public static class StatisticsCalculator
{
    public const string NoGenre = "No genre";
    public const string Other = "Other";
    public const string UnknownDeveloper = "Unknown developer";

    /// <summary>How many calendar days a range covers, today included. Zero for all time.</summary>
    public static int Days(StatsRange range) => range switch
    {
        StatsRange.Week => 7,
        StatsRange.Month => 30,
        StatsRange.Year => 365,
        _ => 0,
    };

    public static LibraryStatistics Compute(IReadOnlyList<Game> games, IReadOnlyList<SessionSlice> sessions, DateTime nowUtc, StatsRange range = StatsRange.All, int top = 6)
    {
        // Every session is saved, but only ones of a minute or more are shown and counted.
        // A session whose game no longer exists cannot be placed, so it is left out of every number alike.
        var byId = games.ToDictionary(g => g.Id);
        var current = games.Where(g => !g.IsRemoved && !g.IsHidden).ToList();
        sessions = sessions.Where(s => s.Duration >= Urar.Domain.Sessions.PlaySession.MinimumShown && byId.ContainsKey(s.GameId)).ToList();
        var days = Days(range);
        var windowed = days > 0;

        // The last 7 days are today and the six days before it, so the page has something to show from the first day.
        var start = nowUtc.Date.AddDays(-(days - 1));
        var previousStart = start.AddDays(-days);

        var inRange = windowed ? sessions.Where(s => s.StartedAtUtc >= start && s.StartedAtUtc <= nowUtc).ToList() : sessions.ToList();
        var before = windowed ? sessions.Where(s => s.StartedAtUtc >= previousStart && s.StartedAtUtc < start).ToList() : [];

        // Hours per game for this range.
        var hours = windowed
            ? inRange.GroupBy(s => s.GameId).Where(g => byId.ContainsKey(g.Key)).ToDictionary(g => byId[g.Key], g => g.Sum(s => s.Duration.TotalHours))
            : games.Where(g => g.TotalPlaytime > TimeSpan.Zero).ToDictionary(g => g, g => g.TotalPlaytime.TotalHours);
        var total = hours.Values.Sum();

        // A game Steam says was played in the range counts as played, even when URAR has no hours for it.
        var withoutHours = windowed ? games.Count(g => g.LastPlayedAtUtc >= start && !hours.ContainsKey(g)) : 0;
        var gamesPlayed = windowed ? hours.Count + withoutHours : games.Count(g => g.TotalPlaytime > TimeSpan.Zero || g.LaunchCount > 0);
        var launches = windowed ? inRange.Count : games.Sum(g => g.LaunchCount);

        // Without a recorded session before this range there is nothing to compare with, so no change is shown.
        var hasEarlier = !windowed || sessions.Any(s => s.StartedAtUtc < start);

        PeriodChange? playtimeChange = null, gamesChange = null, launchChange = null;
        if (windowed && hasEarlier)
        {
            playtimeChange = new PeriodChange(total, before.Sum(s => s.Duration.TotalHours));
            gamesChange = withoutHours == 0 ? new PeriodChange(gamesPlayed, before.Select(s => s.GameId).Distinct().Count()) : null;
            launchChange = new PeriodChange(launches, before.Count);
        }

        var genreHours = hours.SelectMany(h => GenresOf(h.Key).Select(g => (g, h.Value / GenresOf(h.Key).Count)));
        var studioHours = hours.Select(h => (string.IsNullOrWhiteSpace(h.Key.Developer) ? UnknownDeveloper : h.Key.Developer!, h.Value));

        var statusRows = current
            .GroupBy(g => StatusRules.Of(g, nowUtc))
            .Select(x => (Label: x.Key switch
            {
                EffectiveStatus.Finished => "Finished",
                EffectiveStatus.Playing => "Playing",
                EffectiveStatus.Abandoned => "Abandoned",
                _ => "Not played lately",
            }, Count: (double)x.Count()))
            .ToList();
        var genreCounts = current.SelectMany(g => g.Genres.Distinct()).Select(x => (x, 1.0));

        var (chartGenres, chart) = BuildChart(sessions, byId, nowUtc, range);

        // Compare genres: hours per genre now and, for a dated range, in the period before.
        var genreNow = genreHours.GroupBy(x => x.Item1, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.Sum(y => y.Item2), StringComparer.OrdinalIgnoreCase);
        var genreBefore = before
            .Where(s => byId.ContainsKey(s.GameId))
            .SelectMany(s =>
            {
                var genres = GenresOf(byId[s.GameId]);
                return genres.Select(g => (g, s.Duration.TotalHours / genres.Count));
            })
            .GroupBy(x => x.g, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.Sum(y => y.Item2), StringComparer.OrdinalIgnoreCase);
        var mostGenreHours = genreNow.Count == 0 ? 0 : genreNow.Values.Max();
        var compare = genreNow
            .OrderByDescending(x => x.Value)
            .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(x => new CompareRow(
                x.Key,
                x.Value,
                mostGenreHours > 0 ? x.Value / mostGenreHours : 0,
                total > 0 ? x.Value / total : 0,
                windowed && hasEarlier ? genreBefore.GetValueOrDefault(x.Key) : (double?)null))
            .ToList();

        // Sessions URAR recorded, for the session tiles and the honest "how much data is this" note.
        var shown = windowed ? inRange : sessions.ToList();
        var average = shown.Count == 0 ? TimeSpan.Zero : TimeSpan.FromTicks((long)shown.Average(s => s.Duration.Ticks));
        var longest = shown.Count == 0 ? TimeSpan.Zero : shown.Max(s => s.Duration);
        PeriodChange? averageChange = null;
        if (windowed && hasEarlier && shown.Count > 0 && before.Count > 0)
        {
            averageChange = new PeriodChange(average.TotalHours, TimeSpan.FromTicks((long)before.Average(s => s.Duration.Ticks)).TotalHours);
        }

        return new LibraryStatistics(
            range,
            current.Count,
            gamesPlayed,
            launches,
            TimeSpan.FromHours(total),
            playtimeChange,
            gamesChange,
            launchChange,
            GameRows(hours, top, total),
            Rows(genreHours, top, total),
            Rows(studioHours, top, total),
            Rows(genreCounts, top + 2, current.Count),
            Rows(statusRows, 5, statusRows.Sum(r => r.Count)),
            chartGenres,
            chart,
            compare,
            average,
            longest,
            averageChange,
            sessions.Count,
            sessions.Count == 0 ? null : sessions.Min(s => s.StartedAtUtc),
            withoutHours,
            hasEarlier);
    }

    private static List<string> GenresOf(Game game)
    {
        var genres = game.Genres.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return genres.Count == 0 ? [NoGenre] : genres;
    }

    /// <summary>Columns over time: days for a week or month, months for a year or everything. Each column is split by the biggest genres.</summary>
    private static (IReadOnlyList<string> Genres, IReadOnlyList<TimeBucket> Buckets) BuildChart(
        IReadOnlyList<SessionSlice> sessions, IReadOnlyDictionary<Guid, Game> byId, DateTime now, StatsRange range)
    {
        var spans = Spans(sessions, now, range);
        if (spans.Count == 0)
        {
            return (Array.Empty<string>(), Array.Empty<TimeBucket>());
        }

        var from = spans[0].Start;
        var used = sessions.Where(s => s.StartedAtUtc >= from && s.StartedAtUtc < spans[^1].End && byId.ContainsKey(s.GameId)).ToList();

        var perGenre = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in used)
        {
            var genres = GenresOf(byId[s.GameId]);
            foreach (var g in genres)
            {
                perGenre[g] = perGenre.GetValueOrDefault(g) + s.Duration.TotalHours / genres.Count;
            }
        }

        var top = perGenre.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.OrdinalIgnoreCase).Take(4).Select(p => p.Key).ToList();
        var hasOther = perGenre.Count > top.Count;
        var legend = hasOther ? top.Append(Other).ToList() : top;

        var buckets = new List<TimeBucket>();
        foreach (var (start, end, label, title) in spans)
        {
            var cells = new double[legend.Count];
            foreach (var s in used.Where(s => s.StartedAtUtc >= start && s.StartedAtUtc < end))
            {
                var genres = GenresOf(byId[s.GameId]);
                foreach (var g in genres)
                {
                    var i = top.FindIndex(t => string.Equals(t, g, StringComparison.OrdinalIgnoreCase));
                    cells[i >= 0 ? i : legend.Count - 1] += s.Duration.TotalHours / genres.Count;
                }
            }

            buckets.Add(new TimeBucket(label, title, cells.Sum(), cells));
        }

        return (legend, buckets);
    }

    private static List<(DateTime Start, DateTime End, string Label, string Title)> Spans(IReadOnlyList<SessionSlice> sessions, DateTime now, StatsRange range)
    {
        var spans = new List<(DateTime, DateTime, string, string)>();
        var today = now.Date;
        switch (range)
        {
            case StatsRange.Week:
            case StatsRange.Month:
                var days = range == StatsRange.Week ? 7 : 30;
                for (var i = days - 1; i >= 0; i--)
                {
                    var d = today.AddDays(-i);
                    var label = range == StatsRange.Week ? d.ToString("ddd") : (i % 5 == 0 || i == days - 1 ? d.Day.ToString() : string.Empty);
                    spans.Add((d, d.AddDays(1), label, d.ToString("ddd d MMM")));
                }

                break;
            default:
                if (range == StatsRange.All && sessions.Count == 0)
                {
                    break;
                }

                var thisMonth = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var earliest = range == StatsRange.All ? sessions.Min(s => s.StartedAtUtc) : thisMonth;
                var earliestMonth = new DateTime(earliest.Year, earliest.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var windowStart = thisMonth.AddMonths(range == StatsRange.Year ? -11 : -23);
                var first = range == StatsRange.Year || earliestMonth < windowStart ? windowStart : earliestMonth;
                for (var m = first; m <= thisMonth; m = m.AddMonths(1))
                {
                    spans.Add((m, m.AddMonths(1), m.ToString("MMM"), m.ToString("MMMM yyyy")));
                }

                break;
        }

        return spans;
    }

    /// <summary>The games with the most hours, one row per game, so two games with the same name stay two rows.</summary>
    private static IReadOnlyList<StatRow> GameRows(IReadOnlyDictionary<Game, double> hours, int take, double whole)
    {
        var top = hours
            .OrderByDescending(h => h.Value)
            .ThenBy(h => h.Key.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(h => h.Key.Id)
            .Take(take)
            .ToList();
        var max = top.Count == 0 ? 1 : top[0].Value;
        return top.Select(h => new StatRow(h.Key.Name, h.Value, max <= 0 ? 0 : h.Value / max, whole <= 0 ? 0 : h.Value / whole, h.Key.Id)).ToList();
    }

    /// <summary>Adds up amounts per label, keeps the biggest, and scales each against the largest. Share is each one's part of the whole.</summary>
    private static IReadOnlyList<StatRow> Rows(IEnumerable<(string Label, double Amount)> items, int take, double whole)
    {
        var grouped = items
            .GroupBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Label: g.First().Label, Amount: g.Sum(i => i.Amount)))
            .OrderByDescending(i => i.Amount)
            .ThenBy(i => i.Label, StringComparer.OrdinalIgnoreCase)
            .Take(take)
            .ToList();
        var max = grouped.Count == 0 ? 1 : grouped[0].Amount;
        return grouped.Select(i => new StatRow(i.Label, i.Amount, max <= 0 ? 0 : i.Amount / max, whole <= 0 ? 0 : i.Amount / whole)).ToList();
    }
}
