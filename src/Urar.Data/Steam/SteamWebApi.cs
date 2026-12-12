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

    private async Task<string> GetAsync(string url, CancellationToken ct)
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
