using Urar.Domain.Library;

namespace Urar.Application.Library;

public interface IScanLocationRepository
{
    Task<IReadOnlyList<ScanLocation>> ListAsync(CancellationToken ct = default);

    /// <summary>Adds a folder. Adding one that is already there returns the existing entry.</summary>
    Task<ScanLocation> AddAsync(string path, CancellationToken ct = default);

    Task UpdateAsync(ScanLocation location, CancellationToken ct = default);
    Task RemoveAsync(Guid id, CancellationToken ct = default);
}
