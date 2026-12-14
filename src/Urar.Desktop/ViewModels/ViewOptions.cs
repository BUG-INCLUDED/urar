using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Urar.Desktop.ViewModels;

/// <summary>What the list, grid and details views show. Changes apply at once and are remembered.</summary>
public sealed partial class ViewOptions : ObservableObject
{
    private readonly bool _ready;

    public ViewOptions()
    {
        var d = UiStateStore.Load().Views ?? new ViewOptionsData();
        _listDeveloper = d.ListDeveloper;
        _listPublisher = d.ListPublisher;
        _listReleased = d.ListReleased;
        _listGenres = d.ListGenres;
        _listPlayed = d.ListPlayed;
        _listLastPlayed = d.ListLastPlayed;
        _listLaunches = d.ListLaunches;
        _listStatus = d.ListStatus;
        _gridShowTitle = d.GridShowTitle;
        _gridShowPlaytime = d.GridShowPlaytime;
        _gridShowDeveloper = d.GridShowDeveloper;
        _detailsBanner = d.DetailsBanner;
        _detailsInfoLine = d.DetailsInfoLine;
        _detailsStats = d.DetailsStats;
        _detailsAbout = d.DetailsAbout;
        _detailsScreenshots = d.DetailsScreenshots;
        _discoverInBackground = d.DiscoverInBackground;
        _hideDlc = d.HideDlc;
        _theme = d.Theme ?? "carbon";
        _ready = true;
    }

    [ObservableProperty] private bool _listDeveloper;
    [ObservableProperty] private bool _listPublisher;
    [ObservableProperty] private bool _listReleased;
    [ObservableProperty] private bool _listGenres;
    [ObservableProperty] private bool _listPlayed;
    [ObservableProperty] private bool _listLastPlayed;
    [ObservableProperty] private bool _listLaunches;
    [ObservableProperty] private bool _listStatus;

    [ObservableProperty] private bool _gridShowTitle;
    [ObservableProperty] private bool _gridShowPlaytime;
    [ObservableProperty] private bool _gridShowDeveloper;

    [ObservableProperty] private bool _detailsBanner;
    [ObservableProperty] private bool _detailsInfoLine;
    [ObservableProperty] private bool _detailsStats;
    [ObservableProperty] private bool _detailsAbout;
    [ObservableProperty] private bool _detailsScreenshots;

    /// <summary>Refresh Discover quietly a minute after URAR starts, when its last run is over a week old.</summary>
    [ObservableProperty] private bool _discoverInBackground;
    [ObservableProperty] private bool _hideDlc;

    /// <summary>The colour theme id. Setting it from Settings applies it at once.</summary>
    [ObservableProperty] private string _theme = "carbon";

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_ready)
        {
            return;
        }

        var data = new ViewOptionsData
        {
            ListDeveloper = ListDeveloper,
            ListPublisher = ListPublisher,
            ListReleased = ListReleased,
            ListGenres = ListGenres,
            ListPlayed = ListPlayed,
            ListLastPlayed = ListLastPlayed,
            ListLaunches = ListLaunches,
            ListStatus = ListStatus,
            GridShowTitle = GridShowTitle,
            GridShowPlaytime = GridShowPlaytime,
            GridShowDeveloper = GridShowDeveloper,
            DetailsBanner = DetailsBanner,
            DetailsInfoLine = DetailsInfoLine,
            DetailsStats = DetailsStats,
            DetailsAbout = DetailsAbout,
            DetailsScreenshots = DetailsScreenshots,
            DiscoverInBackground = DiscoverInBackground,
            HideDlc = HideDlc,
            Theme = Theme,
        };
        UiStateStore.Update(s => s.Views = data);
    }
}

/// <summary>Which list columns are showing right now: the ones the user chose that also fit the window.</summary>
public sealed partial class ListColumns : ObservableObject
{
    [ObservableProperty] private bool _showDeveloper;
    [ObservableProperty] private bool _showPublisher;
    [ObservableProperty] private bool _showReleased;
    [ObservableProperty] private bool _showGenres;
    [ObservableProperty] private bool _showPlayed;
    [ObservableProperty] private bool _showLastPlayed;
    [ObservableProperty] private bool _showLaunches;
    [ObservableProperty] private bool _showStatus;
}
