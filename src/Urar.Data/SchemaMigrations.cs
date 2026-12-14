using Microsoft.EntityFrameworkCore;

namespace Urar.Data;

/// <summary>One numbered step that brings an older library database up to date.</summary>
public sealed record SchemaMigration(int Version, string Name, Func<UrarDbContext, CancellationToken, Task> Apply);

/// <summary>
/// Every change to the database after the first alpha, in order. A new database is created from the current model and
/// stamped with the latest number; an existing one runs the steps it has not seen. Adding a column or table means adding
/// a step here, and the schema test fails when a step is forgotten.
/// </summary>
public static class SchemaMigrations
{
    private static readonly (string Column, string Definition)[] GameColumns =
    [
        ("IsHidden", "INTEGER NOT NULL DEFAULT 0"),
        ("IsRemoved", "INTEGER NOT NULL DEFAULT 0"),
        ("NeedsExecutableCheck", "INTEGER NOT NULL DEFAULT 0"),
        ("FieldPins", "TEXT NOT NULL DEFAULT '[]'"),
        ("FieldSources", "TEXT NOT NULL DEFAULT '[]'"),
    ];

    public static IReadOnlyList<SchemaMigration> All { get; } =
    [
        new(1, "Columns and tables added during the alpha", AlphaChangesAsync),
    ];

    public static int Latest => All[^1].Version;

    /// <summary>Safe to run on a database that already has some or all of these changes.</summary>
    private static async Task AlphaChangesAsync(UrarDbContext db, CancellationToken ct)
    {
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

/// <summary>The library was made by a newer URAR than this one.</summary>
public sealed class DatabaseTooNewException(int found, int supported)
    : Exception($"This library was made by a newer version of URAR (database version {found}, this URAR understands up to {supported}). Update URAR to open it.");

/// <summary>An upgrade step failed. The library is unchanged, and a copy from before the upgrade may exist.</summary>
public sealed class DatabaseUpgradeException(string message, string? backupPath, Exception inner) : Exception(message, inner)
{
    public string? BackupPath { get; } = backupPath;
}

/// <summary>The library file is damaged. URAR leaves it exactly as it is.</summary>
public sealed class DatabaseDamagedException(string? backupDirectory, Exception? inner)
    : Exception("Your library file looks damaged, so URAR did not open it and changed nothing. "
        + "Copies made before upgrades may be in the backups folder inside URAR's data folder.", inner)
{
    public string? BackupDirectory { get; } = backupDirectory;
}
