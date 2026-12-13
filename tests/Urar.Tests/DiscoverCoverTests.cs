using Urar.Application.Discover;

namespace Urar.Tests;

public class DiscoverCoverTests
{
    [Fact]
    public void Steam_cover_is_the_tall_store_picture()
    {
        Assert.Equal("https://cdn.cloudflare.steamstatic.com/steam/apps/12345/library_600x900.jpg", DiscoverLinks.SteamCover("12345"));
    }
}
