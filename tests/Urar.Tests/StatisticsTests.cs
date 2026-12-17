using Urar.Application.Statistics;
using Urar.Domain.Games;

namespace Urar.Tests;

public class StatisticsTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static Game G(string name, double hours, string? dev = null, params string[] genres) => new()
    {
        Name = name,
        Developer = dev,
        Genres = [.. genres],
        TotalPlaytime = TimeSpan.FromHours(hours),
        LaunchCount = hours > 0 ? 2 : 0,
        LastPlayedAtUtc = hours > 0 ? Now.AddDays(-1) : null,
    };

    private static SessionSlice S(Game g, int daysAgo, double hours) => new(g.Id, Now.AddDays(-daysAgo), TimeSpan.FromHours(hours));

    [Fact]
    public void All_time_uses_each_games_total()
    {
        var games = new[] { G("A", 10), G("B", 5), G("C", 0) };

        var s = StatisticsCalculator.Compute(games, [], Now);

        Assert.Equal(TimeSpan.FromHours(15), s.Playtime);
        Assert.Equal(2, s.GamesPlayed);
        Assert.Equal(3, s.GameCount);
        Assert.Equal(4, s.Launches);
        Assert.Null(s.PlaytimeChange);
    }

    [Fact]
    public void A_range_counts_only_its_sessions_and_compares_with_the_period_before()
    {
        var a = G("A", 100);
        var b = G("B", 100);
        var sessions = new[]
        {
            S(a, 2, 2), S(a, 3, 1),      // this week: 3 h, 2 launches, 1 game
            S(b, 4, 4),                  // this week: B too
            S(a, 9, 1.5),                // the week before
        };

        var s = StatisticsCalculator.Compute([a, b], sessions, Now, StatsRange.Week);

        Assert.Equal(TimeSpan.FromHours(7), s.Playtime);
        Assert.Equal(2, s.GamesPlayed);
        Assert.Equal(3, s.Launches);
        Assert.Equal(1.5, s.PlaytimeChange!.Previous);
        Assert.Equal(5.5, s.PlaytimeChange.Difference);
        Assert.Equal(1, s.GamesPlayedChange!.Previous);
        Assert.Equal(1, s.LaunchesChange!.Previous);
    }

    [Fact]
    public void A_week_is_today_and_the_six_days_before_and_counts_games_steam_says_were_played()
    {
        var a = G("A", 50);
        var steamOnly = G("Steam only", 50);
        steamOnly.LastPlayedAtUtc = Now.AddDays(-2);
        var sessions = new[]
        {
            new SessionSlice(a.Id, Now.Date.AddDays(-6).AddHours(1), TimeSpan.FromHours(1)),
            new SessionSlice(a.Id, Now.Date.AddDays(-7).AddHours(23), TimeSpan.FromHours(5)),
        };

        var s = StatisticsCalculator.Compute([a, steamOnly], sessions, Now, StatsRange.Week);

        Assert.Equal(TimeSpan.FromHours(1), s.Playtime);
        Assert.Equal(2, s.GamesPlayed);
        Assert.Null(s.GamesPlayedChange);
    }

    [Fact]
    public void Top_games_genres_and_studios_are_ranked_by_hours_with_shares()
    {
        var games = new[]
        {
            G("A", 10, "Studio X", "RPG", "Action"),
            G("B", 30, "Studio Y", "RPG"),
            G("C", 0, "Studio X", "Puzzle"),
        };

        var s = StatisticsCalculator.Compute(games, [], Now);

        Assert.Equal(["B", "A"], s.TopGames.Select(r => r.Label));
        Assert.Equal(1.0, s.TopGames[0].Fraction);
        Assert.Equal(0.75, s.TopGames[0].Share);
        Assert.Equal("RPG", s.GenresByHours[0].Label);
        Assert.Equal(35, s.GenresByHours[0].Amount);
        Assert.Equal(40, s.GenresByHours.Sum(r => r.Amount));
        Assert.Equal("Studio Y", s.StudiosByHours[0].Label);
        Assert.Equal(2, s.GenreMakeup.Single(r => r.Label == "RPG").Amount);
    }

    [Fact]
    public void Games_without_a_genre_are_counted_as_no_genre()
    {
        var s = StatisticsCalculator.Compute([G("A", 4)], [], Now);
        Assert.Equal(StatisticsCalculator.NoGenre, s.GenresByHours[0].Label);
    }

    [Fact]
    public void Status_makeup_counts_each_status()
    {
        var finished = G("F", 5);
        finished.Status = PlayStatus.Completed;
        var s = StatisticsCalculator.Compute([finished, G("P", 1), G("N", 0)], [], Now);

        Assert.Equal(1, s.StatusMakeup.Single(r => r.Label == "Finished").Amount);
        Assert.Equal(1, s.StatusMakeup.Single(r => r.Label == "Playing").Amount);
        Assert.Equal(1, s.StatusMakeup.Single(r => r.Label == "Not played lately").Amount);
    }

    [Fact]
    public void The_chart_has_a_column_per_day_split_by_the_biggest_genres()
    {
        var rpg = G("R", 10, null, "RPG");
        var puzzle = G("P", 10, null, "Puzzle");
        var sessions = new[] { S(rpg, 0, 2), S(puzzle, 0, 1), S(rpg, 2, 3) };

        var s = StatisticsCalculator.Compute([rpg, puzzle], sessions, Now, StatsRange.Week);

        Assert.Equal(7, s.Chart.Count);
        Assert.Equal(["RPG", "Puzzle"], s.ChartGenres);
        Assert.Equal(3, s.Chart[^1].Hours);
        Assert.Equal([2, 1], s.Chart[^1].ByGenre);
        Assert.Equal(3, s.Chart[^3].Hours);
        Assert.Equal(0, s.Chart[0].Hours);
    }

    [Fact]
    public void A_year_is_twelve_months_and_all_time_starts_at_the_first_session()
    {
        var g = G("A", 10, null, "RPG");
        var sessions = new[] { S(g, 70, 2) };

        Assert.Equal(12, StatisticsCalculator.Compute([g], sessions, Now, StatsRange.Year).Chart.Count);

        var all = StatisticsCalculator.Compute([g], sessions, Now, StatsRange.All);
        Assert.Equal(4, all.Chart.Count);
        Assert.Equal(2, all.Chart[0].Hours);
        Assert.Empty(StatisticsCalculator.Compute([g], [], Now, StatsRange.All).Chart);
    }

    [Fact]
    public void No_comparison_is_made_when_nothing_was_recorded_before_the_range()
    {
        var a = G("A", 100, null, "Action");
        var steamOnly = G("Steam only", 50);
        steamOnly.LastPlayedAtUtc = Now.AddDays(-2);
        var sessions = new[] { S(a, 2, 2), S(a, 3, 1) };

        var s = StatisticsCalculator.Compute([a, steamOnly], sessions, Now, StatsRange.Week);

        Assert.False(s.HasEarlierData);
        Assert.Null(s.PlaytimeChange);
        Assert.Null(s.LaunchesChange);
        Assert.Null(s.AverageSessionChange);
        Assert.All(s.GenreCompare!, r => Assert.Null(r.PreviousHours));
        Assert.Equal(1, s.GamesWithoutHours);
    }

    [Fact]
    public void Compare_genres_shows_hours_share_and_the_period_before()
    {
        var a = G("A", 100, null, "Action");
        var b = G("B", 100, null, "Puzzle");
        var sessions = new[]
        {
            S(a, 2, 3), S(a, 3, 1),   // Action: 4 h this week
            S(b, 4, 4),               // Puzzle: 4 h this week
            S(a, 9, 1),               // Action: 1 h the week before
        };

        var s = StatisticsCalculator.Compute([a, b], sessions, Now, StatsRange.Week);

        var action = s.GenreCompare!.Single(r => r.Label == "Action");
        var puzzle = s.GenreCompare!.Single(r => r.Label == "Puzzle");
        Assert.Equal(4, action.Hours, 3);
        Assert.Equal(0.5, action.Share, 3);
        Assert.Equal(1, action.PreviousHours!.Value, 3);
        Assert.Equal(0, puzzle.PreviousHours!.Value, 3);
        Assert.Equal(1, action.Fraction, 3);
    }

    [Fact]
    public void Compare_genres_has_no_previous_period_for_all_time()
    {
        var s = StatisticsCalculator.Compute([G("A", 10, null, "Action")], [], Now);

        Assert.All(s.GenreCompare!, r => Assert.Null(r.PreviousHours));
        Assert.Equal("Action", s.GenreCompare![0].Label);
    }

    [Fact]
    public void A_game_with_two_genres_splits_its_hours_between_them()
    {
        var s = StatisticsCalculator.Compute([G("A", 10, null, "Action", "Puzzle")], [], Now);

        Assert.All(s.GenreCompare!, r => Assert.Equal(5, r.Hours, 3));
    }

    [Fact]
    public void Session_tiles_show_average_and_longest_and_the_data_note_counts_what_was_recorded()
    {
        var a = G("A", 100);
        var sessions = new[] { S(a, 1, 1), S(a, 2, 3), S(a, 40, 2) };

        var week = StatisticsCalculator.Compute([a], sessions, Now, StatsRange.Week);
        var all = StatisticsCalculator.Compute([a], sessions, Now);

        Assert.Equal(TimeSpan.FromHours(2), week.AverageSession);
        Assert.Equal(TimeSpan.FromHours(3), week.LongestSession);
        Assert.Equal(3, week.RecordedSessions);
        Assert.Equal(Now.AddDays(-40), week.FirstSessionUtc);
        Assert.Equal(TimeSpan.FromHours(2), all.AverageSession);
    }
}
