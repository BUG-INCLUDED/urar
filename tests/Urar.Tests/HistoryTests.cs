using Urar.Application.Games;
using Urar.Application.Statistics;
using Urar.Data;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Tests;

/// <summary>Taking a game out of the library must never destroy what was played.</summary>
public sealed class RemovedGameHistoryTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _games;
    private readonly SessionStore _sessions;

    public RemovedGameHistoryTests()
    {
        _games = new GameRepository(_db);
        _sessions = new SessionStore(_db);
    }

    public void Dispose() => _db.Dispose();

    private async Task<Game> PlayedGameAsync(string name, SourceStore source = SourceStore.Manual)
    {
        var game = new Game
        {
            Name = name,
            SourceStore = source,
            ExecutablePath = $@"C:\Games\{name}\{name}.exe",
            TotalPlaytime = TimeSpan.FromHours(3),
            LaunchCount = 2,
            LastPlayedAtUtc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
        };
        await _games.AddAsync(game);
        var start = new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
        await _sessions.AddAsync(
        [
            new PlaySession { GameId = game.Id, StartedAtUtc = start, LastHeartbeatUtc = start.AddHours(2), EndedAtUtc = start.AddHours(2) },
            new PlaySession { GameId = game.Id, StartedAtUtc = start.AddDays(-1), LastHeartbeatUtc = start.AddDays(-1).AddHours(1), EndedAtUtc = start.AddDays(-1).AddHours(1) },
        ]);
        return game;
    }

    private static async Task RemoveFromLibraryAsync(GameRepository games, Guid id)
    {
        // What the Remove action does for every game, manual or scanned.
        var game = (await games.GetAsync(id))!;
        game.IsRemoved = true;
        await games.UpdateAsync(game);
    }

    [Theory]
    [InlineData(SourceStore.Manual)]
    [InlineData(SourceStore.Folder)]
    [InlineData(SourceStore.Steam)]
    public async Task Removing_any_game_keeps_its_identity_playtime_and_sessions(SourceStore source)
    {
        var game = await PlayedGameAsync("Hades", source);

        await RemoveFromLibraryAsync(_games, game.Id);

        Assert.Empty(await _games.ListAsync(new GameQuery()));
        var kept = Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
        Assert.Equal(game.Id, kept.Id);
        Assert.Equal(TimeSpan.FromHours(3), kept.TotalPlaytime);
        Assert.Equal(2, kept.LaunchCount);
        Assert.Equal(2, (await _sessions.ListAsync()).Count);
    }

    [Fact]
    public async Task Restoring_brings_the_same_game_back_with_its_history_and_no_duplicate()
    {
        var game = await PlayedGameAsync("Hades");
        await RemoveFromLibraryAsync(_games, game.Id);

        Assert.Equal(1, await _games.RestoreRemovedAsync());

        var back = Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
        Assert.Equal(game.Id, back.Id);
        Assert.False(back.IsRemoved);
        Assert.Equal(TimeSpan.FromHours(3), back.TotalPlaytime);
        Assert.Equal(2, (await _sessions.ListAsync()).Count);
    }

    [Fact]
    public async Task A_scan_does_not_add_a_second_copy_of_a_removed_game()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        var locations = new ScanLocationRepository(_db);
        await locations.AddAsync(dir.Path);
        var scanner = new LibraryScanner(_games, locations);
        await scanner.ScanAsync();
        var scanned = Assert.Single(await _games.ListAsync(new GameQuery()));
        await RemoveFromLibraryAsync(_games, scanned.Id);

        var again = await scanner.ScanAsync();

        Assert.Equal(0, again.Added);
        Assert.Equal(scanned.Id, Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true))).Id);
    }

    [Fact]
    public async Task Clearing_the_library_removes_every_game_but_keeps_all_history()
    {
        var shown = await PlayedGameAsync("Shown");
        var hidden = await PlayedGameAsync("Hidden");
        var h = (await _games.GetAsync(hidden.Id))!;
        h.IsHidden = true;
        await _games.UpdateAsync(h);

        Assert.Equal(2, await _games.RemoveAllAsync());

        Assert.Empty(await _games.ListAsync(new GameQuery()));
        var all = await _games.ListAsync(new GameQuery(IncludeAll: true));
        Assert.Equal(2, all.Count);
        Assert.All(all, g => Assert.Equal(TimeSpan.FromHours(3), g.TotalPlaytime));
        Assert.Equal(4, (await _sessions.ListAsync()).Count);

        // Restoring brings back the same games, with the same history and no copies.
        Assert.Equal(2, await _games.RestoreRemovedAsync());
        var back = await _games.ListAsync(new GameQuery(IncludeAll: true));
        Assert.Equal(new[] { shown.Id, hidden.Id }.Order(), back.Select(g => g.Id).Order());
        Assert.All(back, g => Assert.False(g.IsRemoved));
        Assert.Equal(4, (await _sessions.ListAsync()).Count);
    }

    [Fact]
    public async Task Clearing_statistics_wipes_play_history_of_every_game_and_keeps_the_games()
    {
        var shown = await PlayedGameAsync("Shown");
        var hidden = await PlayedGameAsync("Hidden");
        var removed = await PlayedGameAsync("Removed");
        var edit = (await _games.GetAsync(shown.Id))!;
        edit.IsFavorite = true;
        edit.Status = PlayStatus.Completed;
        await _games.UpdateAsync(edit);
        var h = (await _games.GetAsync(hidden.Id))!;
        h.IsHidden = true;
        await _games.UpdateAsync(h);
        await RemoveFromLibraryAsync(_games, removed.Id);

        await _sessions.ResetAllAsync();

        var all = await _games.ListAsync(new GameQuery(IncludeAll: true));
        Assert.Equal(3, all.Count);
        Assert.All(all, g =>
        {
            Assert.Equal(TimeSpan.Zero, g.TotalPlaytime);
            Assert.Equal(0, g.LaunchCount);
            Assert.Null(g.LastPlayedAtUtc);
        });
        Assert.Empty(await _sessions.ListAsync());
        var kept = all.Single(g => g.Id == shown.Id);
        Assert.True(kept.IsFavorite);
        Assert.Equal(PlayStatus.Completed, kept.Status);
        Assert.True(all.Single(g => g.Id == hidden.Id).IsHidden);
        Assert.True(all.Single(g => g.Id == removed.Id).IsRemoved);
    }

    [Fact]
    public async Task A_scan_does_not_bring_back_games_cleared_from_the_library()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        var locations = new ScanLocationRepository(_db);
        await locations.AddAsync(dir.Path);
        var scanner = new LibraryScanner(_games, locations);
        await scanner.ScanAsync();

        await _games.RemoveAllAsync();
        var again = await scanner.ScanAsync();

        Assert.Equal(0, again.Added);
        Assert.Empty(await _games.ListAsync(new GameQuery()));
        Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
    }

    [Fact]
    public async Task Deleting_one_game_on_purpose_removes_its_sessions_too()
    {
        var game = await PlayedGameAsync("Hades");

        await _games.RemoveAsync(game.Id);

        Assert.Empty(await _games.ListAsync(new GameQuery(IncludeAll: true)));
        Assert.Empty(await _sessions.ListAsync());
    }

    [Fact]
    public async Task Resetting_playtime_on_purpose_clears_the_history_but_keeps_the_game()
    {
        var game = await PlayedGameAsync("Hades");
        var loaded = (await _games.GetAsync(game.Id))!;
        loaded.ResetPlaytime();
        await _games.UpdateAsync(loaded);
        await _sessions.RemoveForGameAsync(game.Id);

        var after = Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
        Assert.Equal(TimeSpan.Zero, after.TotalPlaytime);
        Assert.Equal(0, after.LaunchCount);
        Assert.Empty(await _sessions.ListAsync());
    }
}

