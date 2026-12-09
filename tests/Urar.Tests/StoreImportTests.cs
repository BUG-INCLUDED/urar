using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Data;
using Urar.Data.Stores;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class StoreParserTests
{
    [Fact]
    public void Vdf_reads_nested_blocks_comments_and_escaped_paths()
    {
        var root = Vdf.Parse("""
            // a comment
            "libraryfolders"
            {
                "0" { "path" "C:\\Program Files (x86)\\Steam" "label" "" }
                "1" { "path" "D:\\SteamLibrary" }
            }
            """);

        var folders = root.Children["libraryfolders"];
        Assert.Equal(@"C:\Program Files (x86)\Steam", folders.Children["0"].Get("path"));
        Assert.Equal(@"D:\SteamLibrary", folders.Children["1"].Get("path"));
    }

    [Fact]
    public void Steam_library_folders_include_the_main_install_once()
    {
        var text = """
            "libraryfolders" { "0" { "path" "C:\\Steam" } "1" { "path" "D:\\Lib" } }
            """;

        var folders = SteamSource.ParseLibraryFolders(text, @"C:\Steam");

        Assert.Equal([@"C:\Steam", @"D:\Lib"], folders);
    }

    [Fact]
    public void Steam_manifest_gives_id_name_and_install_folder()
    {
        var acf = """
            "AppState" { "appid" "367520" "name" "Hollow Knight" "installdir" "Hollow Knight" "StateFlags" "4" }
            """;

        var game = SteamSource.ParseManifest(acf, @"D:\Lib\steamapps");

        Assert.NotNull(game);
        Assert.Equal(SourceStore.Steam, game.Store);
        Assert.Equal("367520", game.StoreId);
        Assert.Equal("Hollow Knight", game.Name);
        Assert.Equal(Path.Combine(@"D:\Lib\steamapps", "common", "Hollow Knight"), game.InstallPath);
    }

    [Theory]
    [InlineData("Steamworks Common Redistributables")]
    [InlineData("Proton 9.0")]
    [InlineData("Steam Linux Runtime 3.0 (sniper)")]
    public void Steam_tools_are_not_games(string name)
    {
        var acf = $$"""
            "AppState" { "appid" "1" "name" "{{name}}" "installdir" "x" }
            """;

        Assert.Null(SteamSource.ParseManifest(acf, @"D:\steamapps"));
    }

    [Fact]
    public void Steam_manifest_missing_fields_is_ignored()
    {
        Assert.Null(SteamSource.ParseManifest("\"AppState\" { \"appid\" \"5\" }", @"D:\steamapps"));
        Assert.Null(SteamSource.ParseManifest("not a manifest", @"D:\steamapps"));
    }

    [Fact]
    public void Epic_item_gives_launch_program_and_arguments()
    {
        var json = """
            { "DisplayName": "Celeste", "AppName": "Salt", "InstallLocation": "D:\\Epic\\Celeste",
              "LaunchExecutable": "Celeste.exe", "LaunchCommand": "-fullscreen", "bIsIncompleteInstall": false,
              "AppCategories": [ "public", "games", "applications" ] }
            """;

        var game = EpicSource.ParseItem(json);

        Assert.NotNull(game);
        Assert.Equal("Salt", game.StoreId);
        Assert.Equal("Celeste", game.Name);
        Assert.Equal(Path.Combine(@"D:\Epic\Celeste", "Celeste.exe"), game.Executable);
        Assert.True(game.ExecutableIsSure);
        Assert.Equal("-fullscreen", game.Arguments);
    }

    [Fact]
    public void Epic_engines_and_unfinished_installs_are_skipped()
    {
        var engine = """{ "DisplayName": "Unreal Engine", "AppName": "UE", "InstallLocation": "D:\\UE", "AppCategories": [ "engines" ] }""";
        var partial = """{ "DisplayName": "X", "AppName": "X", "InstallLocation": "D:\\X", "bIsIncompleteInstall": true }""";

        Assert.Null(EpicSource.ParseItem(engine));
        Assert.Null(EpicSource.ParseItem(partial));
    }

    [Fact]
    public void Gog_registry_entry_gives_game_and_program()
    {
        var game = GogSource.FromRegistry(new Dictionary<string, string>
        {
            ["gameID"] = "1207658924",
            ["gameName"] = "Alpha Centauri",
            ["path"] = @"D:\GOG Games\Alpha",
            ["exe"] = @"D:\GOG Games\Alpha\alpha.exe",
        });

        Assert.NotNull(game);
        Assert.Equal(SourceStore.Gog, game.Store);
        Assert.Equal("1207658924", game.StoreId);
        Assert.Equal(@"D:\GOG Games\Alpha\alpha.exe", game.Executable);
        Assert.True(game.ExecutableIsSure);
    }

    [Fact]
    public void Gog_add_ons_are_not_games()
    {
        var dlc = GogSource.FromRegistry(new Dictionary<string, string>
        {
            ["gameID"] = "2", ["gameName"] = "Soundtrack", ["path"] = @"D:\x", ["dependsOn"] = "1",
        });

        Assert.Null(dlc);
    }

    [Fact]
    public void Gog_info_file_names_the_primary_play_task()
    {
        var json = """
            { "gameId": "1", "playTasks": [
                { "isPrimary": false, "path": "manual.pdf" },
                { "isPrimary": true, "path": "bin\\game.exe", "arguments": "-gog" } ] }
            """;

        var task = GogSource.ParsePrimaryTask(json, @"D:\G");

        Assert.NotNull(task);
        Assert.Equal(Path.Combine(@"D:\G", @"bin\game.exe"), task.Value.Path);
        Assert.Equal("-gog", task.Value.Arguments);
    }
}

