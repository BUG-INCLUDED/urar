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

    private static List<string>? Names(JsonElement data, string property) =>
        data.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(e => e.GetString()).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).ToList()
            : null;

    private static List<string>? GenreNames(JsonElement data) =>
        data.TryGetProperty("genres", out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray().Select(e => e.TryGetProperty("description", out var d) ? d.GetString() : null).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).ToList()
            : null;

    private static bool HasItems(JsonElement data, string property) =>
        data.TryGetProperty(property, out var list) && list.ValueKind == JsonValueKind.Array && list.GetArrayLength() > 0;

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
        int? cents = null;
        if (data.TryGetProperty("is_free", out var free) && free.ValueKind == JsonValueKind.True)
        {
            price = "Free";
            cents = 0;
        }
        else if (data.TryGetProperty("price_overview", out var p))
        {
            price = p.TryGetProperty("final_formatted", out var f) ? f.GetString() : null;
            cents = p.TryGetProperty("final", out var c) && c.TryGetInt32(out var value) ? value : null;
        }

        DateOnly? released = null;
        if (data.TryGetProperty("release_date", out var rd) && rd.TryGetProperty("date", out var text)
            && DateTime.TryParse(text.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
        {
            released = DateOnly.FromDateTime(parsed);
        }

        var name = data.TryGetProperty("name", out var nm) ? nm.GetString() : null;
        var type = data.TryGetProperty("type", out var ty) ? ty.GetString() : null;
        var fullGame = data.TryGetProperty("fullgame", out var fg) && fg.ValueKind == JsonValueKind.Object && fg.TryGetProperty("name", out var fgn) ? fgn.GetString() : null;
        var soon = data.TryGetProperty("release_date", out var rel) && rel.TryGetProperty("coming_soon", out var cs) && cs.ValueKind == JsonValueKind.True;

        var canBuy = price is not null || HasItems(data, "packages") || HasItems(data, "package_groups");

        return new StoreCard(description, image, price, cents, released, name, type, fullGame, soon, !canBuy, Names(data, "developers"), Names(data, "publishers"), GenreNames(data));
    }
}
