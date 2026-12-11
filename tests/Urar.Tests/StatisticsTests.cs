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

    [Fact]
    public void Headline_numbers_add_up()
    {
        var games = new[] { G("A", 10), G("B", 5), G("C", 0) };
        var sessions = new[]
        {
            new SessionSlice(games[0].Id, Now.AddDays(-2), TimeSpan.FromHours(2)),
            new SessionSlice(games[0].Id, Now.AddDays(-20), TimeSpan.FromHours(3)),
            new SessionSlice(games[1].Id, Now.AddDays(-60), TimeSpan.FromHours(5)),
        };

        var s = StatisticsCalculator.Compute(games, sessions, Now);

        Assert.Equal(TimeSpan.FromHours(15), s.TotalPlaytime);
        Assert.Equal(TimeSpan.FromHours(2), s.ThisWeek);
        Assert.Equal(TimeSpan.FromHours(5), s.ThisMonth);
        Assert.Equal(2, s.GamesPlayed);
        Assert.Equal(3, s.GameCount);
        Assert.Equal(4, s.Launches);
    }

    [Fact]
    public void Top_games_genres_and_studios_are_ranked_by_hours()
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
        Assert.Equal("RPG", s.GenresByHours[0].Label);
        Assert.Equal(40, s.GenresByHours[0].Amount);
        Assert.Equal("Studio Y", s.StudiosByHours[0].Label);
        Assert.Equal(2, s.GenreMakeup.Single(r => r.Label == "RPG").Amount);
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
}
