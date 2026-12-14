#pragma warning disable EF1002 // The SQL in these tests is built from constants, never from user input.
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class MigrationTests : IDisposable
{
    private readonly TempDir _dir = new();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        _dir.Dispose();
    }

    private string Db(string name = "library.db") => System.IO.Path.Combine(_dir.Path, name);

    private static async Task<List<string>> ColumnsAsync(IDbContextFactory<UrarDbContext> factory, string table)
    {
        await using var db = factory.CreateDbContext();
        return await db.Database.SqlQueryRaw<string>($"SELECT name AS Value FROM pragma_table_info('{table}') ORDER BY name").ToListAsync();
    }

    [Fact]
    public async Task A_new_database_is_stamped_with_the_latest_version()
    {
        var factory = UrarDatabase.CreateFactory(Db());
        await UrarDatabase.InitializeAsync(factory);

        Assert.Equal(SchemaMigrations.Latest, await UrarDatabase.GetVersionAsync(factory));
    }

    [Fact]
    public async Task Running_initialize_twice_changes_nothing()
    {
        var factory = UrarDatabase.CreateFactory(Db());
        await UrarDatabase.InitializeAsync(factory);
        await UrarDatabase.InitializeAsync(factory);

        Assert.Equal(SchemaMigrations.Latest, await UrarDatabase.GetVersionAsync(factory));
    }

    [Fact]
    public async Task An_old_database_ends_up_with_the_same_columns_as_a_new_one()
    {
        var fresh = UrarDatabase.CreateFactory(Db("fresh.db"));
        await UrarDatabase.InitializeAsync(fresh);

        // An alpha-era library: created before these columns and this table existed, and never stamped.
        var old = UrarDatabase.CreateFactory(Db("old.db"));
        await UrarDatabase.InitializeAsync(old);
        await using (var db = old.CreateDbContext())
        {
            foreach (var column in new[] { "IsHidden", "IsRemoved", "NeedsExecutableCheck", "FieldPins", "FieldSources" })
            {
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE Games DROP COLUMN {column}");
            }

            await db.Database.ExecuteSqlRawAsync("DROP TABLE MetadataSnapshots");
            await db.Database.ExecuteSqlRawAsync("PRAGMA user_version = 0");
        }

        await UrarDatabase.InitializeAsync(old);

        Assert.Equal(await ColumnsAsync(fresh, "Games"), await ColumnsAsync(old, "Games"));
        Assert.Equal(await ColumnsAsync(fresh, "MetadataSnapshots"), await ColumnsAsync(old, "MetadataSnapshots"));
        Assert.Equal(SchemaMigrations.Latest, await UrarDatabase.GetVersionAsync(old));
    }

    [Fact]
    public async Task Upgrading_keeps_the_games_and_makes_a_copy_first()
    {
        var factory = UrarDatabase.CreateFactory(Db());
        await UrarDatabase.InitializeAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            db.Games.Add(new Game { Name = "Keep me" });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Games DROP COLUMN IsHidden");
            await db.Database.ExecuteSqlRawAsync("PRAGMA user_version = 0");
        }

        var backups = System.IO.Path.Combine(_dir.Path, "backups");
        await UrarDatabase.InitializeAsync(factory, backupDirectory: backups);

        await using (var db = factory.CreateDbContext())
        {
            Assert.Equal(["Keep me"], await db.Games.Select(g => g.Name).ToListAsync());
        }

        Assert.Single(Directory.GetFiles(backups, "library-before-v*.db"));
    }

    [Fact]
    public async Task A_library_from_a_newer_urar_is_refused_and_left_alone()
    {
        var factory = UrarDatabase.CreateFactory(Db());
        await UrarDatabase.InitializeAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            await db.Database.ExecuteSqlRawAsync($"PRAGMA user_version = {SchemaMigrations.Latest + 1}");
        }

        await Assert.ThrowsAsync<DatabaseTooNewException>(() => UrarDatabase.InitializeAsync(factory));
        Assert.Equal(SchemaMigrations.Latest + 1, await UrarDatabase.GetVersionAsync(factory));
    }

    [Fact]
    public void Migration_numbers_are_in_order_without_gaps()
    {
        Assert.Equal(Enumerable.Range(1, SchemaMigrations.All.Count), SchemaMigrations.All.Select(m => m.Version));
    }
}
