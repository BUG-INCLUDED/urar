using Urar.Application.Artwork;

namespace Urar.Data;

public sealed class ArtworkStore(string rootDirectory, HttpClient? http = null) : IArtworkStore
{
    private static readonly HttpClient SharedClient = Network.CreateClient(TimeSpan.FromSeconds(30));

    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "artwork");

    public async Task<string> ImportAsync(Guid gameId, ArtworkKind kind, string sourcePath, CancellationToken ct = default)
    {
        var extension = Path.GetExtension(sourcePath).ToLowerInvariant();
        var folder = GameFolder(gameId);

        var target = Path.Combine(folder, $"{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}{extension}");
        await using var source = File.OpenRead(sourcePath);
        await using var destination = File.Create(target);
        await source.CopyToAsync(destination, ct);
        return target;
    }

    public async Task<string> DownloadAsync(Guid gameId, ArtworkKind kind, string url, int slot = 0, CancellationToken ct = default)
    {
        var client = http ?? SharedClient;
        var bytes = await client.GetByteArrayAsync(url, ct);

        var extension = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
        if (extension.Length == 0 || extension.Length > 5)
        {
            extension = ".jpg";
        }

        var folder = GameFolder(gameId);
        var prefix = $"{kind.ToString().ToLowerInvariant()}-fetched-{slot}-";
        var target = Path.Combine(folder, $"{prefix}{Guid.NewGuid():N}{extension}");
        await File.WriteAllBytesAsync(target, bytes, ct);

        // Only the previous download of this kind and slot goes. Pictures the user picked are never touched.
        foreach (var old in Directory.EnumerateFiles(folder, prefix + "*").Where(f => f != target))
        {
            try
            {
                File.Delete(old);
            }
            catch (IOException)
            {
                // Leftover files are harmless.
            }
        }

        return target;
    }

    private string GameFolder(Guid gameId)
    {
        var folder = Path.Combine(rootDirectory, gameId.ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
