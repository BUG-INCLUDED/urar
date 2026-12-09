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

    public static string Status(PlayStatus status) => status switch
    {
        PlayStatus.Playing => "Playing",
        PlayStatus.Completed => "Completed",
        PlayStatus.Backlog => "Backlog",
        _ => "Not set",
    };

    public static string Playtime(TimeSpan time) => time > TimeSpan.Zero ? $"{(int)time.TotalHours} h" : "Never";
}
