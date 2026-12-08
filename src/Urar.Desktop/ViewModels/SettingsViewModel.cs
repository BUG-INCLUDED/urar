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

    public SettingsViewModel(IScanLocationRepository locations, ILibraryScanner scanner, IFolderPicker picker, LibraryViewModel library)
    {
        _locations = locations;
        _scanner = scanner;
        _picker = picker;
        _library = library;
    }

    public ObservableCollection<ScanLocationItemViewModel> Locations { get; } = [];

    public bool HasNoLocations => Locations.Count == 0;

    [ObservableProperty]
    private string _statusText = string.Empty;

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
        }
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
