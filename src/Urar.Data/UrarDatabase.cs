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
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);
    }
}
