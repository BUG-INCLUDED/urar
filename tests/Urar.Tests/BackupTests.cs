using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    private string P(string name) => System.IO.Path.Combine(_dir.Path, name);

    private async Task<IDbContextFactory<UrarDbContext>> LibraryWithGamesAsync(string dbName, params string[] names)
    {
        var factory = UrarDatabase.CreateFactory(P(dbName));
        await UrarDatabase.InitializeAsync(factory);
        await using var db = factory.CreateDbContext();
        foreach (var name in names)
        {
            db.Games.Add(new Game { Name = name });
        }

        await db.SaveChangesAsync();
        return factory;
    }

    private static void WriteBackup(string path, BackupInfo info, bool withDatabase = true, string? extraEntry = null)
    {
        using var stream = File.Create(path);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        using (var writer = zip.CreateEntry("manifest.json").Open())
        {
            JsonSerializer.Serialize(writer, info);
        }

        if (withDatabase)
        {
            using var db = zip.CreateEntry("library.db").Open();
            db.Write(new byte[16]);
        }

        if (extraEntry is not null)
        {
            using var extra = zip.CreateEntry(extraEntry).Open();
            extra.Write(new byte[1]);
        }
    }

    [Fact]
    public async Task A_backup_can_be_restored_into_another_place_with_games_and_artwork()
    {
        var source = await LibraryWithGamesAsync("source.db", "Metro", "Control");
        var artwork = P("artwork");
        Directory.CreateDirectory(System.IO.Path.Combine(artwork, "game1"));
        File.WriteAllText(System.IO.Path.Combine(artwork, "game1", "cover.jpg"), "picture");

        var backup = P("my.urar");
        var info = await LibraryBackup.CreateAsync(source, artwork, backup, "0.1.0");
        Assert.Equal(2, info.GameCount);
        Assert.Equal(info, LibraryBackup.ReadInfo(backup));

        var targetDb = P("target.db");
        var targetArt = P("target-artwork");
        var result = await LibraryBackup.RestoreAsync(backup, targetDb, targetArt, P("safety"));

        Assert.Null(result.SafetyCopy);
        Assert.Equal("picture", File.ReadAllText(System.IO.Path.Combine(targetArt, "game1", "cover.jpg")));
        var restored = UrarDatabase.CreateFactory(targetDb);
        await UrarDatabase.InitializeAsync(restored);
        await using var db = restored.CreateDbContext();
        Assert.Equal(["Control", "Metro"], await db.Games.Select(g => g.Name).OrderBy(n => n).ToListAsync());
    }

    [Fact]
    public async Task Restoring_over_an_existing_library_keeps_a_copy_of_it()
    {
        var source = await LibraryWithGamesAsync("source.db", "From backup");
        var backup = P("b.urar");
        await LibraryBackup.CreateAsync(source, P("none"), backup, "0.1.0");

        var current = await LibraryWithGamesAsync("current.db", "Current game");
        SqliteConnection.ClearAllPools();
        var result = await LibraryBackup.RestoreAsync(backup, P("current.db"), P("art"), P("safety"));

        Assert.NotNull(result.SafetyCopy);
        Assert.True(File.Exists(result.SafetyCopy));
        var restored = UrarDatabase.CreateFactory(P("current.db"));
        await using var db = restored.CreateDbContext();
        Assert.Equal(["From backup"], await db.Games.Select(g => g.Name).ToListAsync());

        var copy = UrarDatabase.CreateFactory(result.SafetyCopy!);
        await using var old = copy.CreateDbContext();
        Assert.Equal(["Current game"], await old.Games.Select(g => g.Name).ToListAsync());
        _ = current;
    }

    [Fact]
    public void A_backup_from_a_newer_urar_is_refused()
    {
        var path = P("new.urar");
        WriteBackup(path, new BackupInfo(LibraryBackup.Format, "9.0", SchemaMigrations.Latest + 1, DateTime.UtcNow, 1));

        var ex = Assert.Throws<BackupException>(() => LibraryBackup.ReadInfo(path));
        Assert.Contains("newer version", ex.Message);
    }

    [Fact]
    public void A_file_that_is_not_a_backup_is_refused()
    {
        var path = P("notes.urar");
        File.WriteAllText(path, "just some text");

        Assert.Throws<BackupException>(() => LibraryBackup.ReadInfo(path));
    }

    [Fact]
    public void A_backup_without_a_library_is_refused()
    {
        var path = P("empty.urar");
        WriteBackup(path, new BackupInfo(LibraryBackup.Format, "0.1.0", SchemaMigrations.Latest, DateTime.UtcNow, 0), withDatabase: false);

        Assert.Throws<BackupException>(() => LibraryBackup.ReadInfo(path));
    }

    [Fact]
    public async Task A_damaged_library_inside_a_backup_is_not_restored_and_nothing_changes()
    {
        var path = P("bad.urar");
        WriteBackup(path, new BackupInfo(LibraryBackup.Format, "0.1.0", SchemaMigrations.Latest, DateTime.UtcNow, 0));
        var current = await LibraryWithGamesAsync("current.db", "Safe");
        SqliteConnection.ClearAllPools();

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(path, P("current.db"), P("art"), P("safety")));

        await using var db = current.CreateDbContext();
        Assert.Equal(["Safe"], await db.Games.Select(g => g.Name).ToListAsync());
    }

    [Fact]
    public async Task A_path_that_climbs_out_of_the_artwork_folder_is_refused()
    {
        var source = await LibraryWithGamesAsync("source.db", "X");
        var good = P("good.urar");
        await LibraryBackup.CreateAsync(source, P("none"), good, "0.1.0");
        using (var zip = ZipFile.Open(good, ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry("artwork/../../evil.txt").Open();
            entry.Write(new byte[1]);
        }

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(good, P("t.db"), P("t-art"), P("safety")));
        Assert.False(File.Exists(P("evil.txt")));
    }

    [Fact]
    public async Task Artwork_paths_follow_the_artwork_folder_when_restored_elsewhere()
    {
        var source = await LibraryWithGamesAsync("source.db");
        var sourceArt = P("source-art");
        Directory.CreateDirectory(sourceArt);
        File.WriteAllText(System.IO.Path.Combine(sourceArt, "cover.jpg"), "picture");
        var outside = P("my-own-cover.jpg");
        await using (var db = source.CreateDbContext())
        {
            db.Games.Add(new Game
            {
                Name = "Hades",
                CoverPath = System.IO.Path.Combine(sourceArt, "cover.jpg"),
                HeroPath = outside,
                ScreenshotPaths = [System.IO.Path.Combine(sourceArt, "shot.jpg")],
            });
            await db.SaveChangesAsync();
        }

        var backup = P("paths.urar");
        await LibraryBackup.CreateAsync(source, sourceArt, backup, "0.1.0");

        var targetArt = P("other-pc-art");
        await LibraryBackup.RestoreAsync(backup, P("target.db"), targetArt, P("safety"));

        var restored = UrarDatabase.CreateFactory(P("target.db"));
        await using var check = restored.CreateDbContext();
        var game = await check.Games.SingleAsync();
        Assert.Equal(System.IO.Path.Combine(targetArt, "cover.jpg"), game.CoverPath);
        Assert.Equal(outside, game.HeroPath);
        Assert.Equal([System.IO.Path.Combine(targetArt, "shot.jpg")], game.ScreenshotPaths);
        Assert.True(File.Exists(game.CoverPath));
    }

    [Fact]
    public async Task A_library_with_a_newer_schema_inside_the_backup_is_refused()
    {
        var path = P("sneaky.urar");
        var library = P("inner.db");
        using (var connection = new SqliteConnection($"Data Source={library};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE TABLE Games (Id TEXT); PRAGMA user_version = {SchemaMigrations.Latest + 5}";
            command.ExecuteNonQuery();
        }

        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using (var writer = zip.CreateEntry("manifest.json").Open())
            {
                JsonSerializer.Serialize(writer, new BackupInfo(LibraryBackup.Format, "0.1.0", SchemaMigrations.Latest, DateTime.UtcNow, 0));
            }

            zip.CreateEntryFromFile(library, "library.db");
        }

        SqliteConnection.ClearAllPools();
        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(path, P("t.db"), P("t-art"), P("safety")));
        Assert.False(File.Exists(P("t.db")));
    }

    [Fact]
    public async Task A_restore_that_fails_while_swapping_artwork_puts_the_old_library_back()
    {
        var source = await LibraryWithGamesAsync("source.db", "From backup");
        var backup = P("fail.urar");
        await LibraryBackup.CreateAsync(source, P("none"), backup, "0.1.0");

        var current = await LibraryWithGamesAsync("current.db", "Safe");
        SqliteConnection.ClearAllPools();
        File.WriteAllText(P("art"), "a file where the artwork folder should go");

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(backup, P("current.db"), P("art"), P("safety")));

        var after = UrarDatabase.CreateFactory(P("current.db"));
        await using var db = after.CreateDbContext();
        Assert.Equal(["Safe"], await db.Games.Select(g => g.Name).ToListAsync());
        Assert.False(File.Exists(P(".restore-pending.json")));
        _ = current;
    }

    private async Task<string> GoodBackupWithArtworkAsync(string name)
    {
        var source = await LibraryWithGamesAsync(name + "-source.db", "Hades");
        var art = P(name + "-art");
        Directory.CreateDirectory(art);
        File.WriteAllBytes(System.IO.Path.Combine(art, "cover.jpg"), Enumerable.Range(0, 256).Select(i => (byte)i).ToArray());
        var backup = P(name + ".urar");
        await LibraryBackup.CreateAsync(source, art, backup, "0.1.0");
        return backup;
    }

    [Fact]
    public async Task A_file_the_checksums_do_not_list_is_refused()
    {
        var backup = await GoodBackupWithArtworkAsync("unlisted");
        using (var zip = ZipFile.Open(backup, ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry("artwork/extra.jpg").Open();
            entry.Write(new byte[4]);
        }

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety")));
        Assert.False(File.Exists(P("t.db")));
    }

    [Fact]
    public async Task A_file_that_appears_twice_is_refused()
    {
        var backup = await GoodBackupWithArtworkAsync("twice");
        using (var zip = ZipFile.Open(backup, ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry("artwork/cover.jpg").Open();
            entry.Write(new byte[4]);
        }

        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety")));
        Assert.False(File.Exists(P("t.db")));
    }

    [Fact]
    public async Task An_older_backup_without_checksums_restores_and_says_it_was_not_verified()
    {
        var backup = await GoodBackupWithArtworkAsync("older");
        using (var zip = ZipFile.Open(backup, ZipArchiveMode.Update))
        {
            zip.GetEntry("checksums.json")!.Delete();
        }

        var result = await LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety"));

        Assert.False(result.Verified);
        Assert.True(File.Exists(P("t.db")));
    }

    [Fact]
    public async Task A_backup_with_checksums_is_reported_as_verified()
    {
        var backup = await GoodBackupWithArtworkAsync("verified");

        var result = await LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety"));

        Assert.True(result.Verified);
    }

    [Fact]
    public async Task A_library_at_the_current_version_that_lacks_needed_columns_is_refused()
    {
        var path = P("thin.urar");
        var library = P("thin-inner.db");
        using (var connection = new SqliteConnection($"Data Source={library};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE TABLE Games (Id TEXT, Name TEXT); PRAGMA user_version = {SchemaMigrations.Latest}";
            command.ExecuteNonQuery();
        }

        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            using (var writer = zip.CreateEntry("manifest.json").Open())
            {
                JsonSerializer.Serialize(writer, new BackupInfo(LibraryBackup.Format, "0.1.0", SchemaMigrations.Latest, DateTime.UtcNow, 0));
            }

            zip.CreateEntryFromFile(library, "library.db");
        }

        SqliteConnection.ClearAllPools();
        await Assert.ThrowsAsync<BackupException>(() => LibraryBackup.RestoreAsync(path, P("t.db"), P("t-art"), P("safety")));
        Assert.False(File.Exists(P("t.db")));
    }

    [Fact]
    public async Task A_restored_picture_is_byte_for_byte_the_one_that_was_backed_up()
    {
        var backup = await GoodBackupWithArtworkAsync("bytes");
        var original = File.ReadAllBytes(System.IO.Path.Combine(P("bytes-art"), "cover.jpg"));

        await LibraryBackup.RestoreAsync(backup, P("t.db"), P("t-art"), P("safety"));

        Assert.Equal(original, File.ReadAllBytes(System.IO.Path.Combine(P("t-art"), "cover.jpg")));
        Assert.False(File.Exists(P(".restore-pending.json")));
    }

    [Fact]
    public async Task A_restore_cut_short_is_undone_at_the_next_start()
    {
        await LibraryWithGamesAsync("current.db", "Safe");
        SqliteConnection.ClearAllPools();
        File.Copy(P("current.db"), P("safety.db"));

        // The new library was copied in and the artwork was moved away, then the power went.
        await LibraryWithGamesAsync("other.db", "From backup");
        SqliteConnection.ClearAllPools();
        File.Copy(P("other.db"), P("current.db"), overwrite: true);
        Directory.CreateDirectory(P("art"));
        File.WriteAllText(System.IO.Path.Combine(P("art"), "new.txt"), "from the backup");
        Directory.CreateDirectory(P("art.before-restore-1"));
        File.WriteAllText(System.IO.Path.Combine(P("art.before-restore-1"), "old.txt"), "mine");
        File.WriteAllText(P(".restore-pending.json"), JsonSerializer.Serialize(new RestoreJournal(P("safety.db"), P("art.before-restore-1"))));

        Assert.True(LibraryBackup.RecoverInterruptedRestore(P("current.db"), P("art")));

        var after = UrarDatabase.CreateFactory(P("current.db"));
        await using (var db = after.CreateDbContext())
        {
            Assert.Equal(["Safe"], await db.Games.Select(g => g.Name).ToListAsync());
        }

        SqliteConnection.ClearAllPools();
        Assert.True(File.Exists(System.IO.Path.Combine(P("art"), "old.txt")));
        Assert.False(File.Exists(System.IO.Path.Combine(P("art"), "new.txt")));
        Assert.False(File.Exists(P(".restore-pending.json")));
    }

    [Fact]
    public async Task Without_a_journal_nothing_is_recovered_or_changed()
    {
        await LibraryWithGamesAsync("current.db", "Safe");
        SqliteConnection.ClearAllPools();

        Assert.False(LibraryBackup.RecoverInterruptedRestore(P("current.db"), P("art")));

        var after = UrarDatabase.CreateFactory(P("current.db"));
        await using var db = after.CreateDbContext();
        Assert.Equal(["Safe"], await db.Games.Select(g => g.Name).ToListAsync());
    }
}
