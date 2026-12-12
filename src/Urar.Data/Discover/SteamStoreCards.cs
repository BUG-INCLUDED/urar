using System.Text.Json;
using Urar.Application.Discover;

namespace Urar.Data.Discover;

/// <summary>Steam's public store page data for one game: a short description, its picture and price. No key.</summary>
public sealed class SteamStoreCards(HttpClient http) : ISteamStoreCards
{
    public async Task<StoreCard?> GetAsync(string appId, CancellationToken ct = default)
    {
        try
        {
            var json = await http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={Uri.EscapeDataString(appId)}&l=english", ct);
            await Task.Delay(TimeSpan.FromMilliseconds(350), ct);
            return Parse(json, appId);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }

    public static StoreCard? Parse(string json, string appId)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var entry)
            || !entry.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True
            || !entry.TryGetProperty("data", out var data))
        {
            return null;
        }

        var description = data.TryGetProperty("short_description", out var d) ? d.GetString() : null;
        var image = data.TryGetProperty("header_image", out var h) ? h.GetString() : null;
        string? price = null;
        if (data.TryGetProperty("is_free", out var free) && free.ValueKind == JsonValueKind.True)
        {
            price = "Free";
        }
        else if (data.TryGetProperty("price_overview", out var p) && p.TryGetProperty("final_formatted", out var f))
        {
            price = f.GetString();
        }

        return new StoreCard(description, image, price);
    }
}
