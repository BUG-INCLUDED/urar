using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Desktop.Services;
using Urar.Domain.Games;

namespace Urar.Desktop.ViewModels;

public sealed partial class LibraryViewModel : ViewModelBase
{
    private readonly IGameRepository _repository;
    private readonly IGameLauncher _launcher;
    private readonly IArtworkStore _artwork;
    private readonly IImagePicker _picker;
    private CancellationTokenSource? _loadCts;
    private Guid? _selectedId;

    public LibraryViewModel(IGameRepository repository, IArtworkStore artwork, IImagePicker picker, IGameLauncher launcher)
    {
        _repository = repository;
        _launcher = launcher;
        _artwork = artwork;
        _picker = picker;
        Collections =
        [
            new("All games", LibraryFilter.All, null, SelectItem) { IsSelected = true },
            new("Installed", LibraryFilter.Installed, null, SelectItem),
            new("Favorites", LibraryFilter.Favorites, null, SelectItem),
            new("Playing", LibraryFilter.Playing, null, SelectItem),
            new("Completed", LibraryFilter.Completed, null, SelectItem),
            new("Backlog", LibraryFilter.Backlog, null, SelectItem),
            new("Missing", LibraryFilter.Missing, null, SelectItem),
        ];
        _selectedSort = SortOptions[0];
        _viewMode = UiStateStore.Load().ViewMode;
    }

    /// <summary>Raised when the user picks a collection or tag, so the shell can show the Library.</summary>
    public event Action? FilterSelected;

