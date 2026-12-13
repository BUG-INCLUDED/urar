using System.Globalization;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

/// <summary>Text shown for a game in cards, rows and the details panel.</summary>
public static class Formatting
{
    public static string LastPlayed(DateTime? utc)
    {
        if (utc is null)
        {
            return "Never";
        }

        var local = DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc).ToLocalTime();
        var days = (DateTime.Now.Date - local.Date).Days;
        return days switch
        {
            <= 0 => "Today",
            1 => "Yesterday",
            < 30 => $"{days} days ago",
            _ => local.ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
        };
    }

    /// <summary>Finished only when the user marked it. Playing and Abandoned follow from play history. Empty when there is nothing to say.</summary>
    public static string Status(Game game) => StatusRules.Of(game, DateTime.UtcNow) switch
    {
        EffectiveStatus.Finished => "Finished",
        EffectiveStatus.Playing => "Playing",
        EffectiveStatus.Abandoned => "Abandoned",
        _ => string.Empty,
    };

    /// <summary>The status badge: Finished, Playing, Abandoned, or Backlog for a game never started. Empty otherwise.</summary>
    public static string Badge(Game game) =>
        Status(game) is { Length: > 0 } s ? s
        : game.LaunchCount == 0 && game.LastPlayedAtUtc is null ? "Backlog"
        : game.LastPlayedAtUtc is not null ? "Started"
        : string.Empty;

    /// <summary>Minutes below an hour, one decimal below ten hours, whole hours after that.</summary>
    public static string Playtime(TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
        {
            return "Never";
        }

        if (time < TimeSpan.FromMinutes(1))
        {
            return "< 1 min";
        }

        if (time.TotalHours < 1)
        {
            return $"{(int)Math.Round(time.TotalMinutes)} min";
        }

        return time.TotalHours < 10
            ? $"{time.TotalHours.ToString("0.#", CultureInfo.InvariantCulture)} h"
            : $"{(int)time.TotalHours} h";
    }
}
