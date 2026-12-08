using Microsoft.EntityFrameworkCore;
using Urar.Application.Library;
using Urar.Domain.Library;

namespace Urar.Data;

public sealed class ScanLocationRepository(IDbContextFactory<UrarDbContext> factory) : IScanLocationRepository
{
    public async Task<IReadOnlyList<ScanLocation>> ListAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var all = await db.ScanLocations.AsNoTracking().ToListAsync(ct);
        return all.OrderBy(l => l.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public async Task<ScanLocation> AddAsync(string path, CancellationToken ct = default)
    {
        var normalized = Normalize(path);
        await using var db = await factory.CreateDbContextAsync(ct);

        var existing = (await db.ScanLocations.AsNoTracking().ToListAsync(ct))
            .FirstOrDefault(l => string.Equals(l.Path, normalized, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            return existing;
        }

        var location = new ScanLocation { Path = normalized };
        db.ScanLocations.Add(location);
        await db.SaveChangesAsync(ct);
        return location;
    }

    public async Task UpdateAsync(ScanLocation location, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.ScanLocations.Update(location);
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.ScanLocations.Where(l => l.Id == id).ExecuteDeleteAsync(ct);
    }

    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path.Trim());
        var root = Path.GetPathRoot(full) ?? string.Empty;
        return full.Length > root.Length
            ? full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            : full;
    }
}
