using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Library;
using Urar.Application.Metadata;
using Urar.Data;
using Urar.Desktop.Services;
using Urar.Domain.Library;

namespace Urar.Desktop.ViewModels;

public sealed partial class SettingsViewModel : ViewModelBase
{
    private readonly IScanLocationRepository _locations;
    private readonly ILibraryScanner _scanner;
    private readonly IFolderPicker _picker;
    private readonly LibraryViewModel _library;
    private readonly IDialogService _dialogs;
    private readonly IMetadataCredentialStore _credentials;
    private readonly MetadataProviderCatalog _catalog;
    private readonly IMetadataSettings _metadataSettings;
    private readonly MetadataService _metadata;
    private readonly IShell _shell;
    private readonly IStoreImporter _stores;

    public SettingsViewModel(IScanLocationRepository locations, ILibraryScanner scanner, IFolderPicker picker, LibraryViewModel library, IDialogService dialogs,
        IMetadataCredentialStore credentials, MetadataProviderCatalog catalog, IMetadataSettings metadataSettings, MetadataService metadata, IShell shell, IStoreImporter stores, ViewOptions options, SteamAccountViewModel steam,
        BackupService backup, IBackupPicker backupPicker)
    {
        _backup = backup;
        _backupPicker = backupPicker;
        Options = options;
        Steam = steam;
        Themes = [.. AppThemes.All.Select(t => new ThemeChoiceViewModel(t, t.Id == AppThemes.Find(options.Theme).Id))];
        _stores = stores;
        _credentials = credentials;
        _catalog = catalog;
        _metadataSettings = metadataSettings;
        SourceOptions = [new SourceOption(null, "Automatic (recommended)"), .. catalog.All.Select(p => new SourceOption(p.Id, $"{p.Name}{(p.NeedsKey ? " (needs your key)" : " (no key needed)")}"))];
        _selectedSource = SourceOptions.FirstOrDefault(o => o.Id == metadataSettings.DefaultProviderId) ?? SourceOptions[0];
        _metadata = metadata;
        _shell = shell;
        if (credentials.Load() is { } saved)
        {
            _clientId = saved.ClientId;
            _clientSecret = saved.ClientSecret;
            _metadataStatus = "Key saved.";
        }

        _dialogs = dialogs;
        _locations = locations;
        _scanner = scanner;
        _picker = picker;
        _library = library;
    }

    public ViewOptions Options { get; }

    public IReadOnlyList<ThemeChoiceViewModel> Themes { get; }

    [RelayCommand]
    private void SelectTheme(ThemeChoiceViewModel choice)
    {
        Options.Theme = choice.Id;
        AppThemes.Apply(choice.Id);
        foreach (var t in Themes)
        {
            t.IsSelected = ReferenceEquals(t, choice);
        }
    }

    /// <summary>The settings page shows one group at a time, so it never becomes one long scroll.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibraryTab), nameof(IsAppearanceTab), nameof(IsInformationTab), nameof(IsSteamTab), nameof(IsMaintenanceTab))]
    private string _tab = "Library";

    public bool IsLibraryTab => Tab == "Library";
    public bool IsAppearanceTab => Tab == "Appearance";
    public bool IsInformationTab => Tab == "Information";
    public bool IsSteamTab => Tab == "Steam";
    public bool IsMaintenanceTab => Tab == "Maintenance";

    public string VersionText => $"URAR {AppInfo.Version}";

    [RelayCommand]
    private void ShowTab(string name) => Tab = name;

    /// <summary>Adding one game by hand lives here now, next to the folders.</summary>
    [RelayCommand]
    private Task AddGame() => _library.AddGameCommand.ExecuteAsync(null);

    public LibraryViewModel Library => _library;

    public ObservableCollection<ScanLocationItemViewModel> Locations { get; } = [];

    public bool ShowDevTools => _library.ShowDevTools;

    public bool HasNoLocations => Locations.Count == 0;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _statusIsError;

