using Urar.Application.Metadata;
using Urar.Application.Statistics;
using Urar.Data;
using Urar.Data.Gog;
using Urar.Data.Steam;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class ProviderTimeoutTests
{
    /// <summary>Behaves like an HttpClient timeout: cancelled, although nobody asked to cancel.</summary>
    private sealed class TimesOut : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout");
    }

    [Fact]
    public async Task A_steam_timeout_is_reported_as_a_timeout_not_a_cancel()
    {
        var provider = new SteamStoreMetadataProvider(new HttpClient(new TimesOut()));

        var ex = await Assert.ThrowsAsync<MetadataException>(() => provider.SearchAsync("x"));

        Assert.Contains("took too long", ex.Message);
    }

    [Fact]
    public async Task A_gog_timeout_is_reported_as_a_timeout_not_a_cancel()
    {
        var provider = new GogMetadataProvider(new HttpClient(new TimesOut()));

        var ex = await Assert.ThrowsAsync<MetadataException>(() => provider.SearchAsync("x"));

        Assert.Contains("took too long", ex.Message);
    }

    [Fact]
    public async Task A_real_cancel_still_cancels()
    {
        var provider = new SteamStoreMetadataProvider(new HttpClient(new TimesOut()));
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => provider.SearchAsync("x", cts.Token));
    }
}

public sealed class StatisticsVisibleGamesTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Sessions_of_games_not_in_the_list_are_left_out_of_every_number()
    {
        var shown = new Game { Name = "Shown", TotalPlaytime = TimeSpan.FromHours(2), LaunchCount = 1, LastPlayedAtUtc = Now.AddDays(-1) };
        var hiddenId = Guid.NewGuid();
        var slices = new[]
        {
            new SessionSlice(shown.Id, Now.AddDays(-1), TimeSpan.FromHours(2)),
            new SessionSlice(hiddenId, Now.AddDays(-1), TimeSpan.FromHours(5)),
            new SessionSlice(hiddenId, Now.AddDays(-2), TimeSpan.FromHours(1)),
        };

        var stats = StatisticsCalculator.Compute([shown], slices, Now, StatsRange.Week);

        Assert.Equal(TimeSpan.FromHours(2), stats.Playtime);
        Assert.Equal(1, stats.Launches);
        Assert.Equal(1, stats.GamesPlayed);
        Assert.Equal(TimeSpan.FromHours(2), stats.LongestSession);
    }
}
