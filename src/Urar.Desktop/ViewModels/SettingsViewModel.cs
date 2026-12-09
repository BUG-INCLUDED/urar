using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Library;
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

    public SettingsViewModel(IScanLocationRepository locations, ILibraryScanner scanner, IFolderPicker picker, LibraryViewModel library, IDialogService dialogs)
    {
        _dialogs = dialogs;
        _locations = locations;
        _scanner = scanner;
        _picker = picker;
        _library = library;
    }

    public ObservableCollection<ScanLocationItemViewModel> Locations { get; } = [];

    public bool ShowDevTools => _library.ShowDevTools;

    public bool HasNoLocations => Locations.Count == 0;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private bool _scanOnStartup = UiStateStore.Load().ScanOnStartup;

    partial void OnScanOnStartupChanged(bool value) => UiStateStore.Update(s => s.ScanOnStartup = value);

    /// <summary>Loads the folder list and, unless turned off, rescans it when the app starts.</summary>
    public async Task StartupAsync()
    {
        await LoadAsync();
        if (ScanOnStartup && Locations.Any(l => l.IsEnabled))
        {
            await ScanNowAsync();
        }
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

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task ScanNowAsync()
    {
        IsScanning = true;
        _library.IsScanning = true;
        StatusText = "Scanning…";
        try
        {
            var result = await _scanner.ScanAsync();
            StatusText = $"Scan finished: {result.Added} added, {result.Restored} restored, {result.MarkedMissing} marked missing.";
            await _library.ReloadAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"The scan stopped: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
            _library.IsScanning = false;
        }
    }

    [RelayCommand]
    private async Task ClearLibraryAsync()
    {
        var confirmed = await _dialogs.ConfirmAsync(
            "Clear library",
            "Remove every game from your library, including hidden games and the artwork you added? Your game files are not touched. A scan can find your games again.",
            "Clear library");
        if (!confirmed)
        {
            return;
        }

        await _library.ClearLibraryAsync();
        StatusText = "Library cleared.";
    }

    [RelayCommand]
    private async Task RestoreRemovedAsync()
    {
        await _library.RestoreRemovedGamesAsync();
        StatusText = "Removed games are back in your library.";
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

    private bool CanScan() => !IsScanning;

    private Task SaveAsync(ScanLocation location) => _locations.UpdateAsync(location);

    private async Task RemoveAsync(ScanLocationItemViewModel item)
    {
        await _locations.RemoveAsync(item.Id);
        await LoadAsync();
        StatusText = "Folder removed. Games already found stay in your library.";
    }
}
