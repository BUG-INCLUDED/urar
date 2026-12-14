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
}
