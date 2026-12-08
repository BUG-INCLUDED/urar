using Urar.Application.Artwork;

namespace Urar.Data;

public sealed class ArtworkStore(string rootDirectory) : IArtworkStore
{
    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "artwork");

    public async Task<string> ImportAsync(Guid gameId, ArtworkKind kind, string sourcePath, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var folder = Path.Combine(rootDirectory, gameId.ToString("N"));
        Directory.CreateDirectory(folder);

        var target = Path.Combine(folder, $"{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}{extension}");
        await using var source = File.OpenRead(sourcePath);
        await using var destination = File.Create(target);
        await source.CopyToAsync(destination, ct);
        return target;
    }
}
