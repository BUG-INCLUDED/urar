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

    [Fact]
    public async Task Tag_filter_selects_games_with_that_tag()
    {
        await _repo.AddAsync(new Game { Name = "A", Tags = ["RPG", "Action"] });
        await _repo.AddAsync(new Game { Name = "B", Tags = ["Action"] });
        await _repo.AddAsync(new Game { Name = "C" });

        var found = await _repo.ListAsync(new GameQuery(Tag: "RPG"));

        Assert.Equal(["A"], Names(found));
    }

    [Fact]
    public async Task Tag_filter_ignores_case_like_the_tag_counts_do()
    {
        await _repo.AddAsync(new Game { Name = "A", Tags = ["RPG"] });
        await _repo.AddAsync(new Game { Name = "B", Tags = ["rpg"] });
        await _repo.AddAsync(new Game { Name = "C", Tags = ["Action"] });

        var found = await _repo.ListAsync(new GameQuery(Tag: "rpg"));

        Assert.Equal(["A", "B"], Names(found));
    }

    [Fact]
    public async Task Counts_cover_every_sidebar_collection()
    {
        await _repo.AddAsync(new Game { Name = "A", IsInstalled = true, IsFavorite = true, LaunchCount = 3, LastPlayedAtUtc = DateTime.UtcNow.AddDays(-2), TotalPlaytime = TimeSpan.FromHours(2) });
        await _repo.AddAsync(new Game { Name = "B", IsInstalled = true, IsMissing = true });
        await _repo.AddAsync(new Game { Name = "C", Status = PlayStatus.Completed });

        var counts = await _repo.GetCountsAsync();

        Assert.Equal(new LibraryCounts(3, 1, 1, 1, 1, 1, 1, 0, 0, 2), counts);
    }

    [Fact]
    public async Task Tag_counts_group_tags_ignoring_case_and_sort_by_name()
    {
        await _repo.AddAsync(new Game { Name = "A", Tags = ["RPG", "Action"] });
        await _repo.AddAsync(new Game { Name = "B", Tags = ["rpg"] });

        var tags = await _repo.GetTagCountsAsync();

        Assert.Equal([new TagCount("Action", 1), new TagCount("RPG", 2)], tags);
    }

    private static string[] Names(IReadOnlyList<Game> games) => games.Select(g => g.Name).ToArray();

    [Fact]
    public async Task Hidden_games_leave_every_list_and_count_but_show_in_the_hidden_collection()
    {
        await _repo.AddAsync(new Game { Name = "Visible", Tags = ["RPG"] });
        await _repo.AddAsync(new Game { Name = "Tucked Away", IsHidden = true, IsFavorite = true, Tags = ["RPG"] });

        Assert.Equal(["Visible"], Names(await _repo.ListAsync(new GameQuery())));
        Assert.Equal(["Tucked Away"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Hidden))));

        var counts = await _repo.GetCountsAsync();
        Assert.Equal(1, counts.All);
        Assert.Equal(0, counts.Favorites);
        Assert.Equal(1, counts.Hidden);
        Assert.Equal(1, Assert.Single(await _repo.GetTagCountsAsync()).Count);
    }

    [Fact]
    public async Task Removed_games_are_invisible_until_restored()
    {
        await _repo.AddAsync(new Game { Name = "Gone", IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "Here" });

        Assert.Equal(["Here"], Names(await _repo.ListAsync(new GameQuery())));
        Assert.Equal(2, (await _repo.ListAsync(new GameQuery(IncludeAll: true))).Count);
        Assert.Equal(1, await _repo.CountAsync());

        Assert.Equal(1, await _repo.RestoreRemovedAsync());
        Assert.Equal(2, await _repo.CountAsync());
    }

    [Fact]
    public async Task The_removed_list_shows_only_removed_games_hidden_ones_too()
    {
        await _repo.AddAsync(new Game { Name = "Here", IsInstalled = true });
        await _repo.AddAsync(new Game { Name = "Gone", IsInstalled = true, IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "Gone and hidden", IsInstalled = true, IsRemoved = true, IsHidden = true });

        var removed = await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Removed));

        Assert.Equal(["Gone", "Gone and hidden"], Names(removed));
        Assert.Equal(["Here"], Names(await _repo.ListAsync(new GameQuery())));
    }

    [Fact]
    public async Task The_removed_not_installed_list_keeps_removed_games_whose_folder_is_gone()
    {
        await _repo.AddAsync(new Game { Name = "Still installed", IsInstalled = true, IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "Folder gone", IsInstalled = true, IsMissing = true, IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "Never installed", IsInstalled = false, IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "In library, folder gone", IsInstalled = true, IsMissing = true });

        var found = await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.RemovedNotInstalled));

        Assert.Equal(["Folder gone", "Never installed"], Names(found));
    }

    [Fact]
    public async Task Counts_include_the_removed_lists_and_leave_the_others_alone()
    {
        await _repo.AddAsync(new Game { Name = "A", IsInstalled = true });
        await _repo.AddAsync(new Game { Name = "B", IsInstalled = true, IsRemoved = true });
        await _repo.AddAsync(new Game { Name = "C", IsInstalled = true, IsMissing = true, IsRemoved = true });

        var counts = await _repo.GetCountsAsync();

        Assert.Equal(1, counts.All);
        Assert.Equal(2, counts.Removed);
        Assert.Equal(1, counts.RemovedNotInstalled);
        Assert.Equal(0, counts.NotInstalled);
    }

    [Fact]
    public async Task Restoring_one_game_brings_back_only_that_game_with_its_history()
    {
        var wanted = new Game { Name = "Wanted", IsInstalled = true, IsRemoved = true, TotalPlaytime = TimeSpan.FromHours(12), LaunchCount = 7, IsFavorite = true };
        var mistake = new Game { Name = "Scan mistake", IsInstalled = true, IsRemoved = true };
        await _repo.AddAsync(wanted);
        await _repo.AddAsync(mistake);

        Assert.True(await _repo.RestoreAsync(wanted.Id));

        var back = await _repo.GetAsync(wanted.Id);
        Assert.NotNull(back);
        Assert.False(back.IsRemoved);
        Assert.Equal(TimeSpan.FromHours(12), back.TotalPlaytime);
        Assert.Equal(7, back.LaunchCount);
        Assert.True(back.IsFavorite);
        Assert.True((await _repo.GetAsync(mistake.Id))!.IsRemoved);
        Assert.Equal(["Wanted"], Names(await _repo.ListAsync(new GameQuery())));
    }

    [Fact]
    public async Task Restoring_a_game_that_is_not_removed_or_does_not_exist_changes_nothing()
    {
        var here = new Game { Name = "Here", IsInstalled = true };
        await _repo.AddAsync(here);

        Assert.False(await _repo.RestoreAsync(here.Id));
        Assert.False(await _repo.RestoreAsync(Guid.NewGuid()));
        Assert.Equal(["Here"], Names(await _repo.ListAsync(new GameQuery())));
    }

    [Fact]
    public async Task Clear_deletes_everything_including_hidden_and_removed_games()
    {
        await _repo.AddAsync(new Game { Name = "A" });
        await _repo.AddAsync(new Game { Name = "B", IsHidden = true });
        await _repo.AddAsync(new Game { Name = "C", IsRemoved = true });

        await _repo.ClearAsync();

        Assert.Empty(await _repo.ListAsync(new GameQuery(IncludeAll: true)));
    }

    [Fact]
    public async Task Upgrading_an_old_database_adds_the_missing_columns()
    {
        await using (var db = _db.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Games DROP COLUMN IsHidden");
        }

        await UrarDatabase.UpgradeSchemaAsync(_db);
        await _repo.AddAsync(new Game { Name = "After upgrade", IsHidden = true });

        Assert.Equal(["After upgrade"], Names(await _repo.ListAsync(new GameQuery(Filter: LibraryFilter.Hidden))));
    }

    [Fact]
    public async Task Search_matches_developer_series_and_tags_as_well_as_names()
    {
        await _repo.AddAsync(new Game { Name = "Control", Developer = "Remedy Entertainment", Tags = ["Supernatural"] });
        await _repo.AddAsync(new Game { Name = "Alan Wake", Series = "Wake", Genres = ["Thriller"] });
        await _repo.AddAsync(new Game { Name = "Unrelated" });

        Assert.Equal(["Control"], Names(await _repo.ListAsync(new GameQuery("remedy"))));
        Assert.Equal(["Control"], Names(await _repo.ListAsync(new GameQuery("supernat"))));
        Assert.Equal(["Alan Wake"], Names(await _repo.ListAsync(new GameQuery("thriller"))));
        Assert.Equal(["Alan Wake"], Names(await _repo.ListAsync(new GameQuery("WAKE"))));
    }
}