public sealed class StoreImporterTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _games;
    private readonly TempDir _dir = new();

    public StoreImporterTests() => _games = new GameRepository(_db);

    public void Dispose()
    {
        _dir.Dispose();
        _db.Dispose();
    }

    private sealed class FakeSource(SourceStore store, params StoreGame[] found) : IStoreSource
    {
        public SourceStore Store => store;
        public IReadOnlyList<StoreGame> Discover() => found;
    }

    private StoreGame SteamGame(string id, string name, string folder, bool withExe = true)
    {
        var path = Path.Combine(_dir.Path, folder);
        Directory.CreateDirectory(path);
        var exe = withExe ? _dir.Exe(Path.Combine(folder, "game.exe")) : null;
        return new StoreGame(SourceStore.Steam, id, name, path, exe, true);
    }

    [Fact]
    public async Task New_store_games_are_added_and_a_second_import_adds_nothing()
    {
        var importer = new StoreImporter(_games, [new FakeSource(SourceStore.Steam, SteamGame("10", "Celeste", "Celeste"))]);

        var first = await importer.ImportAsync();
        var second = await importer.ImportAsync();

        Assert.Equal(1, first.Added);
        Assert.Equal(0, second.Added);
        var game = Assert.Single(await _games.ListAsync(new GameQuery()));
        Assert.Equal(SourceStore.Steam, game.SourceStore);
        Assert.Equal("10", game.SourceId);
        Assert.True(game.IsInstalled);
        Assert.False(game.NeedsExecutableCheck);
    }

    [Fact]
    public async Task A_folder_game_in_the_same_folder_is_linked_not_duplicated()
    {
        var steam = SteamGame("10", "Celeste", "celeste_folder");
        var scanned = new Game { Name = "Celeste Folder", SourceStore = SourceStore.Folder, SourceId = steam.InstallPath, InstallPath = steam.InstallPath, IsInstalled = true };
        scanned.Tags = ["favourite-tag"];
        await _games.AddAsync(scanned);

        var result = await new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam)]).ImportAsync();

        Assert.Equal(0, result.Added);
        Assert.Equal(1, result.Linked);
        var game = Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
        Assert.Equal(SourceStore.Steam, game.SourceStore);
        Assert.Equal("10", game.SourceId);
        Assert.Equal("Celeste", game.Name);
        Assert.Equal(["favourite-tag"], game.Tags);
        Assert.Equal(steam.Executable, game.ExecutablePath);
    }

    [Fact]
    public async Task Your_edited_name_and_online_names_are_not_replaced_by_the_store_name()
    {
        var steam = SteamGame("10", "Celeste", "c1");
        var edited = new Game { Name = "My Name", SourceStore = SourceStore.Steam, SourceId = "10", InstallPath = steam.InstallPath };
        edited.MarkOverridden(Game.Fields.Name);
        await _games.AddAsync(edited);

        await new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam)]).ImportAsync();

        Assert.Equal("My Name", (await _games.GetAsync(edited.Id))!.Name);

        var steam2 = SteamGame("11", "Hades", "c2");
        var matched = new Game { Name = "Hades (IGDB)", SourceStore = SourceStore.Steam, SourceId = "11", InstallPath = steam2.InstallPath, MetadataSource = MetadataSourceKind.Igdb };
        await _games.AddAsync(matched);

        await new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam2)]).ImportAsync();

        Assert.Equal("Hades (IGDB)", (await _games.GetAsync(matched.Id))!.Name);
    }

    [Fact]
    public async Task A_removed_game_stays_removed()
    {
        var steam = SteamGame("10", "Celeste", "c1");
        var importer = new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam)]);
        await importer.ImportAsync();
        var game = (await _games.ListAsync(new GameQuery())).Single();
        game.IsRemoved = true;
        await _games.UpdateAsync(game);

        var again = await importer.ImportAsync();

        Assert.Equal(0, again.Added);
        Assert.Empty(await _games.ListAsync(new GameQuery()));
    }

    [Fact]
    public async Task A_game_without_a_known_program_is_flagged_for_a_check()
    {
        var steam = SteamGame("10", "Celeste", "c1", withExe: false);

        await new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam)]).ImportAsync();

        var game = (await _games.ListAsync(new GameQuery())).Single();
        Assert.True(game.NeedsExecutableCheck);
    }

    [Fact]
    public async Task The_folder_scan_does_not_add_a_game_the_store_import_already_owns()
    {
        var steam = SteamGame("10", "Celeste", "Celeste");
        await new StoreImporter(_games, [new FakeSource(SourceStore.Steam, steam)]).ImportAsync();
        var locations = new ScanLocationRepository(_db);
        await locations.AddAsync(_dir.Path);

        var scan = await new LibraryScanner(_games, locations).ScanAsync();

        Assert.Equal(0, scan.Added);
        Assert.Single(await _games.ListAsync(new GameQuery(IncludeAll: true)));
    }

    [Fact]
    public async Task One_broken_store_does_not_stop_the_others()
    {
        var good = new FakeSource(SourceStore.Epic, new StoreGame(SourceStore.Epic, "e1", "Good", _dir.Path, null));
        var importer = new StoreImporter(_games, [new BrokenSource(), good]);

        var result = await importer.ImportAsync();

        Assert.Equal(1, result.Added);
    }

    private sealed class BrokenSource : IStoreSource
    {
        public SourceStore Store => SourceStore.Gog;
        public IReadOnlyList<StoreGame> Discover() => throw new IOException("locked");
    }
}
