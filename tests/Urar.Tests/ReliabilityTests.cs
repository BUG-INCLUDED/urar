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
    public async Task A_launch_under_a_minute_counts_as_a_launch_but_adds_no_time_and_a_minute_counts_as_play()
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
        Assert.Equal(1, afterShort.LaunchCount);
        Assert.Empty(await sessions.ListAsync());

        await launcher.RecordSessionAsync(game.Id, start, start.AddSeconds(60));
        var afterLong = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromMinutes(1), afterLong.TotalPlaytime);
        Assert.Equal(2, afterLong.LaunchCount);
        Assert.Single(await sessions.ListAsync());
    }
}
