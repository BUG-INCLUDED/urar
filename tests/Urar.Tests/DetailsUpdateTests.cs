using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

/// <summary>Saving details from an older copy of a game must not undo what happened to the game since.</summary>
public sealed class DetailsUpdateTests
{
    [Fact]
    public async Task Saving_details_from_an_older_copy_keeps_activity_and_flags()
    {
        using var db = new TestDbFactory();
        var games = new GameRepository(db);
        var sessions = new SessionStore(db);
        var launcher = new GameLauncher(games, sessions);
        var game = new Game { Name = "Hades", Description = "old" };
        await games.AddAsync(game);

        var stale = (await games.GetAsync(game.Id))!;

        var start = new DateTime(2026, 12, 8, 20, 0, 0, DateTimeKind.Utc);
        await launcher.SaveSessionAsync(game.Id, null, start, start.AddMinutes(30));
        var meanwhile = (await games.GetAsync(game.Id))!;
        meanwhile.IsFavorite = true;
        meanwhile.IsHidden = true;
        meanwhile.Status = PlayStatus.Completed;
        await games.UpdateAsync(meanwhile);

        stale.Description = "new text";
        stale.Developer = "Supergiant";
        await games.UpdateDetailsAsync(stale);

        var saved = (await games.GetAsync(game.Id))!;
        Assert.Equal("new text", saved.Description);
        Assert.Equal("Supergiant", saved.Developer);
        Assert.Equal(TimeSpan.FromMinutes(30), saved.TotalPlaytime);
        Assert.Equal(1, saved.LaunchCount);
        Assert.Equal(start.AddMinutes(30), saved.LastPlayedAtUtc);
        Assert.True(saved.IsFavorite);
        Assert.True(saved.IsHidden);
        Assert.Equal(PlayStatus.Completed, saved.Status);
    }

    [Fact]
    public async Task Saving_details_does_not_bring_back_a_removed_game()
    {
        using var db = new TestDbFactory();
        var games = new GameRepository(db);
        var game = new Game { Name = "Hades" };
        await games.AddAsync(game);
        var stale = (await games.GetAsync(game.Id))!;

        var removed = (await games.GetAsync(game.Id))!;
        removed.IsRemoved = true;
        await games.UpdateAsync(removed);

        stale.Description = "edited";
        await games.UpdateDetailsAsync(stale);

        var saved = (await games.GetAsync(game.Id))!;
        Assert.True(saved.IsRemoved);
        Assert.Equal("edited", saved.Description);
    }
}
