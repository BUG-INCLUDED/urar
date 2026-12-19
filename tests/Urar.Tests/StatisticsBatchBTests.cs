using Urar.Application.Statistics;
using Urar.Data;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Tests;

public sealed class StatisticsDayBoundaryTests
{
    // 01:00 on 16 June in a zone three hours ahead of UTC, still 15 June in UTC.
    private static readonly DateTime Now = new(2026, 6, 15, 22, 0, 0, DateTimeKind.Utc);
    private static readonly TimeZoneInfo Plus3 = TimeZoneInfo.CreateCustomTimeZone("test+3", TimeSpan.FromHours(3), "test+3", "test+3");

    private static Game G() => new() { Name = "A", Genres = ["RPG"] };

    private static SessionSlice S(Game g, DateTime startUtc, double hours) => new(g.Id, startUtc, TimeSpan.FromHours(hours));

    [Fact]
    public void A_day_starts_at_local_midnight_not_UTC_midnight()
    {
        var g = G();
        SessionSlice[] sessions =
        [
            S(g, new DateTime(2026, 6, 9, 22, 0, 0, DateTimeKind.Utc), 1),   // 01:00 on 10 June locally: inside the week
            S(g, new DateTime(2026, 6, 9, 20, 0, 0, DateTimeKind.Utc), 2),   // 23:00 on 9 June locally: the week before
        ];

        var local = StatisticsCalculator.Compute([g], sessions, Now, StatsRange.Week, zone: Plus3);
        var utcDays = StatisticsCalculator.Compute([g], sessions, Now, StatsRange.Week);

        Assert.Equal(1, local.Playtime.TotalHours, 6);
        Assert.Equal(2, local.PlaytimeChange!.Previous, 6);
        Assert.Equal(3, utcDays.Playtime.TotalHours, 6);
    }

    [Fact]
    public void A_session_that_runs_past_midnight_counts_whole_on_the_day_it_started()
    {
        var g = G();
        // Starts 23:30 on 9 June locally and runs two hours, into the 10th.
        SessionSlice[] sessions = [S(g, new DateTime(2026, 6, 9, 20, 30, 0, DateTimeKind.Utc), 2)];

        var week = StatisticsCalculator.Compute([g], sessions, Now, StatsRange.Week, zone: Plus3);

        Assert.Equal(0, week.Playtime.TotalHours, 6);
        Assert.Equal(2, week.PlaytimeChange!.Previous, 6);
    }
}

public sealed class StatisticsScopeTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(StatsRange.Week)]
    [InlineData(StatsRange.Month)]
    [InlineData(StatsRange.Year)]
    [InlineData(StatsRange.All)]
    public void An_empty_library_gives_empty_numbers_without_comparisons(StatsRange range)
    {
        var s = StatisticsCalculator.Compute([], [], Now, range);

        Assert.Equal(TimeSpan.Zero, s.Playtime);
        Assert.Equal(0, s.GameCount);
        Assert.Equal(0, s.GamesPlayed);
        Assert.Equal(0, s.Launches);
        Assert.Empty(s.TopGames);
        Assert.Empty(s.GenreCompare ?? []);
        Assert.False(s.HasEarlierData && range != StatsRange.All);
        Assert.Null(s.PlaytimeChange);
        Assert.Equal(TimeSpan.Zero, s.AverageSession);
    }

    [Fact]
    public void Activity_of_games_that_are_all_hidden_still_counts_and_the_library_is_empty()
    {
        var hidden = new Game { Name = "H", IsHidden = true, TotalPlaytime = TimeSpan.FromHours(4), LaunchCount = 2, Genres = ["RPG"] };
        SessionSlice[] sessions = [new(hidden.Id, Now.AddDays(-1), TimeSpan.FromHours(4))];

        var week = StatisticsCalculator.Compute([hidden], sessions, Now, StatsRange.Week);

        Assert.Equal(4, week.Playtime.TotalHours, 6);
        Assert.Equal(1, week.GamesPlayed);
        Assert.Equal(1, week.Launches);
        Assert.Equal(0, week.GameCount);
        Assert.Empty(week.GenreMakeup);
        Assert.Single(week.GenresByHours);
    }

    [Fact]
    public void The_one_minute_threshold_is_exact()
    {
        var g = new Game { Name = "A" };
        SessionSlice[] sessions =
        [
            new(g.Id, Now.AddDays(-1), TimeSpan.FromSeconds(59)),
            new(g.Id, Now.AddDays(-1), TimeSpan.FromSeconds(60)),
        ];

        var week = StatisticsCalculator.Compute([g], sessions, Now, StatsRange.Week);

        Assert.Equal(1, week.Launches);
        Assert.Equal(1, week.RecordedSessions);
        Assert.Equal(TimeSpan.FromSeconds(60), week.Playtime);
    }
}

public sealed class StatisticsLoaderTests : IDisposable
{
    private readonly TestDbFactory _db = new();

    public void Dispose() => _db.Dispose();

    private sealed class FakeSessions(Func<int, Task<IReadOnlyList<SessionSlice>>> list) : ISessionStore
    {
        private int _calls;

        public int Calls => _calls;

        public Task<IReadOnlyList<SessionSlice>> ListAsync(CancellationToken ct = default) => list(Interlocked.Increment(ref _calls));

        public Task AddAsync(IReadOnlyList<PlaySession> sessions, CancellationToken ct = default) => Task.CompletedTask;
    }

    [Fact]
    public async Task Games_and_sessions_come_out_together()
    {
        var games = new GameRepository(_db);
        var game = new Game { Name = "A" };
        await games.AddAsync(game);
        var slice = new SessionSlice(game.Id, DateTime.UtcNow, TimeSpan.FromMinutes(5));
        var loader = new StatisticsLoader(games, new FakeSessions(_ => Task.FromResult<IReadOnlyList<SessionSlice>>([slice])));

        var data = await loader.LoadAsync();

        Assert.Equal(game.Id, Assert.Single(data!.Games).Id);
        Assert.Equal(slice, Assert.Single(data.Sessions));
    }

    [Fact]
    public async Task A_failed_second_read_publishes_nothing_and_the_next_load_works()
    {
        var games = new GameRepository(_db);
        await games.AddAsync(new Game { Name = "A" });
        var loader = new StatisticsLoader(games, new FakeSessions(call => call == 1
            ? Task.FromException<IReadOnlyList<SessionSlice>>(new IOException("disk"))
            : Task.FromResult<IReadOnlyList<SessionSlice>>([])));

        await Assert.ThrowsAsync<IOException>(() => loader.LoadAsync());
        var again = await loader.LoadAsync();

        Assert.NotNull(again);
        Assert.Single(again.Games);
    }

    [Fact]
    public async Task When_loads_overlap_only_the_newest_one_publishes()
    {
        var games = new GameRepository(_db);
        await games.AddAsync(new Game { Name = "A" });
        var gate = new TaskCompletionSource<IReadOnlyList<SessionSlice>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new FakeSessions(call => call == 1 ? gate.Task : Task.FromResult<IReadOnlyList<SessionSlice>>([]));
        var loader = new StatisticsLoader(games, fake);

        var slow = loader.LoadAsync();
        while (fake.Calls == 0)
        {
            await Task.Delay(10);
        }

        var fast = await loader.LoadAsync();
        gate.SetResult([]);

        Assert.NotNull(fast);
        Assert.Null(await slow);
    }
}
