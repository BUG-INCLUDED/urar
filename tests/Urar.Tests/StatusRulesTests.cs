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
    public void There_is_no_minimum_play_time_only_the_dates_decide()
    {
        // Only sessions of a minute or more ever set "last played", so a game with a date has really been played.
        Assert.Equal(EffectiveStatus.Playing, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-1), TotalPlaytime = TimeSpan.FromMinutes(1) }));
        Assert.Equal(EffectiveStatus.Abandoned, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-200), TotalPlaytime = TimeSpan.FromMinutes(1) }));
    }

    [Fact]
    public void The_30_and_90_day_edges()
    {
        Assert.Equal(EffectiveStatus.Playing, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-30) }));
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-30).AddMinutes(-1) }));
        Assert.Equal(EffectiveStatus.None, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-90) }));
        Assert.Equal(EffectiveStatus.Abandoned, Of(new Game { Name = "G", LastPlayedAtUtc = Now.AddDays(-90).AddMinutes(-1) }));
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
