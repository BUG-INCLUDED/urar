namespace Urar.Domain.Games;

/// <summary>
/// The shape of the banner frame for each source, so a banner is never cropped to a stranger's shape.
/// Steam's banners are 1920 x 620, GOG's recommended background is 1600 x 670, IGDB's artwork is 16:9.
/// </summary>
public static class BannerFrames
{
    public const double Steam = 1920.0 / 620.0;
    public const double Gog = 1600.0 / 670.0;
    public const double Igdb = 16.0 / 9.0;

    /// <summary>The frame's width divided by its height, from the source the banner came from.</summary>
    public static double RatioFor(Game game)
    {
        var source = game.SourceOf(Game.Fields.Hero) ?? game.MetadataSource switch
        {
            MetadataSourceKind.SteamStore => "steam",
            MetadataSourceKind.Gog => "gog",
            MetadataSourceKind.Igdb => "igdb",
            _ => null,
        };

        return source switch
        {
            "gog" => Gog,
            "igdb" => Igdb,
            _ => Steam,
        };
    }
}
