using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Urar.Data;

namespace Urar.Tests;

/// <summary>An in-memory SQLite database that lives as long as this object.</summary>
internal sealed class TestDbFactory : IDbContextFactory<UrarDbContext>, IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<UrarDbContext> _options;

    public TestDbFactory()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<UrarDbContext>().UseSqlite(_connection).Options;
        using var db = new UrarDbContext(_options);
        db.Database.EnsureCreated();
    }

    public UrarDbContext CreateDbContext() => new(_options);

    public void Dispose() => _connection.Dispose();
}