    public ObservableCollection<GameCardViewModel> Games { get; } = [];
    public IReadOnlyList<SidebarItemViewModel> Collections { get; }
    public ObservableCollection<SidebarItemViewModel> Tags { get; } = [];

    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new("Name", LibrarySort.Name),
        new("Recently played", LibrarySort.RecentlyPlayed),
        new("Recently added", LibrarySort.RecentlyAdded),
        new("Most played", LibrarySort.Playtime),
    ];

    /// <summary>The sample-data buttons are only shown in debug builds.</summary>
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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSplit), nameof(IsGrid), nameof(GridSpan))]
    private LibraryViewMode _viewMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(NoSelection))]
    private GameDetailsViewModel? _selectedDetails;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private GameEditorViewModel? _editor;

    public bool IsEditing => Editor is not null;

    private GameDetailsViewModel CreateDetails(Game game) =>
        new(game, _repository, ReloadAsync, StartEdit, PlayAsync);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _noticeText = string.Empty;

    public bool HasNotice => NoticeText.Length > 0;

    [ObservableProperty]
    private bool _isQuickViewOpen;

    [RelayCommand]
    private void CloseQuickView() => IsQuickViewOpen = false;

    [RelayCommand]
    private void OpenFullDetails()
    {
        IsQuickViewOpen = false;
        ViewMode = LibraryViewMode.Split;
    }

    private async Task PlayAsync(Game game)
    {
        var result = await _launcher.LaunchAsync(game);
        if (!result.Started)
        {
            NoticeText = result.Error ?? "The game could not be started.";
            return;
        }

        IsQuickViewOpen = false;
        NoticeText = $"Launched {game.Name}. Playtime is saved when you close it.";
        if (result.Finished is { } finished)
        {
            _ = Task.Run(async () =>
            {
                await finished;
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    NoticeText = string.Empty;
                    await ReloadAsync();
                    if (_selectedId == game.Id && await _repository.GetAsync(game.Id) is { } fresh)
                    {
                        SelectedDetails = CreateDetails(fresh);
                    }
                });
            });
        }
    }

    private void StartEdit(Game game) => Editor = new GameEditorViewModel(game, _repository, _artwork, _picker, CloseEditorAsync);

    private async Task CloseEditorAsync(bool saved)
    {
        Editor = null;
        if (!saved)
        {
            return;
        }

        await ReloadAsync();
        if (_selectedId is { } id && await _repository.GetAsync(id) is { } game)
        {
            SelectedDetails = CreateDetails(game);
        }
    }

    public bool HasSelection => SelectedDetails is not null;
    public bool NoSelection => SelectedDetails is null;
    public bool IsSplit => ViewMode == LibraryViewMode.Split;
    public bool IsGrid => ViewMode == LibraryViewMode.Grid;
    public int GridSpan => IsGrid ? 2 : 1;

    partial void OnSearchTextChanged(string value) => _ = ReloadAsync();

    partial void OnSelectedSortChanged(SortOption value) => _ = ReloadAsync();

    partial void OnViewModeChanged(LibraryViewMode value) => UiStateStore.Save(new UiState { ViewMode = value });

    [RelayCommand]
    private void ShowSplit() => ViewMode = LibraryViewMode.Split;

    [RelayCommand]
    private void ShowGrid() => ViewMode = LibraryViewMode.Grid;

    private void SelectItem(SidebarItemViewModel item)
    {
        foreach (var i in Collections.Concat(Tags))
        {
            i.IsSelected = ReferenceEquals(i, item);
        }

        FilterSelected?.Invoke();
        _ = ReloadAsync();
    }

    private void SelectCard(GameCardViewModel card) => _ = SelectCardAsync(card, openQuickView: true);

    private async Task SelectCardAsync(GameCardViewModel card, bool openQuickView = false)
    {
        NoticeText = string.Empty;
        _selectedId = card.Id;
        foreach (var g in Games)
        {
            g.IsSelected = ReferenceEquals(g, card);
        }

        var game = await _repository.GetAsync(card.Id);
        if (game is null || _selectedId != card.Id)
        {
            return;
        }

        SelectedDetails = CreateDetails(game);
        IsQuickViewOpen = openQuickView && ViewMode == LibraryViewMode.Grid;
    }

    public async Task ReloadAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();

        try
        {
            var active = Collections.Concat(Tags).FirstOrDefault(i => i.IsSelected);
            var query = new GameQuery(SearchText, active?.Filter ?? LibraryFilter.All, SelectedSort.Sort, active?.Tag);

            var games = await _repository.ListAsync(query, cts.Token);
            var counts = await _repository.GetCountsAsync(cts.Token);
            var tagCounts = await _repository.GetTagCountsAsync(cts.Token);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            Games.Clear();
            foreach (var g in games)
            {
                Games.Add(new GameCardViewModel(g, SelectCard) { IsSelected = g.Id == _selectedId });
            }

            ApplyCounts(counts);
            ApplyTags(tagCounts, active?.Tag);

            IsEmpty = Games.Count == 0;
            CountText = Games.Count == counts.All ? $"{counts.All} games" : $"{Games.Count} of {counts.All} games";

            if (SelectedDetails is null && Games.Count > 0)
            {
                await SelectCardAsync(Games[0]);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer search or filter replaced this one.
        }
    }

    private void ApplyCounts(LibraryCounts counts)
    {
        foreach (var c in Collections)
        {
            c.Count = c.Filter switch
            {
                LibraryFilter.Installed => counts.Installed,
                LibraryFilter.Favorites => counts.Favorites,
                LibraryFilter.Playing => counts.Playing,
                LibraryFilter.Completed => counts.Completed,
                LibraryFilter.Backlog => counts.Backlog,
                LibraryFilter.Missing => counts.Missing,
                _ => counts.All,
            };
        }
    }

    private void ApplyTags(IReadOnlyList<TagCount> tagCounts, string? selectedTag)
    {
        Tags.Clear();
        foreach (var t in tagCounts)
        {
            Tags.Add(new SidebarItemViewModel(t.Tag, LibraryFilter.All, t.Tag, SelectItem)
            {
                Count = t.Count,
                IsSelected = string.Equals(t.Tag, selectedTag, StringComparison.OrdinalIgnoreCase),
            });
        }

        // The selected tag no longer exists: fall back to All games.
        if (selectedTag is not null && !Tags.Any(t => t.IsSelected))
        {
            Collections[0].IsSelected = true;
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
            List<string> genres = i % 2 == 0 ? ["RPG", "Action"] : ["Adventure", "Strategy"];
            await _repository.AddAsync(new Game
            {
                Name = names[i],
                Developer = "Studio Name",
                Description = "Placeholder description for a sample game. Real text arrives with metadata.",
                ReleaseDate = new DateOnly(2015 + i % 9, 1 + i % 12, 1 + i),
                Genres = genres,
                Tags = [.. genres],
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

    [RelayCommand]
    private async Task ClearLibraryAsync()
    {
        var all = await _repository.ListAsync(new GameQuery());
        foreach (var g in all)
        {
            await _repository.RemoveAsync(g.Id);
        }

        _selectedId = null;
        SelectedDetails = null;
        await ReloadAsync();
    }
}
