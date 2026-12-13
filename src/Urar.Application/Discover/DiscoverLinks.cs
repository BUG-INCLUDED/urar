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

    public static string Steam(string appId) => $"https://store.steampowered.com/app/{Uri.EscapeDataString(appId)}";

    public static string Epic(string slug) => $"https://store.epicgames.com/en-US/p/{Uri.EscapeDataString(slug.Trim('/'))}";
}
