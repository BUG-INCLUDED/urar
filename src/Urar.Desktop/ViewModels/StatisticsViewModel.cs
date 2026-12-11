using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Urar.Application.Games;
using Urar.Application.Statistics;

namespace Urar.Desktop.ViewModels;

public sealed record StatBarViewModel(string Label, string Value, double Fraction);

public sealed partial class StatisticsViewModel(IGameRepository games, ISessionStore sessions) : ViewModelBase
{
    public ObservableCollection<StatBarViewModel> TopGames { get; } = [];
    public ObservableCollection<StatBarViewModel> GenresByHours { get; } = [];
    public ObservableCollection<StatBarViewModel> StudiosByHours { get; } = [];
    public ObservableCollection<StatBarViewModel> GenreMakeup { get; } = [];
    public ObservableCollection<StatBarViewModel> StatusMakeup { get; } = [];

    [ObservableProperty] private string _totalHours = "0 h";
    [ObservableProperty] private string _weekHours = "0 h";
    [ObservableProperty] private string _monthHours = "0 h";
    [ObservableProperty] private string _gamesPlayed = "0";
    [ObservableProperty] private string _launches = "0";
    [ObservableProperty] private bool _hasPlaytime;

    public async Task LoadAsync()
    {
        try
        {
            var all = await games.ListAsync(new GameQuery());
            var slices = await sessions.ListAsync();
            var s = StatisticsCalculator.Compute(all, slices, DateTime.UtcNow);

            TotalHours = Hours(s.TotalPlaytime);
            WeekHours = Hours(s.ThisWeek);
            MonthHours = Hours(s.ThisMonth);
            GamesPlayed = $"{s.GamesPlayed} of {s.GameCount}";
            Launches = s.Launches.ToString();
            HasPlaytime = s.TotalPlaytime > TimeSpan.Zero;

            Fill(TopGames, s.TopGames, hours: true);
            Fill(GenresByHours, s.GenresByHours, hours: true);
            Fill(StudiosByHours, s.StudiosByHours, hours: true);
            Fill(GenreMakeup, s.GenreMakeup, hours: false);
            Fill(StatusMakeup, s.StatusMakeup, hours: false);
        }
        catch (Exception)
        {
            // Statistics are a convenience; a failed read leaves the page as it was.
        }
    }

    private static string Hours(TimeSpan time) => time < TimeSpan.FromHours(1) && time > TimeSpan.Zero
        ? $"{Math.Max(1, (int)time.TotalMinutes)} min"
        : $"{time.TotalHours.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)} h";

    private static void Fill(ObservableCollection<StatBarViewModel> target, IReadOnlyList<StatRow> rows, bool hours)
    {
        target.Clear();
        foreach (var r in rows)
        {
            target.Add(new StatBarViewModel(r.Label, hours ? Hours(TimeSpan.FromHours(r.Amount)) : $"{r.Amount:0}", r.Fraction));
        }
    }
}
