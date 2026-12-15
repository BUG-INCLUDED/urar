namespace Urar.Domain.Games;

/// <summary>What a game's status shows. Only Finished is set by the user; the rest follow from how the game was played.</summary>
public enum EffectiveStatus { None, Playing, Abandoned, Finished }

public static class StatusRules
{
    /// <summary>A game played within this long is being played.</summary>
    public static readonly TimeSpan PlayingWithin = TimeSpan.FromDays(30);

    /// <summary>A game that was played but not touched for longer than this is abandoned.</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(90);

    /// <summary>
    /// Finished when the user marked it. Otherwise Playing (played in the last 30 days) or Abandoned
    /// (played before, then nothing for 90 days). A game that was never started, or sits in between, has none.
    /// </summary>
    public static EffectiveStatus Of(Game game, DateTime nowUtc)
    {
        if (game.Status == PlayStatus.Completed)
        {
            return EffectiveStatus.Finished;
        }

        if (game.LastPlayedAtUtc is not { } last)
        {
            return EffectiveStatus.None;
        }

        var since = nowUtc - last;
        if (since <= PlayingWithin)
        {
            return EffectiveStatus.Playing;
        }

        return since > AbandonedAfter ? EffectiveStatus.Abandoned : EffectiveStatus.None;
    }
}
