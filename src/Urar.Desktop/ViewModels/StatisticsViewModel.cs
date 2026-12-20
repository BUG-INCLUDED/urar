using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;
using Urar.Application.Statistics;
using Urar.Data;
using Urar.Desktop.Services;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

/// <summary>Where a click on a statistic should lead in the Library.</summary>
public sealed record LibraryLink(string? Genre = null, string? Developer = null, Guid? GameId = null, bool InHidden = false);

public sealed class StatBarViewModel(string label, string value, double fraction, IBrush accent, Action? open = null)
{
    public IBrush Accent { get; } = accent;
    public string Label { get; } = label;
    public string Value { get; } = value;
    public double Fraction { get; } = fraction;
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open?.Invoke());
}

/// <summary>One genre in the comparison: bar, hours and share, and how it changed against the period before.</summary>
public sealed class CompareRowViewModel(string label, string value, string change, double fraction, IBrush accent, Action? open)
{
    public IBrush Accent { get; } = accent;
    public string Label { get; } = label;
    public string Value { get; } = value;
    public string Change { get; } = change;
    public double Fraction { get; } = fraction;
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open?.Invoke());
}

public sealed record RangeOption(string Name, StatsRange Range);

public sealed partial class StatisticsViewModel : ViewModelBase
{
    /// <summary>Muted colours, one per kind of bar. They follow the theme, so they are read on every load.</summary>
    private IBrush[] Palette { get; set; } = AppThemes.ChartColors();

    private readonly StatisticsLoader _loader;
    private IReadOnlyList<Game> _library = [];
    private IReadOnlyList<SessionSlice> _slices = [];

    public StatisticsViewModel(IGameRepository games, ISessionStore sessions)
    {
        _loader = new StatisticsLoader(games, sessions);
        _selectedRange = Ranges[1];
    }

    public IReadOnlyList<RangeOption> Ranges { get; } =
    [
        new("Last 7 days", StatsRange.Week),
        new("Last 30 days", StatsRange.Month),
        new("Last year", StatsRange.Year),
        new("All time", StatsRange.All),
    ];

    [ObservableProperty]
    private RangeOption _selectedRange;

    public ObservableCollection<StatBarViewModel> TopGames { get; } = [];
    public ObservableCollection<CompareRowViewModel> GenreCompare { get; } = [];
    public ObservableCollection<StatBarViewModel> StudiosByHours { get; } = [];
    public ObservableCollection<StatBarViewModel> GenreMakeup { get; } = [];
    public ObservableCollection<StatBarViewModel> StatusMakeup { get; } = [];

    [ObservableProperty] private string _totalHours = "0 h";
    [ObservableProperty] private string _totalChange = string.Empty;
    [ObservableProperty] private string _gamesPlayed = "0";
    [ObservableProperty] private string _gamesChange = string.Empty;
    [ObservableProperty] private string _launches = "0";
    [ObservableProperty] private string _launchesChange = string.Empty;
    [ObservableProperty] private string _averageSession = "—";
    [ObservableProperty] private string _averageSessionChange = string.Empty;
    [ObservableProperty] private string _longestSession = string.Empty;
    [ObservableProperty] private string _dataNote = string.Empty;

    /// <summary>Set by the main window: opens the Library filtered to what was clicked.</summary>
    public Action<LibraryLink>? OpenInLibrary { get; set; }
    [ObservableProperty] private string _totalLabel = "Played";
    [ObservableProperty] private string _emptyText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasPlaytime;

    public bool ShowEmpty => !HasPlaytime;

    /// <summary>Why the last refresh failed, or empty. The numbers on the page are then from the refresh before.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoadError))]
    private string _loadError = string.Empty;

    public bool HasLoadError => LoadError.Length > 0;

