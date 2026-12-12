using System.Text.Json;
using Urar.Application.Discover;

namespace Urar.Data.Discover;

/// <summary>Remembers the last Discover run and which recommendations the user waved away, in the data folder.</summary>
public sealed class DiscoverStore(string directory) : IDiscoverStore
{
    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "discover");

    private string ResultPath => Path.Combine(directory, "recommendations.json");
    private string DismissedPath => Path.Combine(directory, "dismissed.json");

    public DiscoverResult? Load() => Read<DiscoverResult>(ResultPath);

    public void Save(DiscoverResult result) => Write(ResultPath, result);

    public HashSet<string> LoadDismissed() => Read<string[]>(DismissedPath) is { } keys ? [.. keys] : [];

    public void SaveDismissed(IReadOnlyCollection<string> keys) => Write(DismissedPath, keys.ToArray());

    private static T? Read<T>(string path) where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Write<T>(string path, T value)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, JsonSerializer.Serialize(value));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Discover is a convenience: a failed save just means it runs again next time.
        }
    }
}

/// <summary>Saves the pictures of recommendations next to the remembered run.</summary>
public sealed class DiscoverImages(HttpClient http, string directory) : IDiscoverImages
{
    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "discover", "pictures");

    public async Task<string?> DownloadAsync(string key, string url, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            return null;
        }

        try
        {
            var safe = new string(key.Where(char.IsLetterOrDigit).ToArray());
            var file = Path.Combine(directory, safe + ".jpg");
            if (File.Exists(file))
            {
                return file;
            }

            Directory.CreateDirectory(directory);
            var bytes = await http.GetByteArrayAsync(uri, ct);
            await File.WriteAllBytesAsync(file, bytes, ct);
            return file;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }
}
