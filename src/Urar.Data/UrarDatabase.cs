using Microsoft.Data.Sqlite;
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

    /// <summary>Copies of the library made automatically before an upgrade or a restore.</summary>
    public static string DefaultBackupDirectory => Path.Combine(DefaultDirectory, "backups");

    public static IDbContextFactory<UrarDbContext> CreateFactory(string databasePath)
    {
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var options = new DbContextOptionsBuilder<UrarDbContext>()
            .UseSqlite($"Data Source={databasePath};Foreign Keys=True;Default Timeout=10")
            .Options;
        return new UrarDbContextFactory(options);
    }

    /// <summary>
    /// Opens the library: a new database is created from the current model and stamped with the latest version; an existing
    /// one is copied to <paramref name="backupDirectory"/> and upgraded step by step. A library from a newer URAR is refused.
    /// </summary>
    public static async Task InitializeAsync(IDbContextFactory<UrarDbContext> factory, CancellationToken ct = default, string? backupDirectory = null)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        try
        {
            if (await HasGamesTableAsync(db, ct))
            {
                await EnsureHealthyAsync(db, ct);
                await UpgradeAsync(factory, backupDirectory, ct);
            }
            else
            {
                await db.Database.EnsureCreatedAsync(ct);
                await SetVersionAsync(db, SchemaMigrations.Latest, ct);
            }
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is 11 or 26)
        {
            // SQLITE_CORRUPT and SQLITE_NOTADB.
            throw new DatabaseDamagedException(backupDirectory, ex);
        }

        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }

    /// <summary>A fast check at start-up that the file is not damaged. A damaged library is never opened or changed.</summary>
    private static async Task EnsureHealthyAsync(UrarDbContext db, CancellationToken ct)
    {
        var rows = await db.Database.SqlQueryRaw<string>("SELECT quick_check AS Value FROM pragma_quick_check").ToListAsync(ct);
        if (rows.Count != 1 || rows[0] != "ok")
        {
            throw new DatabaseDamagedException(null, null);
        }
    }

    /// <summary>Runs the upgrade steps an existing database has not seen. Safe to call again.</summary>
    public static Task UpgradeSchemaAsync(IDbContextFactory<UrarDbContext> factory, CancellationToken ct = default) =>
        UpgradeAsync(factory, null, ct);

    public static async Task<int> GetVersionAsync(IDbContextFactory<UrarDbContext> factory, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await GetVersionAsync(db, ct);
    }

    private static async Task UpgradeAsync(IDbContextFactory<UrarDbContext> factory, string? backupDirectory, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var version = await GetVersionAsync(db, ct);
        if (version > SchemaMigrations.Latest)
        {
            throw new DatabaseTooNewException(version, SchemaMigrations.Latest);
        }

        if (version == SchemaMigrations.Latest)
        {
            return;
        }

        string? backup = null;
        if (backupDirectory is not null)
        {
            backup = await CopyToAsync(db, backupDirectory, $"library-before-v{SchemaMigrations.Latest}", ct);
        }

        foreach (var step in SchemaMigrations.All.Where(m => m.Version > version))
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            try
            {
                await step.Apply(db, ct);
                await SetVersionAsync(db, step.Version, ct);
                await transaction.CommitAsync(ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                throw new DatabaseUpgradeException($"Could not upgrade your library at step {step.Version} ({step.Name}). Nothing was changed.", backup, ex);
            }
        }
    }

    /// <summary>
    /// A consistent copy of the whole database in one file, made while it is open. Keeps the newest five automatic copies.
    /// Returns the new file's path.
    /// </summary>
    public static async Task<string> CopyToAsync(UrarDbContext db, string directory, string namePrefix, CancellationToken ct = default)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"{namePrefix}-{DateTime.UtcNow:yyyyMMdd-HHmmss}.db");
        await VacuumIntoAsync(db, path, ct);
        foreach (var old in new DirectoryInfo(directory).GetFiles("library-*.db").OrderByDescending(f => f.LastWriteTimeUtc).Skip(5))
        {
            try
            {
                old.Delete();
            }
            catch (IOException)
            {
                // An old copy that cannot be deleted is harmless.
            }
        }

        return path;
    }

    /// <summary>Writes a standalone copy of the open database to <paramref name="path"/> (which must not exist).</summary>
    public static async Task VacuumIntoAsync(UrarDbContext db, string path, CancellationToken ct = default)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"VACUUM INTO '{path.Replace("'", "''", StringComparison.Ordinal)}'";
            await command.ExecuteNonQueryAsync(ct);
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    private static async Task<bool> HasGamesTableAsync(UrarDbContext db, CancellationToken ct) =>
        await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = 'Games'").SingleAsync(ct) > 0;

    private static Task<int> GetVersionAsync(UrarDbContext db, CancellationToken ct) =>
        db.Database.SqlQueryRaw<int>("SELECT user_version AS Value FROM pragma_user_version").SingleAsync(ct);

    private static Task SetVersionAsync(UrarDbContext db, int version, CancellationToken ct)
    {
#pragma warning disable EF1002 // A number, never user input; PRAGMA cannot take a parameter.
        return db.Database.ExecuteSqlRawAsync($"PRAGMA user_version = {version}", ct);
#pragma warning restore EF1002
    }
}
