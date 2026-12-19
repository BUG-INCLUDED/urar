using Urar.Application.Artwork;
using Urar.Domain.Games;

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

        // Earlier downloads stay until PruneUnused removes them, so a failed save or an undo never finds its picture gone.
        return target;
    }

    /// <summary>
    /// Deletes downloaded pictures no game points to any more, once they are older than <paramref name="minAge"/>.
    /// Pictures the user picked are never touched. Does nothing when there are no games, in case the list failed to load.
    /// </summary>
    public static int PruneUnused(string rootDirectory, IReadOnlyCollection<Game> games, TimeSpan minAge)
    {
        if (games.Count == 0 || !Directory.Exists(rootDirectory))
        {
            return 0;
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in games)
        {
            foreach (var path in new[] { game.CoverPath, game.HeroPath, game.LogoPath, game.BackgroundPath }.Concat(game.ScreenshotPaths))
            {
                if (!string.IsNullOrWhiteSpace(path))
                {
                    used.Add(Path.GetFullPath(path));
                }
            }
        }

        var removed = 0;
        var cutoff = DateTime.UtcNow - minAge;
        foreach (var file in Directory.EnumerateFiles(rootDirectory, "*-fetched-*", SearchOption.AllDirectories))
        {
            if (used.Contains(Path.GetFullPath(file)) || File.GetLastWriteTimeUtc(file) > cutoff)
            {
                continue;
            }

            try
            {
                File.Delete(file);
                removed++;
            }
            catch (IOException)
            {
                // Leftover files are harmless.
            }
        }

        return removed;
    }

    private string GameFolder(Guid gameId)
    {
        var folder = Path.Combine(rootDirectory, gameId.ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }
}
