using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Tests;

public class GameTests
{
    private static GameMetadata Igdb(string name = "Online Name") => new()
    {
        Source = MetadataSourceKind.Igdb,
        ExternalId = "123",
        Name = name,
        Developer = "Online Dev",
        Genres = ["RPG", "Action"],
    };

    [Fact]
    public void ApplyMetadata_fills_fields_and_records_the_source()
    {
        var game = new Game { Name = "folder_name" };

        game.ApplyMetadata(Igdb());

        Assert.Equal("Online Name", game.Name);
        Assert.Equal("Online Dev", game.Developer);
        Assert.Equal(["RPG", "Action"], game.Genres);
        Assert.Equal(MetadataSourceKind.Igdb, game.MetadataSource);
        Assert.Equal("123", game.MetadataExternalId);
    }

    [Fact]
    public void ApplyMetadata_keeps_fields_the_user_overrode()
    {
        var game = new Game { Name = "My Own Title" };
        game.MarkOverridden(Game.Fields.Name);

        game.ApplyMetadata(Igdb());

        Assert.Equal("My Own Title", game.Name);
        Assert.Equal("Online Dev", game.Developer);
    }

    [Fact]
    public void MarkOverridden_does_not_duplicate()
    {
        var game = new Game();
        game.MarkOverridden(Game.Fields.Name);
        game.MarkOverridden(Game.Fields.Name);

        Assert.Single(game.OverriddenFields);
    }

    [Fact]
    public void RecordSession_adds_playtime_launch_and_last_played()
    {
        var game = new Game();
        var start = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
        var session = PlaySession.Start(game.Id, start);
        session.End(start.AddHours(2));

        game.RecordSession(session);

        Assert.Equal(TimeSpan.FromHours(2), game.TotalPlaytime);
        Assert.Equal(1, game.LaunchCount);
        Assert.Equal(start.AddHours(2), game.LastPlayedAtUtc);
    }

    [Fact]
    public void RecordSession_rejects_a_session_that_has_not_ended()
    {
        var game = new Game();
        var session = PlaySession.Start(game.Id, DateTime.UtcNow);

        Assert.Throws<InvalidOperationException>(() => game.RecordSession(session));
    }

    [Fact]
    public void A_crashed_session_counts_up_to_its_last_heartbeat()
    {
        var start = new DateTime(2026, 12, 1, 20, 0, 0, DateTimeKind.Utc);
        var session = PlaySession.Start(Guid.NewGuid(), start);
        session.Heartbeat(start.AddMinutes(90));

        Assert.Equal(TimeSpan.FromMinutes(90), session.Duration);
    }

    private static GameEdit EditOf(Game g, string? name = null, string? developer = "KEEP", string[]? genres = null) => new(
        name ?? g.Name,
        developer == "KEEP" ? g.Developer : developer,
        g.Publisher, g.Description, g.ReleaseDate,
        genres ?? [.. g.Genres], [.. g.Tags], g.Series, g.Franchise);

    [Fact]
    public void ApplyEdit_marks_only_changed_fields_as_overrides()
    {
        var game = new Game { Name = "Old", Developer = "Dev", Genres = ["RPG"] };

        game.ApplyEdit(EditOf(game, name: "New"));

        Assert.Equal("New", game.Name);
        Assert.Equal(["Name"], game.OverriddenFields);
    }

    [Fact]
    public void ApplyEdit_turns_blank_text_into_null_and_trims()
    {
        var game = new Game { Name = "Game", Developer = "Dev" };

        game.ApplyEdit(EditOf(game, name: "  Game  ", developer: "   "));

        Assert.Equal("Game", game.Name);
        Assert.Null(game.Developer);
        Assert.Equal(["Developer"], game.OverriddenFields);
    }

    [Fact]
    public void ApplyEdit_rejects_an_empty_name()
    {
        var game = new Game { Name = "Game" };

        Assert.Throws<ArgumentException>(() => game.ApplyEdit(EditOf(game, name: "  ")));
    }

    [Fact]
    public void ApplyEdit_cleans_genre_lists_and_overrides_survive_a_refresh()
    {
        var game = new Game { Name = "Game", Genres = ["RPG"] };

        game.ApplyEdit(EditOf(game, genres: [" Action ", "action", "", "Puzzle"]));
        game.ApplyMetadata(Igdb("Online Name"));

        Assert.Equal(["Action", "Puzzle"], game.Genres);
        Assert.Equal("Online Name", game.Name);
    }

    [Fact]
    public void ApplyEdit_tags_are_not_overrides()
    {
        var game = new Game { Name = "Game" };

        game.ApplyEdit(new GameEdit("Game", null, null, null, null, [], ["Favourite", "favourite"], null, null));

        Assert.Equal(["Favourite"], game.Tags);
        Assert.Empty(game.OverriddenFields);
    }

    [Fact]
    public void ApplyArtwork_marks_only_changed_kinds_as_overrides()
    {
        var game = new Game { Name = "Game", CoverPath = "old.png" };

        game.ApplyArtwork("new.png", null, null, ["s1.png"]);

        Assert.Equal("new.png", game.CoverPath);
        Assert.Equal(["s1.png"], game.ScreenshotPaths);
        Assert.Equal(["Cover", "Screenshots"], game.OverriddenFields);
    }
}
