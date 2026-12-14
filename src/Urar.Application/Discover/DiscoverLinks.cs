namespace Urar.Application.Discover;

/// <summary>Store links, built only from what a store really told us.</summary>
public static class DiscoverLinks
{
    /// <summary>Wikidata writes a GOG id as "game/downwell"; the store address wants just "downwell".</summary>
    public static string? GogSlug(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var slug = value.Trim().TrimEnd('/');
        slug = slug[(slug.LastIndexOf('/') + 1)..];
        return slug.Length > 0 ? slug : null;
    }

    public static string Gog(string slug) => $"https://www.gog.com/en/game/{Uri.EscapeDataString(GogSlug(slug) ?? slug)}";

    /// <summary>The tall store cover (600x900) Steam keeps for most games.</summary>
    public static string SteamCover(string appId) => $"https://cdn.cloudflare.steamstatic.com/steam/apps/{Uri.EscapeDataString(appId)}/library_600x900.jpg";

    public static string Steam(string appId) => $"https://store.steampowered.com/app/{Uri.EscapeDataString(appId)}";

    /// <summary>Epic's own store search for a game. A search, not a confirmed listing.</summary>
    public static string EpicSearch(string name) => $"https://store.epicgames.com/en-US/browse?q={Uri.EscapeDataString(name)}&sortBy=relevancy&sortDir=DESC&category=Game&count=40";

    public static string Epic(string slug) => $"https://store.epicgames.com/en-US/p/{Uri.EscapeDataString(slug.Trim('/'))}";
}
