using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class LibraryViewModel : ViewModelBase
{
    private readonly IGameRepository _repository;
    private CancellationTokenSource? _loadCts;
    private Guid? _selectedId;

    public LibraryViewModel(IGameRepository repository)
    {
        _repository = repository;
        Filters =
        [
            new("All", LibraryFilter.All, SelectFilter) { IsSelected = true },
            new("Installed", LibraryFilter.Installed, SelectFilter),
            new("Favourites", LibraryFilter.Favorites, SelectFilter),
            new("Playing", LibraryFilter.Playing, SelectFilter),
            new("Completed", LibraryFilter.Completed, SelectFilter),
            new("Backlog", LibraryFilter.Backlog, SelectFilter),
            new("Missing", LibraryFilter.Missing, SelectFilter),
        ];
        _selectedSort = SortOptions[0];
    }

    public ObservableCollection<GameCardViewModel> Games { get; } = [];
    public IReadOnlyList<FilterChipViewModel> Filters { get; }

    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new("Name", LibrarySort.Name),
        new("Recently played", LibrarySort.RecentlyPlayed),
        new("Recently added", LibrarySort.RecentlyAdded),
        new("Most played", LibrarySort.Playtime),
    ];

    /// <summary>The sample-data button is only shown in debug builds.</summary>
    public bool ShowDevTools { get; } =
#if DEBUG
        true;
#else
        false;
#endif

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private SortOption _selectedSort;
    [ObservableProperty] private string _countText = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    partial void OnSearchTextChanged(string value) => _ = ReloadAsync();

    partial void OnSelectedSortChanged(SortOption value) => _ = ReloadAsync();

    private void SelectFilter(FilterChipViewModel chip)
    {
        foreach (var f in Filters)
        {
            f.IsSelected = ReferenceEquals(f, chip);
        }

        _ = ReloadAsync();
    }

    private void SelectCard(GameCardViewModel card)
    {
        _selectedId = card.Id;
        foreach (var g in Games)
        {
            g.IsSelected = ReferenceEquals(g, card);
        }
    }

    public async Task ReloadAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();

        try
        {
            var filter = Filters.FirstOrDefault(f => f.IsSelected)?.Filter ?? LibraryFilter.All;
            var games = await _repository.ListAsync(new GameQuery(SearchText, filter, SelectedSort.Sort), cts.Token);
            var total = await _repository.CountAsync(cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            Games.Clear();
            foreach (var g in games)
            {
                Games.Add(new GameCardViewModel(g, SelectCard) { IsSelected = g.Id == _selectedId });
            }

            IsEmpty = Games.Count == 0;
            CountText = Games.Count == total ? $"{total} games" : $"{Games.Count} of {total} games";
        }
        catch (OperationCanceledException)
        {
            // A newer search or filter replaced this one.
        }
    }

    [RelayCommand]
    private async Task AddSampleGamesAsync()
    {
        string[] names =
        [
            "Nightfall Run", "Hollow Crown", "Iron Tide II", "Ashen Road", "Red Dust", "Glass Orbit",
            "Moss and Stone", "Ember Park", "Harvest Hills", "Vector Zero", "Low Tide", "Atlas Keep",
        ];
        var rng = new Random(7);
        var now = DateTime.UtcNow;

        for (var i = 0; i < names.Length; i++)
        {
            var played = i != 10;
            await _repository.AddAsync(new Game
            {
                Name = names[i],
                IsInstalled = i != 11,
                IsMissing = i == 11,
                IsFavorite = i % 4 == 0,
                Status = (PlayStatus)(i % 4),
                TotalPlaytime = played ? TimeSpan.FromHours(rng.Next(5, 220)) : TimeSpan.Zero,
                LaunchCount = played ? rng.Next(1, 90) : 0,
                LastPlayedAtUtc = played ? now.AddDays(-rng.Next(0, 60)) : null,
            });
        }

        await ReloadAsync();
    }
}
