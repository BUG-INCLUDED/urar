using Microsoft.EntityFrameworkCore;

namespace Urar.Data;

public sealed class UrarDbContextFactory(DbContextOptions<UrarDbContext> options) : IDbContextFactory<UrarDbContext>
{
    public UrarDbContext CreateDbContext() => new(options);
}

public static class UrarDatabase
{
    /// <summary>%LOCALAPPDATA%\UrarData on Windows.</summary>
    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UrarData");

    public static string DefaultDatabasePath => Path.Combine(DefaultDirectory, "library.db");

    public static IDbContextFactory<UrarDbContext> CreateFactory(string databasePath)
    {
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var options = new DbContextOptionsBuilder<UrarDbContext>()
            .UseSqlite($"Data Source={databasePath}")
            .Options;
        return new UrarDbContextFactory(options);
    }

    /// <summary>Creates the schema if needed and switches the database to WAL mode.</summary>
    public static async Task InitializeAsync(IDbContextFactory<UrarDbContext> factory, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Database.EnsureCreatedAsync(ct);
        await UpgradeSchemaAsync(factory, ct);
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }

    private static readonly (string Column, string Definition)[] GameColumns =
    [
        ("IsHidden", "INTEGER NOT NULL DEFAULT 0"),
        ("IsRemoved", "INTEGER NOT NULL DEFAULT 0"),
        ("NeedsExecutableCheck", "INTEGER NOT NULL DEFAULT 0"),
        ("FieldPins", "TEXT NOT NULL DEFAULT '[]'"),
        ("FieldSources", "TEXT NOT NULL DEFAULT '[]'"),
    ];

    /// <summary>
    /// Adds columns that newer versions need to a database created by an older version.
    /// A stand-in until real EF migrations replace it.
    /// </summary>
    public static async Task UpgradeSchemaAsync(IDbContextFactory<UrarDbContext> factory, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
#pragma warning disable EF1002 // Column names are constants in this file, never user input.
        foreach (var (column, definition) in GameColumns)
        {
            var present = await db.Database
                .SqlQueryRaw<int>($"SELECT COUNT(*) AS Value FROM pragma_table_info('Games') WHERE name = '{column}'")
                .SingleAsync(ct);
            if (present == 0)
            {
                await db.Database.ExecuteSqlRawAsync($"ALTER TABLE \"Games\" ADD COLUMN \"{column}\" {definition}", ct);
            }
        }
#pragma warning restore EF1002

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "MetadataSnapshots" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_MetadataSnapshots" PRIMARY KEY,
                "GameId" TEXT NOT NULL,
                "SourceId" TEXT NOT NULL,
                "ExternalId" TEXT NOT NULL,
                "Json" TEXT NOT NULL,
                "FetchedAtUtc" TEXT NOT NULL,
                CONSTRAINT "FK_MetadataSnapshots_Games_GameId" FOREIGN KEY ("GameId") REFERENCES "Games" ("Id") ON DELETE CASCADE
            )
            """, ct);
        await db.Database.ExecuteSqlRawAsync(
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MetadataSnapshots_GameId_SourceId\" ON \"MetadataSnapshots\" (\"GameId\", \"SourceId\")", ct);
    }
}
