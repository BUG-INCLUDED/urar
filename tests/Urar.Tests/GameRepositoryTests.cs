using Microsoft.EntityFrameworkCore;
using Urar.Application.Games;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class GameRepositoryTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _repo;

    public GameRepositoryTests() => _repo = new GameRepository(_db);

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Add_then_get_round_trips_everything_including_lists()
    {
        var game = new Game
        {
            Name = "Nightfall Run",
            Genres = ["RPG", "Action"],
            Tags = ["Story-Rich"],
            ReleaseDate = new DateOnly(2020, 12, 10),
            TotalPlaytime = TimeSpan.FromHours(118),
            Status = PlayStatus.Playing,
        };

        await _repo.AddAsync(game);
        var loaded = await _repo.GetAsync(game.Id);

        Assert.NotNull(loaded);
        Assert.Equal("Nightfall Run", loaded.Name);
        Assert.Equal(["RPG", "Action"], loaded.Genres);
        Assert.Equal(["Story-Rich"], loaded.Tags);
        Assert.Equal(new DateOnly(2020, 12, 10), loaded.ReleaseDate);
        Assert.Equal(TimeSpan.FromHours(118), loaded.TotalPlaytime);
        Assert.Equal(PlayStatus.Playing, loaded.Status);
    }

    [Fact]
    public async Task Update_saves_changes()
    {
        var game = new Game { Name = "Before" };
        await _repo.AddAsync(game);

        game.Name = "After";
        game.IsFavorite = true;
        await _repo.UpdateAsync(game);

        var loaded = await _repo.GetAsync(game.Id);
        Assert.Equal("After", loaded!.Name);
        Assert.True(loaded.IsFavorite);
    }

    [Fact]
    public async Task Remove_deletes_the_game()
    {
        var game = new Game { Name = "Gone" };
        await _repo.AddAsync(game);

        await _repo.RemoveAsync(game.Id);

        Assert.Null(await _repo.GetAsync(game.Id));
        Assert.Equal(0, await _repo.CountAsync());
    }

    [Fact]
    public async Task The_same_store_id_cannot_be_added_twice()
    {
        await _repo.AddAsync(new Game { Name = "A", SourceStore = SourceStore.Steam, SourceId = "730" });

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            _repo.AddAsync(new Game { Name = "B", SourceStore = SourceStore.Steam, SourceId = "730" }));
    }

    [Fact]
    public async Task Manual_games_without_a_store_id_can_share_the_manual_source()
    {
        await _repo.AddAsync(new Game { Name = "A" });
        await _repo.AddAsync(new Game { Name = "B" });

        Assert.Equal(2, await _repo.CountAsync());
    }

    [Fact]
    public async Task Text_search_matches_part_of_the_name_ignoring_case()
    {
        await _repo.AddAsync(new Game { Name = "Nightfall Run" });
        await _repo.AddAsync(new Game { Name = "Iron Tide" });

        var found = await _repo.ListAsync(new GameQuery(Text: "night"));

        Assert.Equal(["Nightfall Run"], found.Select(g => g.Name));
    }

    [Fact]
    public async Task Filters_select_the_right_games()
    {
        await _repo.AddAsync(new Game { Name = "Installed", IsInstalled = true });
        await _repo.AddAsync(new Game { Name = "Gone", IsInstalled = true, IsMissing = true });
        await _repo.AddAsync(new Game { Name = "Fav", IsFavorite = true });
        await _repo.AddAsync(new Game { Name = "Done", Status = PlayStatus.Completed });

        Assert.Equal(["Installed"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Installed))));
        Assert.Equal(["Gone"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Missing))));
        Assert.Equal(["Fav"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Favorites))));
        Assert.Equal(["Done"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Completed))));
        Assert.Equal(4, (await _repo.ListAsync(new GameQuery())).Count);
    }

    [Fact]
    public async Task Recently_played_sorts_newest_first_and_never_played_last()
    {
        var t = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        await _repo.AddAsync(new Game { Name = "Old", LastPlayedAtUtc = t });
        await _repo.AddAsync(new Game { Name = "New", LastPlayedAtUtc = t.AddDays(3) });
        await _repo.AddAsync(new Game { Name = "Never" });

        var list = await _repo.ListAsync(new GameQuery(Sort: LibrarySort.RecentlyPlayed));

        Assert.Equal(["New", "Old", "Never"], Names(list));
    }

    [Fact]
    public async Task Playtime_sorts_longest_first()
    {
        await _repo.AddAsync(new Game { Name = "Short", TotalPlaytime = TimeSpan.FromHours(2) });
        await _repo.AddAsync(new Game { Name = "Long", TotalPlaytime = TimeSpan.FromHours(200) });

        var list = await _repo.ListAsync(new GameQuery(Sort: LibrarySort.Playtime));

        Assert.Equal(["Long", "Short"], Names(list));
    }

    private static string[] Names(IReadOnlyList<Game> games) => games.Select(g => g.Name).ToArray();
}
