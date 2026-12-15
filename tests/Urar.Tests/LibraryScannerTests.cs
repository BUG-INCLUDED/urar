using Urar.Application.Games;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class LibraryScannerTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _games;
    private readonly ScanLocationRepository _locations;
    private readonly LibraryScanner _scanner;

    public LibraryScannerTests()
    {
        _games = new GameRepository(_db);
        _locations = new ScanLocationRepository(_db);
        _scanner = new LibraryScanner(_games, _locations);
    }

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Scan_adds_found_games_and_a_second_scan_adds_nothing()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        dir.Exe(@"Glass_Orbit\orbit.exe");
        await _locations.AddAsync(dir.Path);

        var first = await _scanner.ScanAsync();
        var second = await _scanner.ScanAsync();

        Assert.Equal(2, first.Added);
        Assert.Equal(0, second.Added);
        var all = await _games.ListAsync(new GameQuery());
        Assert.Equal(["Ashen Road", "Glass Orbit"], all.Select(g => g.Name).ToArray());
        Assert.All(all, g => Assert.True(g.IsInstalled && !g.IsMissing && g.SourceStore == SourceStore.Folder));
    }

    [Fact]
    public async Task A_vanished_folder_marks_the_game_missing_and_it_comes_back_when_restored()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        await _locations.AddAsync(dir.Path);
        await _scanner.ScanAsync();

        Directory.Delete(Path.Combine(dir.Path, "AshenRoad"), recursive: true);
        var afterDelete = await _scanner.ScanAsync();
        var missing = Assert.Single(await _games.ListAsync(new GameQuery()));

        Assert.Equal(1, afterDelete.MarkedMissing);
        Assert.True(missing.IsMissing);

        dir.Exe(@"AshenRoad\ashen.exe");
        var afterRestore = await _scanner.ScanAsync();
        var back = Assert.Single(await _games.ListAsync(new GameQuery()));

        Assert.Equal(1, afterRestore.Restored);
        Assert.False(back.IsMissing);
    }

    [Fact]
    public async Task Disabled_locations_are_not_scanned()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        var location = await _locations.AddAsync(dir.Path);
        location.IsEnabled = false;
        await _locations.UpdateAsync(location);

        var result = await _scanner.ScanAsync();

        Assert.Equal(0, result.Added);
    }

    [Fact]
    public async Task Adding_the_same_folder_twice_keeps_one_location()
    {
        using var dir = new TempDir();

        await _locations.AddAsync(dir.Path);
        await _locations.AddAsync(dir.Path.ToUpperInvariant() + Path.DirectorySeparatorChar);

        Assert.Single(await _locations.ListAsync());
    }

    [Fact]
    public async Task A_game_the_user_removed_is_not_added_back_by_the_next_scan()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        await _locations.AddAsync(dir.Path);
        await _scanner.ScanAsync();

        var game = Assert.Single(await _games.ListAsync(new GameQuery()));
        game.IsRemoved = true;
        await _games.UpdateAsync(game);
        var again = await _scanner.ScanAsync();

        Assert.Equal(0, again.Added);
        Assert.Empty(await _games.ListAsync(new GameQuery()));
        Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
    }

    [Fact]
    public async Task Hidden_games_are_not_duplicated_by_the_next_scan()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        await _locations.AddAsync(dir.Path);
        await _scanner.ScanAsync();
        var game = Assert.Single(await _games.ListAsync(new GameQuery()));
        game.IsHidden = true;
        await _games.UpdateAsync(game);

        var again = await _scanner.ScanAsync();

        Assert.Equal(0, again.Added);
    }

    [Fact]
    public async Task The_scan_flags_games_whose_executable_it_is_unsure_about()
    {
        using var dir = new TempDir();
        dir.Exe(@"Sure Game\sure.exe");
        dir.Exe(@"Muddled\one.exe", 100);
        dir.Exe(@"Muddled\two.exe", 200);
        dir.Exe(@"Matched\matched.exe", 5);
        dir.Exe(@"Matched\other.exe", 500);
        await _locations.AddAsync(dir.Path);

        await _scanner.ScanAsync();

        var flagged = (await _games.ListAsync(new GameQuery())).Where(g => g.NeedsExecutableCheck).Select(g => g.Name);
        Assert.Equal(["Muddled"], flagged);
    }

    [Fact]
    public async Task A_cancelled_scan_stops_and_removes_nothing()
    {
        using var dir = new TempDir();
        dir.Exe(@"AshenRoad\ashen.exe");
        await _locations.AddAsync(dir.Path);
        await _scanner.ScanAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _scanner.ScanAsync(cancelled.Token));

        var all = await _games.ListAsync(new GameQuery(IncludeAll: true));
        Assert.Single(all);
        Assert.False(all[0].IsMissing);
    }
}
