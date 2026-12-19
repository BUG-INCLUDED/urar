using Microsoft.EntityFrameworkCore;
using Urar.Application.Statistics;
using Urar.Data;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Tests;

/// <summary>Play time and sessions must always agree, and saving them must never undo other changes to a game.</summary>
public sealed class PlaytimeIntegrityTests
{
    private static readonly DateTime Start = new(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);

    private static (TestDbFactory Db, GameRepository Games, SessionStore Sessions, GameLauncher Launcher) Create()
    {
        var db = new TestDbFactory();
        var games = new GameRepository(db);
        var sessions = new SessionStore(db);
        return (db, games, sessions, new GameLauncher(games, sessions));
    }

    [Fact]
    public async Task Saving_a_session_keeps_a_favourite_and_status_changed_meanwhile()
    {
        var (db, games, sessions, _) = Create();
        using var scope = db;
        var game = new Game { Name = "Busy" };
        await games.AddAsync(game);

        // The user marks the game while a session is being saved: the older copy of the game must not win.
        var changed = (await games.GetAsync(game.Id))!;
        changed.IsFavorite = true;
        changed.Status = PlayStatus.Completed;
        await games.UpdateAsync(changed);

        var session = PlaySession.Start(game.Id, Start);
        session.End(Start.AddMinutes(30));
        await ((IPlaytimeWriter)sessions).SaveSessionAsync(session, true, TimeSpan.FromMinutes(30), true, Start.AddMinutes(30));

        var saved = (await games.GetAsync(game.Id))!;
        Assert.True(saved.IsFavorite);
        Assert.Equal(PlayStatus.Completed, saved.Status);
        Assert.Equal(TimeSpan.FromMinutes(30), saved.TotalPlaytime);
        Assert.Equal(1, saved.LaunchCount);
        Assert.Equal(Start.AddMinutes(30), saved.LastPlayedAtUtc);
    }

    [Fact]
    public async Task A_failed_session_save_leaves_the_game_totals_untouched()
    {
        var (db, games, sessions, _) = Create();
        using var scope = db;
        var game = new Game { Name = "Atomic" };
        await games.AddAsync(game);
        var writer = (IPlaytimeWriter)sessions;

        var session = PlaySession.Start(game.Id, Start);
        session.End(Start.AddMinutes(10));
        await writer.SaveSessionAsync(session, true, TimeSpan.FromMinutes(10), true, Start.AddMinutes(10));

        // Saving the same new session again breaks the database's rules halfway: the game must not change either.
        await Assert.ThrowsAsync<DbUpdateException>(() =>
            writer.SaveSessionAsync(session, true, TimeSpan.FromMinutes(10), true, Start.AddMinutes(10)));

        var after = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromMinutes(10), after.TotalPlaytime);
        Assert.Equal(1, after.LaunchCount);
        Assert.Single(await sessions.ListAsync());
    }

    [Fact]
    public async Task Resetting_play_time_clears_totals_and_sessions_and_nothing_else()
    {
        var (db, games, sessions, launcher) = Create();
        using var scope = db;
        var game = new Game { Name = "Reset", IsFavorite = true, Status = PlayStatus.Completed, InstallPath = @"C:\Games\Reset" };
        await games.AddAsync(game);
        await launcher.RecordSessionAsync(game.Id, Start, Start.AddMinutes(45));
        await launcher.RecordSessionAsync(game.Id, Start.AddHours(2), Start.AddHours(2).AddMinutes(15));
        Assert.Equal(2, (await sessions.ListAsync()).Count);

        await ((IPlaytimeWriter)sessions).ResetAsync(game.Id);

        var after = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.Zero, after.TotalPlaytime);
        Assert.Equal(0, after.LaunchCount);
        Assert.Null(after.LastPlayedAtUtc);
        Assert.Empty(await sessions.ListAsync());
        Assert.True(after.IsFavorite);
        Assert.Equal(PlayStatus.Completed, after.Status);
        Assert.Equal(@"C:\Games\Reset", after.InstallPath);
    }

    [Fact]
    public async Task Time_saved_at_checkpoints_survives_when_URAR_stops_without_closing_the_session()
    {
        var (db, games, sessions, launcher) = Create();
        using var scope = db;
        var game = new Game { Name = "Crash" };
        await games.AddAsync(game);

        // A checkpoint every minute while the game runs, then URAR is killed: no final save happens.
        PlaySession? saved = null;
        for (var minute = 1; minute <= 3; minute++)
        {
            saved = await launcher.SaveSessionAsync(game.Id, saved, Start, Start.AddMinutes(minute));
        }

        var after = (await games.GetAsync(game.Id))!;
        Assert.Equal(TimeSpan.FromMinutes(3), after.TotalPlaytime);
        Assert.Equal(1, after.LaunchCount);
        Assert.Equal(Start.AddMinutes(3), after.LastPlayedAtUtc);
        var only = Assert.Single(await sessions.ListAsync());
        Assert.Equal(TimeSpan.FromMinutes(3), only.Duration);
    }

    [Fact]
    public async Task A_session_deleted_while_the_game_runs_is_saved_again_instead_of_failing()
    {
        var (db, games, sessions, launcher) = Create();
        using var scope = db;
        var game = new Game { Name = "Resets while running" };
        await games.AddAsync(game);

        var saved = await launcher.SaveSessionAsync(game.Id, null, Start, Start.AddMinutes(5));
        await ((IPlaytimeWriter)sessions).ResetAsync(game.Id);
        Assert.Empty(await sessions.ListAsync());

        await launcher.SaveSessionAsync(game.Id, saved, Start, Start.AddMinutes(6));

        Assert.Single(await sessions.ListAsync());
        Assert.True((await games.GetAsync(game.Id))!.TotalPlaytime >= TimeSpan.Zero);
    }

    [Fact]
    public async Task Saving_a_session_for_a_game_that_is_gone_saves_nothing()
    {
        var (db, _, sessions, _) = Create();
        using var scope = db;
        var session = PlaySession.Start(Guid.NewGuid(), Start);
        session.End(Start.AddMinutes(10));

        await ((IPlaytimeWriter)sessions).SaveSessionAsync(session, true, TimeSpan.FromMinutes(10), true, Start.AddMinutes(10));

        Assert.Empty(await sessions.ListAsync());
    }
}