/// <summary>What was played does not depend on whether a game is hidden, removed, missing or uninstalled today.</summary>
public sealed class HistoricalStatisticsTests
{
    private static readonly DateTime Now = new(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc);

    private static Game G(string name, double hours, string dev, string genre) => new()
    {
        Name = name,
        Developer = dev,
        Genres = [genre],
        TotalPlaytime = TimeSpan.FromHours(hours),
        LaunchCount = 3,
        LastPlayedAtUtc = Now.AddDays(-2),
        IsInstalled = true,
    };

    private static SessionSlice S(Game g, int daysAgo, double hours) => new(g.Id, Now.AddDays(-daysAgo), TimeSpan.FromHours(hours));

    private static (Game[] Games, SessionSlice[] Sessions) Library()
    {
        var a = G("Alpha", 10, "StudioA", "RPG");
        var b = G("Beta", 6, "StudioB", "Action");
        var c = G("Gamma", 4, "StudioC", "Puzzle");
        var d = G("Delta", 2, "StudioD", "RPG");
        var sessions = new[]
        {
            S(a, 1, 2), S(a, 10, 3),       // this week / the week before
            S(b, 2, 1), S(b, 9, 2),
            S(c, 3, 1.5), S(c, 11, 1),
            S(d, 4, 0.5), S(d, 12, 1),
        };
        return ([a, b, c, d], sessions);
    }

    private static void AssertSameHistory(LibraryStatistics expected, LibraryStatistics actual)
    {
        Assert.Equal(expected.Playtime, actual.Playtime);
        Assert.Equal(expected.GamesPlayed, actual.GamesPlayed);
        Assert.Equal(expected.Launches, actual.Launches);
        Assert.Equal(expected.AverageSession, actual.AverageSession);
        Assert.Equal(expected.LongestSession, actual.LongestSession);
        Assert.Equal(expected.RecordedSessions, actual.RecordedSessions);
        Assert.Equal(expected.PlaytimeChange, actual.PlaytimeChange);
        Assert.Equal(expected.GamesPlayedChange, actual.GamesPlayedChange);
        Assert.Equal(expected.LaunchesChange, actual.LaunchesChange);
        Assert.Equal(expected.TopGames, actual.TopGames);
        Assert.Equal(expected.GenresByHours, actual.GenresByHours);
        Assert.Equal(expected.StudiosByHours, actual.StudiosByHours);
        Assert.Equal(expected.GenreCompare, actual.GenreCompare);
        Assert.Equal(expected.Chart.Sum(x => x.Hours), actual.Chart.Sum(x => x.Hours), 6);
    }

