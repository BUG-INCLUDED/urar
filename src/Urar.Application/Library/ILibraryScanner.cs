namespace Urar.Application.Library;

public sealed record ScanResult(int Added, int Restored, int MarkedMissing);

public interface ILibraryScanner
{
    /// <summary>Looks through every enabled scan location and updates the library. Never deletes games.</summary>
    Task<ScanResult> ScanAsync(CancellationToken ct = default);
}
