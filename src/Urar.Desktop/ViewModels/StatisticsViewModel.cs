using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Urar.Application.Games;
using Urar.Application.Statistics;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed record StatBarViewModel(string Label, string Value, double Fraction);

public sealed record RangeOption(string Name, StatsRange Range);

public sealed record ChartSegment(double Height, IBrush Brush);

public sealed record ChartColumn(string Label, string Tip, IReadOnlyList<ChartSegment> Segments);

public sealed record LegendItem(string Label, IBrush Brush);

public sealed partial class StatisticsViewModel : ViewModelBase
{
    private const double ChartHeight = 150;

    /// <summary>Monochrome: five greys from light to dark, one per genre in the chart.</summary>
    private static readonly IBrush[] Greys =
    [
        new SolidColorBrush(Color.Parse("#F0F0F0")),
        new SolidColorBrush(Color.Parse("#BDBDBD")),
        new SolidColorBrush(Color.Parse("#8C8C8C")),
        new SolidColorBrush(Color.Parse("#5E5E5E")),
        new SolidColorBrush(Color.Parse("#3A3A3A")),
    ];

    private readonly IGameRepository _games;
    private readonly ISessionStore _sessions;
    private IReadOnlyList<Game> _library = [];
    private IReadOnlyList<SessionSlice> _slices = [];

    public StatisticsViewModel(IGameRepository games, ISessionStore sessions)
    {
        _games = games;
        _sessions = sessions;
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
    public ObservableCollection<StatBarViewModel> GenresByHours { get; } = [];
    public ObservableCollection<StatBarViewModel> StudiosByHours { get; } = [];
    public ObservableCollection<StatBarViewModel> GenreMakeup { get; } = [];
    public ObservableCollection<StatBarViewModel> StatusMakeup { get; } = [];
    public ObservableCollection<ChartColumn> Columns { get; } = [];
    public ObservableCollection<LegendItem> Legend { get; } = [];

    [ObservableProperty] private string _totalHours = "0 h";
    [ObservableProperty] private string _totalChange = string.Empty;
    [ObservableProperty] private string _gamesPlayed = "0";
    [ObservableProperty] private string _gamesChange = string.Empty;
    [ObservableProperty] private string _launches = "0";
    [ObservableProperty] private string _launchesChange = string.Empty;
    [ObservableProperty] private string _chartNote = string.Empty;
    [ObservableProperty] private string _totalLabel = "Played";
    [ObservableProperty] private string _emptyText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEmpty))]
    private bool _hasPlaytime;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowChart))]
    private bool _hasChart;

    public bool ShowEmpty => !HasPlaytime;
    public bool ShowChart => HasChart;

    public async Task LoadAsync()
    {
        try
        {
            _library = await _games.ListAsync(new GameQuery());
            _slices = await _sessions.ListAsync();
            Recompute();
        }
        catch (Exception)
        {
            // Statistics are a convenience; a failed read leaves the page as it was.
        }
    }

    partial void OnSelectedRangeChanged(RangeOption value) => Recompute();

    private void Recompute()
    {
        var range = SelectedRange.Range;
        var s = StatisticsCalculator.Compute(_library, _slices, DateTime.UtcNow, range);
        var period = range switch
        {
            StatsRange.Week => "the 7 days before",
            StatsRange.Month => "the 30 days before",
            _ => "the year before",
        };

        TotalLabel = range == StatsRange.All ? "Played, all time" : "Played";
        TotalHours = Hours(s.Playtime);
        TotalChange = Change(s.PlaytimeChange, period, hours: true);
        GamesPlayed = range == StatsRange.All ? $"{s.GamesPlayed} of {s.GameCount}" : s.GamesPlayed.ToString(CultureInfo.InvariantCulture);
        GamesChange = Change(s.GamesPlayedChange, period, hours: false);
        Launches = s.Launches.ToString(CultureInfo.InvariantCulture);
        LaunchesChange = Change(s.LaunchesChange, period, hours: false);
        HasPlaytime = s.Playtime > TimeSpan.Zero;
        EmptyText = s.GamesPlayed > 0
            ? $"You played {s.GamesPlayed} game(s) in this range, but URAR has no hours for it. Hours are recorded when you start a game from URAR."
            : "Nothing played in this range. Start a game from URAR and this page fills in.";

        Fill(TopGames, s.TopGames, hours: true);
        Fill(GenresByHours, s.GenresByHours, hours: true);
        Fill(StudiosByHours, s.StudiosByHours, hours: true);
        Fill(GenreMakeup, s.GenreMakeup, hours: false);
        Fill(StatusMakeup, s.StatusMakeup, hours: false);
        BuildChart(s);

        ChartNote = range == StatsRange.All
            ? "Totals include the playtime brought in from Steam. The chart shows only time URAR recorded."
            : "Counted from sessions URAR recorded. Time played outside URAR is not included.";
    }

    private void BuildChart(LibraryStatistics s)
    {
        Columns.Clear();
        Legend.Clear();
        var max = s.Chart.Count == 0 ? 0 : s.Chart.Max(b => b.Hours);
        HasChart = max > 0;
        if (!HasChart)
        {
            return;
        }

        for (var i = 0; i < s.ChartGenres.Count; i++)
        {
            Legend.Add(new LegendItem(s.ChartGenres[i], Greys[i % Greys.Length]));
        }

        foreach (var bucket in s.Chart)
        {
            var segments = new List<ChartSegment>();
            for (var i = bucket.ByGenre.Count - 1; i >= 0; i--)
            {
                if (bucket.ByGenre[i] > 0)
                {
                    segments.Add(new ChartSegment(Math.Max(1, bucket.ByGenre[i] / max * ChartHeight), Greys[i % Greys.Length]));
                }
            }

            Columns.Add(new ChartColumn(bucket.Label, $"{bucket.Title}: {Hours(TimeSpan.FromHours(bucket.Hours))}", segments));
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

    private static void Fill(ObservableCollection<StatBarViewModel> target, IReadOnlyList<StatRow> rows, bool hours)
    {
        target.Clear();
        foreach (var r in rows)
        {
            var share = r.Share > 0 ? $" · {r.Share * 100:0}%" : string.Empty;
            var value = hours ? Hours(TimeSpan.FromHours(r.Amount)) : r.Amount.ToString("0", CultureInfo.InvariantCulture);
            target.Add(new StatBarViewModel(r.Label, value + share, r.Fraction));
        }
    }
}
