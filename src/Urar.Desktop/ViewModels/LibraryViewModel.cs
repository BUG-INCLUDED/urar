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
    private readonly IExecutablePicker _exePicker;
    private readonly IShell _shell;
    private readonly IDialogService _dialogs;
    private CancellationTokenSource? _loadCts;
    private Guid? _selectedId;

    public LibraryViewModel(IGameRepository repository, IArtworkStore artwork, IImagePicker picker, IGameLauncher launcher,
        IExecutablePicker exePicker, IShell shell, IDialogService dialogs)
    {
        _exePicker = exePicker;
        _shell = shell;
        _dialogs = dialogs;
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
            new("Hidden", LibraryFilter.Hidden, null, SelectItem),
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
        new(game, action => RunGameActionAsync(game.Id, action));

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _noticeText = string.Empty;

    public bool HasNotice => NoticeText.Length > 0;

    [ObservableProperty]
    private bool _isQuickViewOpen;

    [RelayCommand]
    private void CloseQuickView() => IsQuickViewOpen = false;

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

    /// <summary>Runs one action on one game. Used by buttons, the ••• menu and the right-click menu.</summary>
    public async Task RunGameActionAsync(Guid id, GameAction action)
    {
        var game = await _repository.GetAsync(id);
        if (game is null)
        {
            return;
        }

        switch (action)
        {
            case GameAction.Play:
                await PlayAsync(game);
                return;
            case GameAction.Edit:
                IsQuickViewOpen = false;
                StartEdit(game);
                return;
            case GameAction.OpenFolder:
                OpenFolder(game);
                return;
            case GameAction.ChooseExecutable:
                await ChooseExecutableAsync(game);
                return;
            case GameAction.Remove:
                await RemoveGameAsync(game);
                return;
            case GameAction.ToggleFavorite:
                game.IsFavorite = !game.IsFavorite;
                break;
            case GameAction.ToggleHidden:
                game.IsHidden = !game.IsHidden;
                IsQuickViewOpen = false;
                if (_selectedId == id)
                {
                    _selectedId = null;
                    SelectedDetails = null;
                }

                break;
            case GameAction.StatusPlaying:
                game.Status = PlayStatus.Playing;
                break;
            case GameAction.StatusCompleted:
                game.Status = PlayStatus.Completed;
                break;
            case GameAction.StatusBacklog:
                game.Status = PlayStatus.Backlog;
                break;
            case GameAction.StatusNone:
                game.Status = PlayStatus.None;
                break;
        }

        await _repository.UpdateAsync(game);
        await RefreshAsync(id);
    }

    private async Task RefreshAsync(Guid id)
    {
        await ReloadAsync();
        if (_selectedId == id && await _repository.GetAsync(id) is { } fresh)
        {
            SelectedDetails = CreateDetails(fresh);
        }
    }

    private void OpenFolder(Game game)
    {
        if (string.IsNullOrWhiteSpace(game.InstallPath) || !Directory.Exists(game.InstallPath))
        {
            NoticeText = "The install folder was not found.";
            return;
        }

        _shell.OpenFolder(game.InstallPath);
    }

    private async Task ChooseExecutableAsync(Game game)
    {
        var path = await _exePicker.PickAsync(game.InstallPath);
        if (path is null)
        {
            return;
        }

        game.ExecutablePath = path;
        game.NeedsExecutableCheck = false;
        await _repository.UpdateAsync(game);
        await RefreshAsync(game.Id);
    }

    private async Task RemoveGameAsync(Game game)
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Remove from library",
            $"Remove \"{game.Name}\" from your library? Your game files are not touched.",
            "Remove");
        if (!confirmed)
        {
            return;
        }

        IsQuickViewOpen = false;
        if (game.SourceStore == SourceStore.Manual)
        {
            await _repository.RemoveAsync(game.Id);
        }
        else
        {
            // Scanned games stay as a quiet record so the next scan does not add them back.
            game.IsRemoved = true;
            await _repository.UpdateAsync(game);
        }

        if (_selectedId == game.Id)
        {
            _selectedId = null;
            SelectedDetails = null;
        }

        await ReloadAsync();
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
            CountText = active?.Filter == LibraryFilter.Hidden ? $"{Games.Count} hidden"
                : Games.Count == counts.All ? $"{counts.All} games"
                : $"{Games.Count} of {counts.All} games";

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
                LibraryFilter.Hidden => counts.Hidden,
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

    public async Task AddSampleGamesAsync()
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
                SourceId = $"sample:{Guid.NewGuid():N}",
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

    public async Task RemoveSampleGamesAsync()
    {
        foreach (var g in await _repository.ListAsync(new GameQuery(IncludeAll: true)))
        {
            if (g.SourceId is not null && g.SourceId.StartsWith("sample:", StringComparison.Ordinal))
            {
                await _repository.RemoveAsync(g.Id);
            }
        }

        await ResetSelectionAndReloadAsync();
    }

    public async Task ClearLibraryAsync()
    {
        await _repository.ClearAsync();
        await ResetSelectionAndReloadAsync();
    }

    public async Task RestoreRemovedGamesAsync()
    {
        await _repository.RestoreRemovedAsync();
        await ReloadAsync();
    }

    private async Task ResetSelectionAndReloadAsync()
    {
        _selectedId = null;
        SelectedDetails = null;
        await ReloadAsync();
    }
}