    public async Task LoadAsync()
    {
        Palette = AppThemes.ChartColors();
        try
        {
            // Everything that was kept: hours played do not depend on whether a game is hidden or removed today.
            var data = await _loader.LoadAsync();
            if (data is null)
            {
                return; // A newer refresh is under way and publishes instead.
            }

            _library = data.Games;
            _slices = data.Sessions;
            LoadError = string.Empty;
            Recompute();
        }
        catch (Exception ex)
        {
            AppLog.Error("Statistics could not be refreshed", ex);
            LoadError = "Statistics could not be refreshed, so what you see may be out of date.";
        }
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    partial void OnSelectedRangeChanged(RangeOption value) => Recompute();

    private void Recompute()
    {
        var range = SelectedRange.Range;
        var s = StatisticsCalculator.Compute(_library, _slices, DateTime.UtcNow, range, zone: TimeZoneInfo.Local);
        var period = range switch
        {
            StatsRange.Week => "the 7 days before",
            StatsRange.Month => "the 30 days before",
            _ => "the year before",
        };

        TotalLabel = range == StatsRange.All ? "Played, all time" : "Played";
        TotalHours = Hours(s.Playtime);
        var noEarlier = range != StatsRange.All && !s.HasEarlierData;
        const string NoEarlierText = "No earlier data to compare";
        TotalChange = noEarlier ? NoEarlierText
            : range == StatsRange.All ? RecordedNote(Hours(s.RecordedPlaytime), s.RecordedPlaytime < s.Playtime - TimeSpan.FromMinutes(1))
            : Change(s.PlaytimeChange, period, hours: true);
        GamesPlayed = s.GamesPlayed.ToString(CultureInfo.InvariantCulture);
        GamesChange = range == StatsRange.All ? $"{s.GameCount} in your library"
            : noEarlier ? NoEarlierText : Change(s.GamesPlayedChange, period, hours: false);
        Launches = s.Launches.ToString(CultureInfo.InvariantCulture);
        LaunchesChange = noEarlier ? NoEarlierText
            : range == StatsRange.All ? RecordedNote(s.RecordedSessions.ToString(CultureInfo.InvariantCulture), s.RecordedSessions < s.Launches)
            : Change(s.LaunchesChange, period, hours: false);
        HasPlaytime = s.Playtime > TimeSpan.Zero;
        EmptyText = s.GamesPlayed > 0
            ? $"You played {s.GamesPlayed} {(s.GamesPlayed == 1 ? "game" : "games")} in this range, but URAR has no hours for it. Hours are recorded when you start a game from URAR."
            : "Nothing played in this range. Start a game from URAR and this page fills in.";

        AverageSession = s.AverageSession > TimeSpan.Zero ? Hours(s.AverageSession) : "—";
        AverageSessionChange = noEarlier ? string.Empty : Change(s.AverageSessionChange, period, hours: true);
        LongestSession = s.LongestSession > TimeSpan.Zero ? $"Longest {Hours(s.LongestSession)}" : string.Empty;
        DataNote = DataNoteFor(s, range);

        Fill(TopGames, s.TopGames, hours: true, Palette[0], ToGame);
        FillCompare(s, period);
        Fill(StudiosByHours, s.StudiosByHours, hours: true, Palette[1], row => new LibraryLink(Developer: row.Label));
        Fill(GenreMakeup, s.GenreMakeup, hours: false, Palette[5], row => new LibraryLink(Genre: row.Label));
        Fill(StatusMakeup, s.StatusMakeup, hours: false, Palette[2]);
    }

    /// <summary>The part of an all-time number that URAR recorded itself, shown only when the saved total holds more than that.</summary>
    private static string RecordedNote(string amount, bool differs) => differs ? $"{amount} recorded by URAR" : string.Empty;

    /// <summary>A plain statement of how much data this page rests on, so thin numbers are not mistaken for the whole story.</summary>
    private static string DataNoteFor(LibraryStatistics s, StatsRange range)
    {
        var recorded = s.RecordedSessions == 0
            ? "URAR has not recorded any sessions yet."
            : $"URAR has recorded {s.RecordedSessions} {(s.RecordedSessions == 1 ? "session" : "sessions")} since {s.FirstSessionUtc!.Value.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}.";
        return range == StatsRange.All
            ? $"{recorded} All time uses each game's saved total, which also holds time from before URAR recorded sessions."
            : $"{recorded} This range counts only those sessions; time played outside URAR is not included.";
    }

    /// <summary>
    /// Opens a game by its identity, not its name. A hidden game opens in the Hidden collection. A removed game has no
    /// place in the Library, and opening it would mean putting it back, so its bar is not a link.
    /// </summary>
    private LibraryLink? ToGame(StatRow row) =>
        row.GameId is { } id && _library.FirstOrDefault(g => g.Id == id) is { IsRemoved: false } game
            ? new LibraryLink(GameId: game.Id, InHidden: game.IsHidden)
            : null;

    private void FillCompare(LibraryStatistics s, string period)
    {
        GenreCompare.Clear();
        foreach (var r in s.GenreCompare ?? [])
        {
            var change = string.Empty;
            if (r.PreviousHours is { } previous)
            {
                var d = r.Hours - previous;
                change = Math.Abs(d) < 0.05 ? "no change" : $"{(d > 0 ? "+" : "−")}{Hours(TimeSpan.FromHours(Math.Abs(d)))} vs {period}";
            }

            var link = new LibraryLink(Genre: r.Label);
            GenreCompare.Add(new CompareRowViewModel(
                r.Label,
                $"{Hours(TimeSpan.FromHours(r.Hours))} · {r.Share * 100:0}%",
                change,
                r.Fraction,
                Palette[4],
                () => OpenInLibrary?.Invoke(link)));
        }
    }


    private static string Change(PeriodChange? change, string period, bool hours)
    {
        if (change is null)
        {
            return string.Empty;
        }

        var d = change.Difference;
        if (Math.Abs(d) < 0.05)
        {
            return $"same as {period}";
        }

        var sign = d > 0 ? "+" : "−";
        var amount = hours ? Hours(TimeSpan.FromHours(Math.Abs(d))) : Math.Abs(d).ToString("0", CultureInfo.InvariantCulture);
        return $"{sign}{amount} vs {period}";
    }

    private static string Hours(TimeSpan time) => time < TimeSpan.FromHours(1) && time > TimeSpan.Zero
        ? $"{Math.Max(1, (int)time.TotalMinutes)} min"
        : $"{time.TotalHours.ToString("0.#", CultureInfo.InvariantCulture)} h";

    private void Fill(ObservableCollection<StatBarViewModel> target, IReadOnlyList<StatRow> rows, bool hours, IBrush accent, Func<StatRow, LibraryLink?>? link = null)
    {
        target.Clear();
        foreach (var r in rows)
        {
            var share = r.Share > 0 ? $" · {r.Share * 100:0}%" : string.Empty;
            var value = hours ? Hours(TimeSpan.FromHours(r.Amount)) : r.Amount.ToString("0", CultureInfo.InvariantCulture);
            // "Other" and "No genre" are not one thing to open, so only real names lead somewhere.
            var destination = r.Label is StatisticsCalculator.Other ? null : link?.Invoke(r);
            target.Add(new StatBarViewModel(r.Label, value + share, r.Fraction, accent, destination is null ? null : () => OpenInLibrary?.Invoke(destination)));
        }
    }
}
