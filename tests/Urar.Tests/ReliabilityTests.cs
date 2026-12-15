using Microsoft.Data.Sqlite;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class ReliabilityTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    [Theory]
    [InlineData("GET https://api.steampowered.com/x?key=ABCDEF1234567890&steamid=1", "ABCDEF1234567890")]
    [InlineData("{\"client_secret\":\"s3cr3tvalue\",\"x\":1}", "s3cr3tvalue")]
    [InlineData("client_id=myclientid&grant_type=client_credentials", "myclientid")]
    [InlineData("Authorization: Bearer abc.def-123", "abc.def-123")]
    [InlineData("api_key: topsecret", "topsecret")]
    public void Keys_secrets_and_tokens_never_reach_the_log(string text, string secret)
    {
        var clean = LogRedactor.Redact(text);

        Assert.DoesNotContain(secret, clean);
        Assert.Contains(LogRedactor.Hidden, clean);
    }

    [Fact]
    public void Ordinary_text_is_left_alone()
    {
        const string text = "GET https://store.steampowered.com/api/appdetails answered 429 for monkey and Hades";

        Assert.Equal(text, LogRedactor.Redact(text));
    }

    [Fact]
    public void The_log_file_is_written_and_has_no_secrets()
    {
        var logs = System.IO.Path.Combine(_dir.Path, "logs");
        AppLog.Initialize(logs);
        AppLog.Warn("call failed ?key=SUPERSECRETKEY", new InvalidOperationException("client_secret=HIDEME"));
        AppLog.Shutdown();

        var text = string.Concat(Directory.GetFiles(logs, "urar-*.log").Select(File.ReadAllText));
        Assert.Contains("call failed", text);
        Assert.DoesNotContain("SUPERSECRETKEY", text);
        Assert.DoesNotContain("HIDEME", text);
    }

    [Fact]
    public void An_atomic_write_replaces_the_file_and_leaves_no_temporary_one()
    {
        var path = System.IO.Path.Combine(_dir.Path, "sub", "state.json");

        AtomicFile.WriteAllText(path, "one");
        AtomicFile.WriteAllText(path, "two");

        Assert.Equal("two", File.ReadAllText(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Web_requests_say_who_they_are()
    {
        using var client = Network.CreateClient();

        Assert.StartsWith("URAR/", Network.UserAgent);
        Assert.Contains("URAR/", client.DefaultRequestHeaders.UserAgent.ToString());
        Assert.Equal(Network.DefaultTimeout, client.Timeout);
    }

    [Fact]
    public async Task A_healthy_library_opens()
    {
        var factory = UrarDatabase.CreateFactory(System.IO.Path.Combine(_dir.Path, "library.db"));
        await UrarDatabase.InitializeAsync(factory);
        await UrarDatabase.InitializeAsync(factory);

        Assert.Equal(SchemaMigrations.Latest, await UrarDatabase.GetVersionAsync(factory));
    }

    [Fact]
    public async Task A_file_that_is_not_a_database_is_refused_and_left_alone()
    {
        var path = System.IO.Path.Combine(_dir.Path, "library.db");
        var junk = new string('x', 4096);
        File.WriteAllText(path, junk);
        var factory = UrarDatabase.CreateFactory(path);

        await Assert.ThrowsAsync<DatabaseDamagedException>(() => UrarDatabase.InitializeAsync(factory));

        SqliteConnection.ClearAllPools();
        Assert.Equal(junk, File.ReadAllText(path));
    }

    [Fact]
    public async Task A_session_under_a_minute_is_saved_but_not_counted_and_a_minute_counts()
    {
        using var db = new TestDbFactory();
        var games = new GameRepository(db);
        var sessions = new SessionStore(db);
        var launcher = new GameLauncher(games, sessions);
        var game = new Game { Name = "Quick" };
        await games.AddAsync(game);
        var start = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);

        await launcher.RecordSessionAsync(game.Id, start, start.AddSeconds(59));
        var afterShort = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.Zero, afterShort.TotalPlaytime);
        Assert.Equal(0, afterShort.LaunchCount);
        Assert.Null(afterShort.LastPlayedAtUtc);
        Assert.Single(await sessions.ListAsync());

        await launcher.RecordSessionAsync(game.Id, start.AddHours(1), start.AddHours(1).AddSeconds(60));
        var afterLong = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromMinutes(1), afterLong.TotalPlaytime);
        Assert.Equal(1, afterLong.LaunchCount);
        Assert.Equal(2, (await sessions.ListAsync()).Count);
    }

    [Fact]
    public async Task A_game_that_restarts_extends_the_same_session()
    {
        using var db = new TestDbFactory();
        var games = new GameRepository(db);
        var sessions = new SessionStore(db);
        var launcher = new GameLauncher(games, sessions);
        var game = new Game { Name = "Restarts" };
        await games.AddAsync(game);
        var start = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);

        var saved = await launcher.SaveSessionAsync(game.Id, null, start, start.AddSeconds(30));
        Assert.Equal(TimeSpan.Zero, (await games.GetAsync(game.Id))!.TotalPlaytime);

        saved = await launcher.SaveSessionAsync(game.Id, saved, start, start.AddSeconds(90));
        var mid = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromSeconds(90), mid.TotalPlaytime);
        Assert.Equal(1, mid.LaunchCount);

        await launcher.SaveSessionAsync(game.Id, saved, start, start.AddMinutes(10));
        var end = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromMinutes(10), end.TotalPlaytime);
        Assert.Equal(1, end.LaunchCount);
        Assert.Equal(start.AddMinutes(10), end.LastPlayedAtUtc);
        Assert.Equal(TimeSpan.FromMinutes(10), Assert.Single(await sessions.ListAsync()).Duration);
    }

    [Fact]
    public void Statistics_ignore_sessions_under_a_minute()
    {
        var game = new Game { Name = "A", TotalPlaytime = TimeSpan.FromHours(1) };
        var now = new DateTime(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);
        var slices = new[]
        {
            new Urar.Application.Statistics.SessionSlice(game.Id, now.AddDays(-1), TimeSpan.FromSeconds(30)),
            new Urar.Application.Statistics.SessionSlice(game.Id, now.AddDays(-1), TimeSpan.FromHours(1)),
        };

        var stats = Urar.Application.Statistics.StatisticsCalculator.Compute([game], slices, now, Urar.Application.Statistics.StatsRange.Week);

        Assert.Equal(1, stats.Launches);
    }

    [Fact]
    public async Task Library_filters_follow_the_30_and_90_day_rules_with_no_minimum_play_time()
    {
        using var db = new TestDbFactory();
        var games = new GameRepository(db);
        var now = DateTime.UtcNow;
        await games.AddAsync(new Game { Name = "Recent", LastPlayedAtUtc = now.AddDays(-5), TotalPlaytime = TimeSpan.FromMinutes(1), LaunchCount = 1 });
        await games.AddAsync(new Game { Name = "Old", LastPlayedAtUtc = now.AddDays(-120), TotalPlaytime = TimeSpan.FromMinutes(2), LaunchCount = 1 });
        await games.AddAsync(new Game { Name = "Never" });

        var playing = await games.ListAsync(new Urar.Application.Games.GameQuery(Filter: Urar.Application.Games.LibraryFilter.Playing));
        var abandoned = await games.ListAsync(new Urar.Application.Games.GameQuery(Filter: Urar.Application.Games.LibraryFilter.Abandoned));
        var backlog = await games.ListAsync(new Urar.Application.Games.GameQuery(Filter: Urar.Application.Games.LibraryFilter.Backlog));
        var counts = await games.GetCountsAsync();

        Assert.Equal(["Recent"], playing.Select(g => g.Name).ToArray());
        Assert.Equal(["Old"], abandoned.Select(g => g.Name).ToArray());
        Assert.Equal(["Never"], backlog.Select(g => g.Name).ToArray());
        Assert.Equal(1, counts.Playing);
        Assert.Equal(1, counts.Abandoned);
        Assert.Equal(1, counts.Backlog);
    }
}
