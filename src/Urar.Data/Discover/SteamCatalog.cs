using System.Net;
using System.Text.Json;
using Urar.Application.Discover;

namespace Urar.Data.Discover;

/// <summary>
/// The one shared copy of Steam's store data. The list of every Steam app is downloaded once a week and indexed by name;
/// each app's store page is fetched once per country and kept on disk for 14 days. One gate paces every request.
/// </summary>
public sealed class SteamCatalog(HttpClient http, IStoreRegion region, string directory) : ISteamCatalog, ISteamStoreCards
{
    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "steam");

    public static readonly TimeSpan ListMaxAge = TimeSpan.FromDays(7);
    public static readonly TimeSpan DetailsMaxAge = TimeSpan.FromDays(14);
    private static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(350);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SemaphoreSlim _loading = new(1, 1);
    private DateTime _last;
    private DateTime _blockedUntil;
    private Dictionary<string, List<StoreCandidate>>? _index;

    private string ListPath => Path.Combine(directory, "apps.json");

    public async Task<IReadOnlyList<StoreCandidate>> FindAsync(string name, CancellationToken ct = default)
    {
        var index = await LoadIndexAsync(ct);
        var found = new Dictionary<string, StoreCandidate>();
        foreach (var key in StoreRules.NameKeys(name))
        {
            if (index.TryGetValue(key, out var list))
            {
                foreach (var c in list)
                {
                    found.TryAdd(c.Id, c);
                }
            }
        }

        return found.Values.ToList();
    }

    public async Task<string?> DetailsJsonAsync(string appId, CancellationToken ct = default)
    {
        if (!appId.All(char.IsDigit) || appId.Length == 0)
        {
            return null;
        }

        var cc = await region.CountryAsync(ct);
        var path = Path.Combine(directory, "details", cc, appId + ".json");
        try
        {
            if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < DetailsMaxAge)
            {
                return await File.ReadAllTextAsync(path, ct);
            }
        }
        catch (IOException)
        {
            // Fetch it again below.
        }

        var json = await FetchAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&l=english&cc={cc}", ct);
        if (json is null)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, json, ct);
        }
        catch (IOException)
        {
            // Not cached; still usable now.
        }

        return json;
    }

    public async Task<StoreCard?> GetAsync(string appId, CancellationToken ct = default)
    {
        var json = await DetailsJsonAsync(appId, ct);
        if (json is null)
        {
            return null;
        }

        try
        {
            return SteamStoreCards.Parse(json, appId);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task<string?> FetchAsync(string url, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (DateTime.UtcNow < _blockedUntil)
            {
                return null;
            }

            var wait = Gap - (DateTime.UtcNow - _last);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct);
            }

            try
            {
                using var response = await http.GetAsync(url, ct);
                _last = DateTime.UtcNow;
                if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden)
                {
                    _blockedUntil = DateTime.UtcNow.AddMinutes(3);
                    return null;
                }

                return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : null;
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
            {
                return null;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<Dictionary<string, List<StoreCandidate>>> LoadIndexAsync(CancellationToken ct)
    {
        if (_index is not null)
        {
            return _index;
        }

        await _loading.WaitAsync(ct);
        try
        {
            if (_index is not null)
            {
                return _index;
            }

            var apps = ReadList(fresh: true);
            if (apps is null)
            {
                apps = await DownloadListAsync(ct) ?? ReadList(fresh: false) ?? [];
            }

            return _index = BuildIndex(apps);
        }
        finally
        {
            _loading.Release();
        }
    }

    private List<StoreCandidate>? ReadList(bool fresh)
    {
        try
        {
            if (!File.Exists(ListPath) || (fresh && DateTime.UtcNow - File.GetLastWriteTimeUtc(ListPath) > ListMaxAge))
            {
                return null;
            }

            return ParseSavedList(File.ReadAllText(ListPath));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    private async Task<List<StoreCandidate>?> DownloadListAsync(CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync("https://api.steampowered.com/ISteamApps/GetAppList/v2/", ct);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var apps = ParseAppList(await response.Content.ReadAsStringAsync(ct));
            if (apps.Count == 0)
            {
                return null;
            }

            Directory.CreateDirectory(directory);
            await File.WriteAllTextAsync(ListPath, JsonSerializer.Serialize(apps.Select(a => new[] { a.Id, a.Name })), ct);
            return apps;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }

    public static List<StoreCandidate> ParseAppList(string json)
    {
        var apps = new List<StoreCandidate>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("applist", out var list) || !list.TryGetProperty("apps", out var items) || items.ValueKind != JsonValueKind.Array)
        {
            return apps;
        }

        foreach (var app in items.EnumerateArray())
        {
            var name = app.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name) || !app.TryGetProperty("appid", out var id) || !id.TryGetInt64(out var value))
            {
                continue;
            }

            apps.Add(new StoreCandidate(value.ToString(System.Globalization.CultureInfo.InvariantCulture), name));
        }

        return apps;
    }

    private static List<StoreCandidate> ParseSavedList(string json) =>
        (JsonSerializer.Deserialize<string[][]>(json) ?? []).Where(p => p.Length == 2).Select(p => new StoreCandidate(p[0], p[1])).ToList();

    public static Dictionary<string, List<StoreCandidate>> BuildIndex(IEnumerable<StoreCandidate> apps)
    {
        var index = new Dictionary<string, List<StoreCandidate>>();
        foreach (var app in apps)
        {
            foreach (var key in StoreRules.NameKeys(app.Name))
            {
                if (!index.TryGetValue(key, out var list))
                {
                    index[key] = list = [];
                }

                list.Add(app);
            }
        }

        return index;
    }
}
