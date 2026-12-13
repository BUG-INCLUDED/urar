using Urar.Domain.Games;

namespace Urar.Tests;

public class StatusRulesTests
{
    private static readonly DateTime Now = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    private static EffectiveStatus Of(Game game) => StatusRules.Of(game, Now);

    [Fact]
    public void A_game_never_started_has_no_status() =>
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "New" }));

    [Fact]
    public void Played_in_the_last_30_days_is_playing() =>
        Assert.Equal(EffectiveStatus.Playing, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-29), TotalPlaytime = TimeSpan.FromHours(1) }));

    [Fact]
    public void Between_30_and_90_days_has_no_status() =>
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-60), TotalPlaytime = TimeSpan.FromHours(1) }));

    [Fact]
    public void Untouched_for_over_90_days_is_abandoned() =>
        Assert.Equal(EffectiveStatus.Abandoned, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-91), TotalPlaytime = TimeSpan.FromHours(1) }));

    [Fact]
    public void A_launch_of_a_few_seconds_is_not_playing_or_abandoned()
    {
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-1), TotalPlaytime = TimeSpan.FromSeconds(40) }));
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-200), TotalPlaytime = TimeSpan.FromMinutes(1) }));
    }

    [Fact]
    public void Finished_wins_over_play_history() =>
        Assert.Equal(EffectiveStatus.Finished, Of(new Game { Name = "G", Status = PlayStatus.Completed, LastPlayedAtUtc = Now.AddDays(-1) }));

    [Fact]
    public void Old_stored_playing_and_backlog_values_are_ignored()
    {
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", Status = PlayStatus.Playing }));
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", Status = PlayStatus.Backlog }));
    }

    [Fact]
    public void Banner_frame_follows_the_source()
    {
        var gog = new Game { Name = "G" };
        gog.SetFieldSources(new Dictionary<string, string> { [Game.Fields.Hero] = "gog" });
        Assert.Equal(BannerFrames.Gog, BannerFrames.RatioFor(gog));
        Assert.Equal(BannerFrames.Steam, BannerFrames.RatioFor(new Game { Name = "X" }));
    }
}