    [Theory]
    [InlineData(StatsRange.Week)]
    [InlineData(StatsRange.Month)]
    [InlineData(StatsRange.Year)]
    [InlineData(StatsRange.All)]
    public void Hiding_removing_or_uninstalling_a_game_never_changes_what_was_played(StatsRange range)
    {
        var (games, sessions) = Library();
        var before = StatisticsCalculator.Compute(games, sessions, Now, range);

        games[0].IsHidden = true;                          // hidden
        games[1].IsRemoved = true;                         // removed
        games[2].IsInstalled = false; games[2].IsMissing = true;   // uninstalled and missing
        var after = StatisticsCalculator.Compute(games, sessions, Now, range);

        AssertSameHistory(before, after);
    }

    [Fact]
    public void The_library_numbers_follow_the_current_collection_only()
    {
        var (games, sessions) = Library();
        games[0].IsHidden = true;
        games[1].IsRemoved = true;
        games[2].IsInstalled = false;   // uninstalled games are still part of the library

        var stats = StatisticsCalculator.Compute(games, sessions, Now, StatsRange.All);

        Assert.Equal(2, stats.GameCount);
        Assert.Equal(2, stats.GenreMakeup.Sum(r => r.Amount));
        Assert.DoesNotContain(stats.GenreMakeup, r => r.Label == "Action");
        Assert.Equal(2, stats.StatusMakeup.Sum(r => r.Amount));
    }

    [Fact]
    public void Previous_period_comparisons_use_the_same_games_as_the_current_period()
    {
        var (games, sessions) = Library();
        games[0].IsHidden = true;   // Alpha: 2 h this week, 3 h the week before

        var week = StatisticsCalculator.Compute(games, sessions, Now, StatsRange.Week);

        Assert.Equal(5, week.PlaytimeChange!.Current, 6);
        Assert.Equal(7, week.PlaytimeChange.Previous, 6);
        Assert.Equal(4, week.GamesPlayedChange!.Current);
        Assert.Equal(4, week.GamesPlayedChange.Previous);
        Assert.Equal(4, week.LaunchesChange!.Current);
        Assert.Equal(4, week.LaunchesChange.Previous);
    }

    [Fact]
    public void Genre_and_studio_breakdowns_keep_the_hours_of_hidden_and_removed_games()
    {
        var (games, sessions) = Library();
        games[0].IsHidden = true;
        games[3].IsRemoved = true;

        var week = StatisticsCalculator.Compute(games, sessions, Now, StatsRange.Week);

        Assert.Equal(2.5, week.GenresByHours.Single(r => r.Label == "RPG").Amount, 6);
        Assert.Contains(week.StudiosByHours, r => r.Label == "StudioA" && Math.Abs(r.Amount - 2) < 1e-6);
        Assert.Contains(week.StudiosByHours, r => r.Label == "StudioD");
        Assert.Equal(week.Playtime.TotalHours, week.Chart.Sum(b => b.Hours), 6);
    }

    [Fact]
    public void All_time_counts_a_removed_games_total_and_does_not_add_sessions_on_top()
    {
        var (games, sessions) = Library();
        games[0].IsRemoved = true;   // 10 h total, 5 h of it in sessions

        var all = StatisticsCalculator.Compute(games, sessions, Now, StatsRange.All);

        Assert.Equal(22, all.Playtime.TotalHours, 6);
        Assert.Equal(12, all.Launches);
    }

    [Fact]
    public void Sessions_shorter_than_a_minute_are_still_ignored_for_every_game()
    {
        var (games, sessions) = Library();
        games[0].IsHidden = true;
        SessionSlice[] withBlip = [.. sessions, new SessionSlice(games[0].Id, Now.AddDays(-1), TimeSpan.FromSeconds(20))];

        var stats = StatisticsCalculator.Compute(games, withBlip, Now, StatsRange.Week);

        Assert.Equal(4, stats.Launches);
        Assert.Equal(8, stats.RecordedSessions);
    }

    [Fact]
    public void Games_with_the_same_name_stay_separate_rows_with_their_own_identity()
    {
        var one = G("Doom", 5, "id", "Action");
        var two = G("Doom", 3, "id", "Action");
        SessionSlice[] sessions = [S(one, 1, 5), S(two, 1, 3)];

        var stats = StatisticsCalculator.Compute([one, two], sessions, Now, StatsRange.Week);

        Assert.Equal(2, stats.TopGames.Count);
        Assert.Equal([one.Id, two.Id], stats.TopGames.Select(r => r.GameId!.Value).ToArray());
        Assert.Equal([5.0, 3.0], stats.TopGames.Select(r => r.Amount).ToArray());
    }
}
