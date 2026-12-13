using Urar.Application.Games;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class GameLauncherTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _games;
    private readonly GameLauncher _launcher;
    private readonly SessionStore _sessions;

    public GameLauncherTests()
    {
        _games = new GameRepository(_db);
        _launcher = new GameLauncher(_games, new SessionStore(_db));
        _sessions = new SessionStore(_db);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_missing_executable_does_not_start_and_explains_why()
    {
        var result = await _launcher.LaunchAsync(new Game { Name = "Ghost", ExecutablePath = @"Z:\nowhere\ghost.exe" });

        Assert.False(result.Started);
        Assert.NotNull(result.Error);
        Assert.Null(result.Finished);
    }

    [Fact]
    public async Task A_game_without_an_executable_does_not_start()
    {
        var result = await _launcher.LaunchAsync(new Game { Name = "Nothing" });

        Assert.False(result.Started);
    }

    [Fact]
    public async Task Recording_a_session_adds_playtime_launch_count_and_last_played()
    {
        var game = new Game { Name = "Played" };
        await _games.AddAsync(game);
        var start = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);

        await _launcher.RecordSessionAsync(game.Id, start, start.AddMinutes(90));
        await _launcher.RecordSessionAsync(game.Id, start.AddHours(3), start.AddHours(3).AddMinutes(30));

        var saved = await _games.GetAsync(game.Id);
        Assert.Equal(TimeSpan.FromMinutes(120), saved!.TotalPlaytime);
        Assert.Equal(2, saved.LaunchCount);
        Assert.Equal(start.AddHours(3).AddMinutes(30), saved.LastPlayedAtUtc);

        // The sessions themselves are kept, which is what Statistics counts for the shorter ranges.
        var slices = await _sessions.ListAsync();
        Assert.Equal(2, slices.Count);
        Assert.Equal(TimeSpan.FromMinutes(120), TimeSpan.FromTicks(slices.Sum(s => s.Duration.Ticks)));
    }

    [Fact]
    public void A_program_counts_as_the_game_only_when_it_runs_from_the_games_folder()
    {
        Assert.True(GameLauncher.IsUnder(@"D:\Games\Hades\x64\Hades.exe", @"D:\Games\Hades"));
        Assert.True(GameLauncher.IsUnder(@"d:\games\hades\Hades.exe", @"D:\Games\Hades\"));
        Assert.False(GameLauncher.IsUnder(@"D:\Games\Hades II\Hades2.exe", @"D:\Games\Hades"));
        Assert.False(GameLauncher.IsUnder(@"C:\Windows\explorer.exe", @"D:\Games\Hades"));
    }
}
