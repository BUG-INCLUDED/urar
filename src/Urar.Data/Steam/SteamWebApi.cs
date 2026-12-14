using System.Globalization;
using System.Net;
using System.Text.Json;
using Urar.Application.Steam;

namespace Urar.Data.Steam;

/// <summary>Steam's official Web API, called with the user's own key.</summary>
public sealed class SteamWebApi(HttpClient http) : ISteamWebApi
{
    public async Task<IReadOnlyList<SteamOwnedGame>> GetOwnedGamesAsync(string apiKey, string steamId, CancellationToken ct = default)
    {
        var url = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/"
            + $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId)}"
            + "&include_appinfo=1&include_played_free_games=1&format=json";

        var json = await GetAsync(url, ct);
        return ParseOwnedGames(json);
    }

    public async Task<string?> GetCountryAsync(string apiKey, string steamId, CancellationToken ct = default)
    {
        var url = "https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v2/"
            + $"?key={Uri.EscapeDataString(apiKey)}&steamids={Uri.EscapeDataString(steamId)}&format=json";
        return ParseCountry(await GetAsync(url, ct));
    }

    public static string? ParseCountry(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("response", out var response)
                && response.TryGetProperty("players", out var players) && players.ValueKind == JsonValueKind.Array
                && players.GetArrayLength() > 0 && players[0].TryGetProperty("loccountrycode", out var code))
            {
                return code.GetString();
            }
        }
        catch (JsonException)
        {
            // Not shown, or not understood: the computer's region is used instead.
        }

        return null;
    }

    public async Task<IReadOnlyList<SteamAchievement>> GetAchievementsAsync(string apiKey, string steamId, string appId, CancellationToken ct = default)
    {
        var url = "https://api.steampowered.com/ISteamUserStats/GetPlayerAchievements/v1/"
            + $"?key={Uri.EscapeDataString(apiKey)}&steamid={Uri.EscapeDataString(steamId)}"
            + $"&appid={Uri.EscapeDataString(appId)}&l=english&format=json";
        var json = await GetAsync(url, ct, readBadRequest: true);

        IReadOnlyDictionary<string, double> percents = new Dictionary<string, double>();
        try
        {
            var shares = "https://api.steampowered.com/ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2/"
                + $"?gameid={Uri.EscapeDataString(appId)}&format=json";
            percents = ParsePercentages(await GetAsync(shares, ct, readBadRequest: true));
        }
        catch (Exception ex) when (ex is SteamApiException or System.Text.Json.JsonException)
        {
            // Rarity is a bonus. The achievements are shown without it.
        }

        return ParseAchievements(json, percents);
    }

    public static IReadOnlyList<SteamAchievement> ParseAchievements(string json, IReadOnlyDictionary<string, double>? percents = null)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("playerstats", out var stats))
        {
            return [];
        }

        if (stats.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.False)
        {
            var error = stats.TryGetProperty("error", out var e) ? e.GetString() ?? string.Empty : string.Empty;
            if (error.Contains("not public", StringComparison.OrdinalIgnoreCase))
            {
                throw new SteamApiException("Your Steam profile is private. Set \"Game details\" to Public to see achievements.");
            }

            return [];
        }

        if (!stats.TryGetProperty("achievements", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<SteamAchievement>();
        foreach (var a in list.EnumerateArray())
        {
            var api = a.TryGetProperty("apiname", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            var name = a.TryGetProperty("name", out var dn) ? dn.GetString() : null;
            var description = a.TryGetProperty("description", out var d) ? d.GetString() ?? string.Empty : string.Empty;
            var unlocked = a.TryGetProperty("achieved", out var ach) && ach.ValueKind == JsonValueKind.Number && ach.GetInt32() == 1;
            DateTime? at = unlocked && a.TryGetProperty("unlocktime", out var ut) && ut.TryGetInt64(out var secs) && secs > 0
                ? DateTimeOffset.FromUnixTimeSeconds(secs).UtcDateTime
                : null;
            double? percent = percents is not null && percents.TryGetValue(api, out var p) ? p : null;
            result.Add(new SteamAchievement(api, string.IsNullOrWhiteSpace(name) ? api : name!, description, unlocked, at, percent));
        }

        return result;
    }

    public static IReadOnlyDictionary<string, double> ParsePercentages(string json)
    {
        var result = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("achievementpercentages", out var root)
            && root.TryGetProperty("achievements", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in list.EnumerateArray())
            {
                if (!a.TryGetProperty("name", out var n) || n.GetString() is not { } name || !a.TryGetProperty("percent", out var p))
                {
                    continue;
                }

                var ok = p.ValueKind == JsonValueKind.Number
                    ? p.TryGetDouble(out var v)
                    : double.TryParse(p.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
                if (ok)
                {
                    result[name] = v;
                }
            }
        }

        return result;
    }

    public static IReadOnlyList<SteamOwnedGame> ParseOwnedGames(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var response)
            || !response.TryGetProperty("games", out var games)
            || games.ValueKind != JsonValueKind.Array)
        {
            throw new SteamApiException("Steam returned no games. Set \"Game details\" on your Steam profile to Public and try again.");
        }

        var result = new List<SteamOwnedGame>();
        foreach (var g in games.EnumerateArray())
        {
            if (!g.TryGetProperty("appid", out var id))
            {
                continue;
            }

            var minutes = g.TryGetProperty("playtime_forever", out var p) && p.TryGetInt64(out var m) ? m : 0;
            DateTime? last = g.TryGetProperty("rtime_last_played", out var r) && r.TryGetInt64(out var t) && t > 0
                ? DateTimeOffset.FromUnixTimeSeconds(t).UtcDateTime
                : null;
            var name = g.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            result.Add(new SteamOwnedGame(id.GetInt64().ToString(CultureInfo.InvariantCulture), name, TimeSpan.FromMinutes(minutes), last));
        }

        return result;
    }

    private async Task<string> GetAsync(string url, CancellationToken ct, bool readBadRequest = false)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new SteamApiException("Steam rejected the key. Check it and save it again.");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new SteamApiException("Steam is busy. Try again in a few minutes.");
            }

            if (readBadRequest && response.StatusCode == HttpStatusCode.BadRequest)
            {
                // Steam answers 400 with a readable reason, such as a game that has no stats.
                return await response.Content.ReadAsStringAsync(ct);
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException)
        {
            throw new SteamApiException("Could not reach Steam. Check your connection.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new SteamApiException("Steam took too long to answer.");
        }
    }
}
