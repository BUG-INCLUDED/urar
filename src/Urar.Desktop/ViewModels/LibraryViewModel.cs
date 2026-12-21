using Urar.Application;
using Urar.Application.Metadata;
using Urar.Application.Statistics;
using Urar.Application.Steam;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Data;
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
    private readonly HashSet<Guid> _running = [];
    private Guid? _lastClickId;
    private DateTime _lastClickAt;
    private static readonly TimeSpan DoubleClickWindow = TimeSpan.FromMilliseconds(350);
    private Guid? _selectedId;

    private readonly MetadataService _metadata;
    private readonly SteamAchievementService _achievements;
    private readonly ISessionStore _sessionStore;

    public LibraryViewModel(IGameRepository repository, IArtworkStore artwork, IImagePicker picker, IGameLauncher launcher,
        IExecutablePicker exePicker, IShell shell, IDialogService dialogs, MetadataService metadata, ViewOptions options, SteamAchievementService achievements, ISessionStore sessionStore)
    {
        Options = options;
        _sessionStore = sessionStore;
        _achievements = achievements;
        options.PropertyChanged += (_, _) => UpdateListColumns();
        _metadata = metadata;
        _exePicker = exePicker;
        _shell = shell;
        _dialogs = dialogs;
        _repository = repository;
        _launcher = launcher;
        // The numbers update the moment a game closes, not after the short wait for a restart.
        _launcher.SessionSaved += (_, id) => Avalonia.Threading.Dispatcher.UIThread.Post(async () => await RefreshAfterSessionAsync(id));
        _artwork = artwork;
        _picker = picker;
        Collections =
        [
            new("All games", LibraryFilter.All, null, SelectItem) { IsSelected = true },
            new("Favorites", LibraryFilter.Favorites, null, SelectItem),
            new("Playing", LibraryFilter.Playing, null, SelectItem),
            new("Abandoned", LibraryFilter.Abandoned, null, SelectItem),
            new("Finished", LibraryFilter.Completed, null, SelectItem),
            new("Backlog", LibraryFilter.Backlog, null, SelectItem),
            new("Not installed", LibraryFilter.NotInstalled, null, SelectItem),
            new("Hidden", LibraryFilter.Hidden, null, SelectItem),
            new("Removed", LibraryFilter.Removed, null, SelectItem),
            new("Removed, not installed", LibraryFilter.RemovedNotInstalled, null, SelectItem),
        ];
        var remembered = UiStateStore.Load();
        _selectedSort = SortOptions.FirstOrDefault(o => o.Sort == remembered.Sort) ?? SortOptions[0];
        _viewMode = remembered.ViewMode == LibraryViewMode.List ? LibraryViewMode.List : LibraryViewMode.Grid;
        foreach (var c in Collections)
        {
            c.IsSelected = c.Filter == remembered.Collection;
        }

        if (!Collections.Any(c => c.IsSelected))
        {
            Collections[0].IsSelected = true;
        }
    }

    /// <summary>Raised when the user picks a collection or tag, so the shell can show the Library.</summary>
    public event Action? FilterSelected;

    public ObservableCollection<GameCardViewModel> Games { get; } = [];

    /// <summary>The same games cut into rows of <see cref="GridColumns"/>. The grid shows these, so only visible rows are drawn.</summary>
    public ObservableCollection<GameRowViewModel> GameRows { get; } = [];

    private void RebuildRows()
    {
        var columns = Math.Max(1, GridColumns);
        var all = Games.ToList();
        GameRows.Clear();
        for (var i = 0; i < all.Count; i += columns)
        {
            GameRows.Add(new GameRowViewModel(all.GetRange(i, Math.Min(columns, all.Count - i))));
        }
    }
    public IReadOnlyList<SidebarItemViewModel> Collections { get; }
    public ObservableCollection<SidebarItemViewModel> Tags { get; } = [];

    public bool HasTags => Tags.Count > 0;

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
    [ObservableProperty] private bool _showWelcome;
    [ObservableProperty] private bool _showEmptyHint;
    [ObservableProperty] private bool _isScanning;

    /// <summary>Set by the shell so the welcome screen can start the same flow as Settings → Add folder.</summary>
    public Func<Task>? AddFolderRequested { get; set; }

    [RelayCommand]
    private Task AddFolder() => AddFolderRequested?.Invoke() ?? Task.CompletedTask;

    /// <summary>Set by the shell so the welcome screen can run the same search as Settings → Scan now.</summary>
    public Func<Task>? FindGamesRequested { get; set; }

    [RelayCommand]
    private Task FindGames() => FindGamesRequested?.Invoke() ?? Task.CompletedTask;

    [RelayCommand]
    private async Task AddGameAsync()
    {
        var executable = await _exePicker.PickAsync(null);
        if (executable is null)
        {
            return;
        }

        var all = await _repository.ListAsync(new GameQuery(IncludeAll: true));
        var existing = all.FirstOrDefault(g => string.Equals(g.ExecutablePath, executable, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (existing.IsRemoved)
            {
                existing.IsRemoved = false;
                await _repository.UpdateAsync(existing);
                Say($"{existing.Name} is back in your library.");
                await ReloadAsync();
            }
            else
            {
                Say($"{existing.Name} is already in your library.");
            }

            return;
        }

        var (folder, name) = GameFolderDetector.DescribeExecutable(executable);
        var game = new Game
        {
            Name = name,
            SourceStore = SourceStore.Manual,
            InstallPath = folder,
            ExecutablePath = executable,
            IsInstalled = true,
            Developer = GameFolderDetector.DeveloperOf(executable),
        };
        await _repository.AddAsync(game);

        // Select it and open the editor so the name can be confirmed straight away.
        _selectedId = game.Id;
        SelectedDetails = CreateDetails(game);
        FilterSelected?.Invoke();
        await ReloadAsync();
        StartEdit(game);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGrid), nameof(IsList), nameof(RowStep))]
    private LibraryViewMode _viewMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(NoSelection), nameof(GridSpan))]
    private GameDetailsViewModel? _selectedDetails;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private GameEditorViewModel? _editor;

    public bool IsEditing => Editor is not null;

    /// <summary>The full-window screenshot viewer, opened by clicking a screenshot in the details.</summary>
    public ScreenshotViewerViewModel Viewer { get; } = new();

    private GameDetailsViewModel CreateDetails(Game game) =>
        new(game, action => RunGameActionAsync(game.Id, action), Viewer.Open, Options, g => _achievements.GetAsync(g), CloseDetails);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    private string _noticeText = string.Empty;

    public bool HasNotice => NoticeText.Length > 0;

    [ObservableProperty]
    private bool _noticeIsError;

    /// <summary>Shows a message above the library. Errors are drawn in red.</summary>
    private void Say(string text, bool error = false)
    {
        NoticeIsError = error && text.Length > 0;
        NoticeText = text;
    }

    [RelayCommand]
    private void DismissNotice() => Say(string.Empty);

    /// <summary>The card width the user asked for (Ctrl and the mouse wheel). The cards then stretch a little so each row is filled exactly.</summary>
    [ObservableProperty]
    private double _cardWidth = Math.Clamp(UiStateStore.Load().CardWidth ?? 132, 100, 240);

    private double _availableWidth;
    private double _effectiveWidth;

    partial void OnCardWidthChanged(double value)
    {
        UiStateStore.Update(s => s.CardWidth = value);
        Relayout();
    }

    /// <summary>Makes the cards bigger or smaller by one step. Cover height follows the standard 2:3 shape.</summary>
    public void ZoomCards(double step) => CardWidth = Math.Clamp(CardWidth + step, 100, 240);

    /// <summary>
    /// Called with the width of the games area as it changes, so the cards follow the window or the splitter
    /// smoothly instead of leaving a gap at the end of each row.
    /// </summary>
    public void SetAvailableWidth(double width)
    {
        _availableWidth = width;
        Relayout();
    }

    /// <summary>The list columns that are showing: the ones chosen in Settings, as many as fit the window.</summary>
    public ListColumns Columns { get; } = new();

    public ViewOptions Options { get; }

    private void UpdateListColumns()
    {
        // Room left for the optional columns: the window minus the cover, the name, the heart and the margins.
        var room = _availableWidth - 380;
        bool Fit(bool wanted, double width)
        {
            if (!wanted || room < width)
            {
                return false;
            }

            room -= width;
            return true;
        }

        // Most useful first, so a narrow window keeps those and drops the rest.
        Columns.ShowPlayed = Fit(Options.ListPlayed, 102);
        Columns.ShowStatus = Fit(Options.ListStatus, 122);
        Columns.ShowLastPlayed = Fit(Options.ListLastPlayed, 142);
        Columns.ShowReleased = Fit(Options.ListReleased, 112);
        Columns.ShowLaunches = Fit(Options.ListLaunches, 92);
        Columns.ShowGenres = Fit(Options.ListGenres, 182);
        Columns.ShowPublisher = Fit(Options.ListPublisher, 172);
        Columns.ShowDeveloper = Options.ListDeveloper;
    }

    private void Relayout()
    {
        UpdateListColumns();
        const double gap = 16;
        const double scrollbar = 18;
        var usable = _availableWidth - scrollbar;
        if (usable < 100)
        {
            return;
        }

        var columns = Math.Max(1, (int)Math.Floor((usable + gap) / (CardWidth + gap)));
        var width = Math.Max(80, Math.Floor(usable / columns - gap));
        if (columns != GridColumns)
        {
            GridColumns = columns;
            RebuildRows();
        }

        if (Math.Abs(width - _effectiveWidth) < 0.5)
        {
            return;
        }

        _effectiveWidth = width;
        foreach (var card in Games)
        {
            card.SetSize(width);
        }
    }

    /// <summary>Closes the details panel and clears the highlight.</summary>
    public void CloseDetails()
    {
        _selectedId = null;
        SelectedDetails = null;
        foreach (var g in Games)
        {
            g.IsSelected = false;
        }
    }

    [RelayCommand]
    private void CloseDetailsPanel() => CloseDetails();

    private async Task PlayAsync(Game game)
    {
        if (_running.Contains(game.Id))
        {
            Say($"{game.Name} is already running.");
            return;
        }

        var result = await _launcher.LaunchAsync(game);
        if (!result.Started)
        {
            Say(result.Error ?? "The game could not be started.", error: true);
            return;
        }

        if (result.Finished is not { } finished)
        {
            // Nothing is watching this game, so it is not marked as running (it could never be cleared).
            Say($"Launched {game.Name}. URAR could not find where it runs, so its play time is not recorded.");
            return;
        }

        Say($"Launched {game.Name}. Playtime is saved when you close it.");
        _running.Add(game.Id);
        MarkRunning(game.Id, true);
        _ = Task.Run(() => WatchSessionAsync(game.Id, finished));
    }

    /// <summary>Waits for a game's timing to end, then clears its running state whatever happened.</summary>
    private async Task WatchSessionAsync(Guid id, Task finished)
    {
        try
        {
            await finished;
        }
        catch (Exception ex)
        {
            AppLog.Error($"Timing of game {id} stopped with an error", ex);
        }

        try
        {
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
            {
                _running.Remove(id);
                Say(string.Empty);
                await RefreshAfterSessionAsync(id);
            });
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not refresh the library after game {id}", ex);
        }
    }

    /// <summary>Raised when a session was saved and the library has been refreshed, for pages that show play time.</summary>
    public event Action? SessionRecorded;

    private async Task RefreshAfterSessionAsync(Guid id)
    {
        await ReloadAsync();
        if (_selectedId == id && await _repository.GetAsync(id) is { } fresh)
        {
            SelectedDetails = CreateDetails(fresh);
        }

        SessionRecorded?.Invoke();
    }

    private void MarkRunning(Guid id, bool running)
    {
        foreach (var card in Games.Where(g => g.Id == id))
        {
            card.IsRunning = running;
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

        // A removed game is only a record of its history. It can be brought back or its folder opened, nothing else.
        if (game.IsRemoved && action is not (GameAction.Restore or GameAction.OpenFolder))
        {
            Say($"\"{game.Name}\" is removed. Restore it to use it again.");
            return;
        }

        switch (action)
        {
            case GameAction.Restore:
                if (await _repository.RestoreAsync(game.Id))
                {
                    Say($"{game.Name} is back in your library, with its history.");
                }

                // The list reloads and closes the details of a game that is no longer in it.
                await ReloadAsync();
                return;
            case GameAction.Play:
                await PlayAsync(game);
                return;
            case GameAction.Edit:
                        StartEdit(game);
                return;
            case GameAction.FetchInfo:
                await FetchInfoAsync(game);
                return;
            case GameAction.MatchGame:
                await MatchGameAsync(game);
                return;
            case GameAction.ShowInformation:
                await _dialogs.ShowInformationAsync(game.Id);
                await RefreshAsync(game.Id);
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
            case GameAction.ResetPlaytime:
                if (!await _dialogs.ConfirmAsync(
                        "Reset play time",
                        $"Clear the play time, launch count and last played date of \"{game.Name}\"?",
                        "Reset"))
                {
                    return;
                }

                if (_sessionStore is IPlaytimeWriter writer)
                {
                    // Totals and sessions are cleared together; nothing else about the game is written.
                    await writer.ResetAsync(game.Id);
                    await RefreshAsync(id);
                    return;
                }

                game.ResetPlaytime();
                await _sessionStore.RemoveForGameAsync(game.Id);
                break;
            case GameAction.ToggleFavorite:
                game.IsFavorite = !game.IsFavorite;
                break;
            case GameAction.ToggleHidden:
                game.IsHidden = !game.IsHidden;
                        if (_selectedId == id)
                {
                    _selectedId = null;
                    SelectedDetails = null;
                }

                break;
            case GameAction.ToggleFinished:
                game.Status = game.Status == PlayStatus.Completed ? PlayStatus.None : PlayStatus.Completed;
                break;
        }

        await _repository.UpdateAsync(game);
        await RefreshAsync(id);
    }

    private async Task FetchInfoAsync(Game game)
    {
        if (!_metadata.IsConfigured)
        {
            Say("The selected game information source needs a key. Open Settings → Game information to add it or pick another source.", error: true);
            return;
        }

        Say($"Looking up {game.Name}…");
        try
        {
            if (await _metadata.AutoMatchAsync(game))
            {
                Say($"Updated {game.Name}.");
            }
            else
            {
                Say($"No clear match for {game.Name}. Use Match game… to pick one.", error: true);
            }
        }
        catch (MetadataException ex)
        {
            Say(ex.Message, error: true);
        }

        await RefreshAsync(game.Id);
    }

    private async Task MatchGameAsync(Game game)
    {
        if (!_metadata.IsConfigured)
        {
            Say("The selected game information source needs a key. Open Settings → Game information to add it or pick another source.", error: true);
            return;
        }

        var choice = await _dialogs.PickMatchAsync(game.Name, _metadata.MatchSources, (source, query) => _metadata.SearchAsync(query, source));
        if (choice is null)
        {
            return;
        }

        var pick = choice.Match;

        // Choosing a match by hand is deliberate, so it may replace what was typed in. Ask first.
        var replaceEdits = false;
        if (game.OverriddenFields.Count > 0)
        {
            var replace = await _dialogs.ConfirmAsync(
                "Replace your edits?",
                $"You changed some details of {game.Name} by hand. Use the details and artwork from {pick.Name} instead? Anything the match has no value for stays as it is.",
                "Replace my edits");
            if (!replace)
            {
                return;
            }

            replaceEdits = true;
        }

        try
        {
            await _metadata.ApplyAsync(game, pick.ExternalId, replaceEdits, choice.SourceId);
            Say($"Updated {game.Name} from {pick.Name}.");
        }
        catch (MetadataException ex)
        {
            Say(ex.Message, error: true);
        }

        await RefreshAsync(game.Id);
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
            Say("The install folder was not found.", error: true);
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
            $"Remove \"{game.Name}\" from your library? Its play time and history are kept, and Removed in the sidebar can bring it back. Your game files are not touched.",
            "Remove");
        if (!confirmed)
        {
            return;
        }

        // Every game stays as a quiet record, whatever added it: its play time and sessions are the person's history,
        // and a scan or adding the same program again finds it instead of making a second one.
        game.IsRemoved = true;
        await _repository.UpdateAsync(game);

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
    public bool IsGrid => ViewMode == LibraryViewMode.Grid;
    public bool IsList => ViewMode == LibraryViewMode.List;
    public int GridSpan => HasSelection ? 1 : 3;

    /// <summary>How far the up and down arrow keys move: a whole row of cards, or one row of the list.</summary>
    public int RowStep => IsList ? 1 : GridColumns;

    public bool HasSearchText => SearchText.Length > 0;

    /// <summary>How many cards fit in one row. The view keeps this up to date for the arrow keys.</summary>
    public int GridColumns { get; set; } = 3;

    private readonly Debouncer _searchDelay = new(TimeSpan.FromMilliseconds(200));

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasSearchText));
        _ = ReloadAfterTypingAsync(value.Length == 0);
    }

    /// <summary>Waits for a pause in typing before searching. Clearing the box searches at once.</summary>
    private async Task ReloadAfterTypingAsync(bool immediate)
    {
        if (immediate)
        {
            _searchDelay.Cancel();
        }
        else if (!await _searchDelay.WaitAsync())
        {
            return;
        }

        await ReloadAsync();
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    /// <summary>Runs an action on the selected game. Used by keyboard shortcuts.</summary>
    public void RunOnSelected(GameAction action)
    {
        if (_selectedId is { } id)
        {
            _ = RunGameActionAsync(id, action);
        }
    }

    /// <summary>Moves the selection by a number of cards. Used by the arrow keys.</summary>
    public void MoveSelection(int delta)
    {
        if (Games.Count == 0)
        {
            return;
        }

        var current = Games.ToList().FindIndex(g => g.Id == _selectedId);
        var next = current < 0 ? 0 : Math.Clamp(current + delta, 0, Games.Count - 1);
        if (next != current)
        {
            _ = SelectCardAsync(Games[next]);
        }
    }

    partial void OnSelectedSortChanged(SortOption value)
    {
        UiStateStore.Update(s => s.Sort = value.Sort);
        _ = ReloadAsync();
    }

    partial void OnViewModeChanged(LibraryViewMode value) => UiStateStore.Update(s => s.ViewMode = value);

    [RelayCommand]
    private void ShowGrid() => ViewMode = LibraryViewMode.Grid;

    [RelayCommand]
    private void ShowList() => ViewMode = LibraryViewMode.List;

    private string? _linkGenre;
    private string? _linkDeveloper;

    public bool HasLinkFilter => _linkGenre is not null || _linkDeveloper is not null;
    public string LinkFilterText => _linkGenre is not null ? $"Genre: {_linkGenre}" : _linkDeveloper is not null ? $"Studio: {_linkDeveloper}" : string.Empty;

    private void SetLinkFilter(string? genre, string? developer)
    {
        _linkGenre = genre;
        _linkDeveloper = developer;
        OnPropertyChanged(nameof(HasLinkFilter));
        OnPropertyChanged(nameof(LinkFilterText));
    }

    [RelayCommand]
    private void ClearLinkFilter()
    {
        SetLinkFilter(null, null);
        _ = ReloadAsync();
    }

    /// <summary>Opens the Library showing one genre, one studio or one game, as asked by a click in Statistics.</summary>
    public async Task ShowLinkAsync(LibraryLink link)
    {
        SetLinkFilter(link.Genre, link.Developer);
        SearchText = string.Empty;
        foreach (var i in Collections.Concat(Tags))
        {
            i.IsSelected = i.Tag is null && i.Filter == (link.InHidden ? LibraryFilter.Hidden : LibraryFilter.All);
        }

        await ReloadAsync();
        if (link.GameId is { } id && Games.FirstOrDefault(g => g.Id == id) is { } card)
        {
            await SelectCardAsync(card);
        }
    }

    private void SelectItem(SidebarItemViewModel item)
    {
        SetLinkFilter(null, null);
        foreach (var i in Collections.Concat(Tags))
        {
            i.IsSelected = ReferenceEquals(i, item);
        }

        if (item.Tag is null)
        {
            UiStateStore.Update(s => s.Collection = item.Filter);
        }

        FilterSelected?.Invoke();
        _ = ReloadAsync();
    }

    private void SelectCard(GameCardViewModel card)
    {
        var now = DateTime.UtcNow;
        if (_lastClickId == card.Id && now - _lastClickAt < DoubleClickWindow)
        {
            // A second click on the same game launches it.
            _lastClickId = null;
            _ = RunGameActionAsync(card.Id, GameAction.Play);
            return;
        }

        _lastClickId = card.Id;
        _lastClickAt = now;

        // A slower click on the game that is already open closes its details, same as the X.
        if (_selectedId == card.Id && SelectedDetails is not null)
        {
            CloseDetails();
            return;
        }

        _ = SelectCardAsync(card);
    }

    private async Task SelectCardAsync(GameCardViewModel card)
    {
        Say(string.Empty);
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
    }

    public async Task ReloadAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource();

        try
        {
            var active = Collections.Concat(Tags).FirstOrDefault(i => i.IsSelected);
            var query = new GameQuery(SearchText, active?.Filter ?? LibraryFilter.All, SelectedSort.Sort, active?.Tag, Genre: _linkGenre, Developer: _linkDeveloper);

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
                var card = new GameCardViewModel(g, Options, Columns, SelectCard, c => _ = RunGameActionAsync(c.Id, GameAction.ToggleFavorite))
                {
                    IsSelected = g.Id == _selectedId,
                    IsRunning = _running.Contains(g.Id),
                };
                card.SetSize(_effectiveWidth > 0 ? _effectiveWidth : CardWidth);
                Games.Add(card);
            }

            RebuildRows();

            ApplyCounts(counts);
            ApplyTags(tagCounts, active?.Tag);

            IsEmpty = Games.Count == 0;
            ShowWelcome = IsEmpty && string.IsNullOrWhiteSpace(SearchText) && await _repository.CountAsync(cts.Token) == 0;
            ShowEmptyHint = IsEmpty && !ShowWelcome;
            CountText = active?.Filter == LibraryFilter.Hidden ? $"{Games.Count} hidden"
                : (active?.Filter is LibraryFilter.Removed or LibraryFilter.RemovedNotInstalled) ? $"{Games.Count} removed"
                : Games.Count == counts.All ? $"{counts.All} games"
                : $"{Games.Count} of {counts.All} games";

            if (_selectedId is { } open && Games.All(g => g.Id != open))
            {
                CloseDetails();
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
                LibraryFilter.Abandoned => counts.Abandoned,
                LibraryFilter.NotInstalled => counts.NotInstalled,
                LibraryFilter.Backlog => counts.Backlog,
                LibraryFilter.Missing => counts.Missing,
                LibraryFilter.Hidden => counts.Hidden,
                LibraryFilter.Removed => counts.Removed,
                LibraryFilter.RemovedNotInstalled => counts.RemovedNotInstalled,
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

        OnPropertyChanged(nameof(HasTags));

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
        var sessions = new List<Urar.Domain.Sessions.PlaySession>();

        for (var i = 0; i < names.Length; i++)
        {
            var played = i != 10;
            List<string> genres = i % 2 == 0 ? ["RPG", "Action"] : ["Adventure", "Strategy"];
            var sample = new Game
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
                Status = i % 7 == 0 ? PlayStatus.Completed : PlayStatus.None,
                TotalPlaytime = played ? TimeSpan.FromHours(rng.Next(5, 220)) : TimeSpan.Zero,
                LaunchCount = played ? rng.Next(1, 90) : 0,
                LastPlayedAtUtc = played ? now.AddDays(-rng.Next(0, 60)) : null,
            };
            await _repository.AddAsync(sample);

            // A few recorded sessions, so Statistics has something to show for the shorter ranges.
            for (var n = played ? rng.Next(3, 10) : 0; n > 0; n--)
            {
                var started = now.AddDays(-rng.Next(0, 45)).AddHours(-rng.Next(0, 10));
                var end = started.AddMinutes(rng.Next(30, 210));
                sessions.Add(new Urar.Domain.Sessions.PlaySession { GameId = sample.Id, StartedAtUtc = started, LastHeartbeatUtc = end, EndedAtUtc = end });
            }
        }

        await _sessionStore.AddAsync(sessions);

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

    /// <summary>Takes every game out of the library. Their play time and history are kept.</summary>
    public async Task ClearLibraryAsync()
    {
        await _repository.RemoveAllAsync();
        await ResetSelectionAndReloadAsync();
    }

    /// <summary>Permanently resets play time, launches and sessions of every game. Settings asks first.</summary>
    public async Task ClearStatisticsAsync()
    {
        if (_sessionStore is IPlaytimeWriter writer)
        {
            await writer.ResetAllAsync();
            await ReloadAsync();
        }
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