    [RelayCommand]
    private void DismissStatus()
    {
        StatusText = string.Empty;
        StatusIsError = false;
    }

    [RelayCommand]
    private void DismissMetadataStatus()
    {
        MetadataStatus = string.Empty;
        MetadataIsError = false;
    }

    [ObservableProperty]
    private bool _importStores = UiStateStore.Load().ImportStores;

    partial void OnImportStoresChanged(bool value) => UiStateStore.Update(s => s.ImportStores = value);

    /// <summary>Loads the folder list and rescans it every time the app starts.</summary>
    public async Task StartupAsync()
    {
        await LoadAsync();
        await ScanNowAsync();
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanNowCommand))]
    private bool _isScanning;

    public async Task LoadAsync()
    {
        Locations.Clear();
        foreach (var l in await _locations.ListAsync())
        {
            Locations.Add(new ScanLocationItemViewModel(l, SaveAsync, RemoveAsync));
        }

        OnPropertyChanged(nameof(HasNoLocations));
    }

    [RelayCommand]
    private async Task AddFolderAsync()
    {
        var path = await _picker.PickAsync();
        if (path is null)
        {
            return;
        }

        await _locations.AddAsync(path);
        await LoadAsync();
        await ScanNowAsync();
    }

    private CancellationTokenSource? _scanCancel;

    [RelayCommand]
    private void CancelScan() => _scanCancel?.Cancel();

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanNowAsync()
    {
        _scanCancel = new CancellationTokenSource();
        var ct = _scanCancel.Token;
        IsScanning = true;
        _library.IsScanning = true;
        StatusIsError = false;
        StatusText = "Scanning…";
        try
        {
            // Reading folders and store files can take a while, so it runs off the window's thread.
            var stores = ImportStores ? await Task.Run(() => _stores.ImportAsync(ct), ct) : new StoreImportResult(0, 0, 0);
            var result = await Task.Run(() => _scanner.ScanAsync(ct), ct);
            var fromStores = stores.Added + stores.Linked > 0 ? $" {stores.Added} from Steam, Epic or GOG, {stores.Linked} linked." : string.Empty;
            StatusText = $"Scan finished: {result.Added + stores.Added} added, {result.Restored} restored, {result.MarkedMissing} marked missing.{fromStores}";
            await _library.ReloadAsync();
        }
        catch (OperationCanceledException)
        {
            StatusText = "Scan cancelled. Nothing was removed; games found so far were kept.";
            await _library.ReloadAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn("The scan stopped", ex);
            StatusText = $"The scan stopped: {ex.Message}";
            StatusIsError = true;
        }
        finally
        {
            _scanCancel?.Dispose();
            _scanCancel = null;
            IsScanning = false;
            _library.IsScanning = false;
        }
    }

    private readonly BackupService _backup;
    private readonly IBackupPicker _backupPicker;

    [RelayCommand]
    private async Task BackUpLibraryAsync()
    {
        var path = await _backupPicker.PickSaveAsync($"URAR backup {DateTime.Now:yyyy-MM-dd}.urar");
        if (path is null)
        {
            return;
        }

        try
        {
            StatusText = "Saving your backup…";
            StatusIsError = false;
            var info = await _backup.CreateAsync(path);
            StatusText = $"Backup saved: {info.GameCount} games, with your artwork.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText = "The backup could not be saved: " + ex.Message;
            StatusIsError = true;
        }
    }

    [RelayCommand]
    private async Task RestoreFromBackupAsync()
    {
        var path = await _backupPicker.PickOpenAsync();
        if (path is null)
        {
            return;
        }

        try
        {
            var info = _backup.Peek(path);
            var confirmed = await _dialogs.ConfirmAsync(
                "Restore from backup",
                $"Replace your library with this backup ({info.GameCount} games, saved {info.CreatedUtc.ToLocalTime():d MMM yyyy})? " +
                "A copy of your current library is kept first. URAR closes when it is done; open it again to see the restored library.",
                "Restore");
            if (!confirmed)
            {
                return;
            }

            StatusText = "Restoring…";
            StatusIsError = false;
            await _backup.RestoreAsync(path);
            (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.Shutdown();
        }
        catch (Exception ex) when (ex is BackupException or IOException or UnauthorizedAccessException)
        {
            StatusText = (ex is BackupException { LibraryChanged: true } ? string.Empty : "Nothing was changed. ") + ex.Message;
            StatusIsError = true;
        }
    }

    [RelayCommand]
    private async Task ClearLibraryAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Clear library",
            "Remove every game from your library, including hidden ones? Their play time and history are kept, so Statistics does not change. Restore removed games in Settings brings them back, and a scan will not add them back on its own. Your game files are not touched.",
            "Clear library");
        if (!confirmed)
        {
            return;
        }

        await _library.ClearLibraryAsync();
        StatusText = "Library cleared. Play history is kept.";
    }

    [RelayCommand]
    private async Task ClearStatisticsAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Clear statistics",
            "Permanently reset play time, launch counts and last played dates for every game, including hidden and removed ones, and delete all play sessions? Statistics will start from zero. This cannot be undone, and only a backup made before restores it. Your games, details and artwork stay.",
            "Clear statistics");
        if (!confirmed)
        {
            return;
        }

        await _library.ClearStatisticsAsync();
        StatusText = "Statistics cleared.";
    }

    [RelayCommand]
    private async Task RestoreRemovedAsync()
    {
        await _library.RestoreRemovedGamesAsync();
        StatusText = "Removed games are back in your library, with their history.";
    }

    [RelayCommand]
    private async Task AddSampleGamesAsync()
    {
        await _library.AddSampleGamesAsync();
        StatusText = "Sample games added.";
    }

    [RelayCommand]
    private async Task RemoveSampleGamesAsync()
    {
        await _library.RemoveSampleGamesAsync();
        StatusText = "Sample games removed.";
    }

    public SteamAccountViewModel Steam { get; }

    public IReadOnlyList<SourceOption> SourceOptions { get; }

    [ObservableProperty]
    private SourceOption _selectedSource;

    partial void OnSelectedSourceChanged(SourceOption value)
    {
        _metadataSettings.DefaultProviderId = value.Id;
        var active = _catalog.Default;
        MetadataIsError = active.NeedsKey && !active.IsConfigured;
        MetadataStatus = MetadataIsError
            ? $"{active.Name} needs your key. Add it below, or pick a source that needs none."
            : $"Game information now comes from {active.Name}.";
    }

    [ObservableProperty]
    private string _clientId = string.Empty;

    [ObservableProperty]
    private string _clientSecret = string.Empty;

    [ObservableProperty]
    private bool _metadataIsError;

    /// <summary>Which sources will answer a lookup right now, in order.</summary>
    public string ReadyText
    {
        get
        {
            var names = _catalog.Enabled.Where(p => p.IsConfigured).Select(p => p.Name).ToList();
            return names.Count == 0 ? "No source is ready: lookups will not run." : "Ready: " + string.Join(", then ", names) + ".";
        }
    }

    partial void OnMetadataStatusChanged(string value) => OnPropertyChanged(nameof(ReadyText));

    [ObservableProperty]
    private string _metadataStatus = "No IGDB key added. Lookups use Steam Store and GOG, which need none.";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FetchAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(RefreshAllCommand))]
    [NotifyCanExecuteChangedFor(nameof(UndoFetchCommand))]
    [NotifyCanExecuteChangedFor(nameof(ReviewUnmatchedCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveKeyCommand))]
    private bool _isFetching;

    [RelayCommand]
    private async Task ShowSourcesAsync()
    {
        await _dialogs.ShowSourcesAsync();
        var enabled = string.Join(", ", _catalog.Enabled.Select(p => p.Name));
        MetadataIsError = false;
        MetadataStatus = $"Asking: {enabled}.";
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        Directory.CreateDirectory(UrarDatabase.DefaultDirectory);
        _shell.OpenFolder(UrarDatabase.DefaultDirectory);
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        Directory.CreateDirectory(AppLog.DefaultDirectory);
        _shell.OpenFolder(AppLog.DefaultDirectory);
    }

    [RelayCommand]
    private void OpenSourceCode() => _shell.OpenUrl(AppInfo.Repository);

    [RelayCommand]
    private void OpenLicences() => _shell.OpenUrl(AppInfo.Repository + "/blob/main/THIRD-PARTY-NOTICES.md");

    [RelayCommand]
    private void OpenTwitchConsole() => _shell.OpenUrl("https://dev.twitch.tv/console/apps");

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task SaveKeyAsync()
    {
        var id = ClientId.Trim();
        var secret = ClientSecret.Trim();
        if (id.Length == 0 || secret.Length == 0)
        {
            // An empty box is never read as "forget the key": that has its own button.
            MetadataIsError = true;
            MetadataStatus = "Enter both the Client ID and the Client secret. To forget a saved key, use Remove key.";
            return;
        }

        // The new key is tried before it replaces anything: if Twitch does not accept it, the saved key stays.
        var previous = _credentials.Load();
        var accepted = false;
        _credentials.Save(new MetadataCredentials(id, secret));
        IsFetching = true;
        MetadataIsError = false;
        MetadataStatus = "Checking the key…";
        try
        {
            var problem = await (_catalog.All.FirstOrDefault(p => p.NeedsKey) ?? _catalog.Default).CheckConnectionAsync();
            accepted = problem is null;
            MetadataIsError = !accepted;
            MetadataStatus = problem is null
                ? "Connected to IGDB."
                : problem + (previous is null ? " The key was not saved." : " Your previous key is still in use.");
        }
        finally
        {
            if (!accepted)
            {
                _credentials.Save(previous);
            }

            IsFetching = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task RemoveKeyAsync()
    {
        if (_credentials.Load() is null)
        {
            MetadataIsError = false;
            MetadataStatus = "No IGDB key is saved.";
            return;
        }

        var go = await _dialogs.ConfirmAsync(
            "Remove your IGDB key?",
            "URAR forgets the key stored on this computer and stops asking IGDB. Game information you already fetched stays. You can add a key again later.",
            "Remove key");
        if (!go)
        {
            return;
        }

        _credentials.Save(null);
        ClientId = string.Empty;
        ClientSecret = string.Empty;
        MetadataIsError = false;
        MetadataStatus = "Key removed. IGDB is no longer used.";
    }

    private CancellationTokenSource? _fetchCancel;

    [ObservableProperty]
    private bool _canUndoFetch;

    [RelayCommand]
    private void CancelFetch() => _fetchCancel?.Cancel();

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task UndoFetchAsync()
    {
        IsFetching = true;
        try
        {
            var restored = await _metadata.UndoLastRunAsync();
            await _library.ReloadAsync();
            MetadataIsError = false;
            MetadataStatus = $"Undone: {restored} games are back as they were before the last fetch.";
        }
        finally
        {
            IsFetching = false;
            CanUndoFetch = _metadata.CanUndo;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task RefreshAllAsync()
    {
        if (!_metadata.IsConfigured)
        {
            MetadataIsError = true;
            MetadataStatus = $"{_catalog.Default.Name} needs your key. Add and save it first, or choose a source that needs none.";
            return;
        }

        var sources = string.Join(", ", _catalog.Enabled.Select(p => p.Name));
        var go = await _dialogs.ConfirmAsync(
            "Refresh every game?",
            $"URAR will ask {sources} about every game in your library again and merge the answers. " +
            "Details you edited by hand are kept. You can cancel while it runs, and undo it afterwards.",
            "Refresh all");
        if (!go)
        {
            return;
        }

        await RunBulkAsync(onlyUnmatched: false, reviewUnmatched: false);
    }

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task FetchAllAsync()
    {
        if (!_metadata.IsConfigured)
        {
            MetadataIsError = true;
            MetadataStatus = $"{_catalog.Default.Name} needs your key. Add and save it first, or choose a source that needs none.";
            return;
        }

        await RunBulkAsync(onlyUnmatched: true, reviewUnmatched: true);
    }

    private async Task RunBulkAsync(bool onlyUnmatched, bool reviewUnmatched)
    {
        IReadOnlyList<UnmatchedGame> pending = [];
        IsFetching = true;
        _fetchCancel = new CancellationTokenSource();
        try
        {
            MetadataIsError = false;
            var progress = new Progress<string>(text => MetadataStatus = text);
            var result = await _metadata.RefreshLibraryAsync(onlyUnmatched, progress, _fetchCancel.Token);
            MetadataIsError = result.Error is not null;
            MetadataStatus = result.Error is not null
                ? $"Stopped: {result.Error} ({result.Matched} matched so far.)"
                : result.Cancelled
                    ? $"Cancelled. {result.Matched} games were updated before it stopped."
                    : result.Unmatched == 0
                        ? $"Done: all {result.Matched} games matched."
                        : $"Done: {result.Matched} matched. {result.Unmatched} were not recognised: {NamesText(result.UnmatchedNames)}";
            await _library.ReloadAsync();
            if (result.Error is null && !result.Cancelled && reviewUnmatched)
            {
                pending = result.UnmatchedGames ?? [];
            }
        }
        finally
        {
            _fetchCancel.Dispose();
            _fetchCancel = null;
            IsFetching = false;
            CanUndoFetch = _metadata.CanUndo;
        }

        // Games that were not recognised get a page each, so they can be matched by hand right away.
        if (pending.Count > 0)
        {
            await ReviewAsync(pending);
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseMetadata))]
    private async Task ReviewUnmatchedAsync()
    {
        if (!_metadata.IsConfigured)
        {
            MetadataIsError = true;
            MetadataStatus = $"{_catalog.Default.Name} needs your key. Add and save it first, or choose a source that needs none.";
            return;
        }

        var pending = await _metadata.FindUnmatchedAsync();
        if (pending.Count == 0)
        {
            MetadataIsError = false;
            MetadataStatus = "Every game already has information.";
            return;
        }

        await ReviewAsync(pending);
    }

    private async Task ReviewAsync(IReadOnlyList<UnmatchedGame> pending)
    {
        IsFetching = true;
        try
        {
            var items = pending.Select(u => new ReviewItem(u.Id, u.Name, u.Folder)).ToList();
            var matched = await _dialogs.ReviewMatchesAsync(
                items,
                query => _metadata.SearchAsync(query),
                (id, match) => _metadata.ApplyToGameAsync(id, match.ExternalId));
            await _library.ReloadAsync();
            MetadataIsError = false;
            MetadataStatus = $"Matched {matched} of {items.Count} games by hand. {items.Count - matched} left without information.";
        }
        finally
        {
            IsFetching = false;
        }
    }

    private static string NamesText(IReadOnlyList<string>? names)
    {
        if (names is null || names.Count == 0)
        {
            return string.Empty;
        }

        var shown = string.Join(", ", names.Take(8));
        return names.Count > 8 ? $"{shown} and {names.Count - 8} more." : $"{shown}.";
    }

    private bool CanUseMetadata() => !IsFetching;

    private bool CanScan() => !IsScanning;

    private Task SaveAsync(ScanLocation location) => _locations.UpdateAsync(location);

    private async Task RemoveAsync(ScanLocationItemViewModel item)
    {
        await _locations.RemoveAsync(item.Id);
        await LoadAsync();
        StatusText = "Folder removed. Games already found stay in your library.";
    }
}

/// <summary>One choice in the "default source" list. A null id means automatic.</summary>
public sealed record SourceOption(string? Id, string Label);
