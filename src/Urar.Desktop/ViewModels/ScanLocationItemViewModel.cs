using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Domain.Library;

namespace Urar.Desktop.ViewModels;

public sealed partial class ScanLocationItemViewModel : ObservableObject
{
    private readonly ScanLocation _location;
    private readonly Func<ScanLocation, Task> _save;

    public ScanLocationItemViewModel(ScanLocation location, Func<ScanLocation, Task> save, Func<ScanLocationItemViewModel, Task> remove)
    {
        _location = location;
        _save = save;
        _includeSubfolders = location.IncludeSubfolders;
        _isEnabled = location.IsEnabled;
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
    }

    public Guid Id => _location.Id;
    public string Path => _location.Path;
    public IAsyncRelayCommand RemoveCommand { get; }

    [ObservableProperty]
    private bool _includeSubfolders;

    [ObservableProperty]
    private bool _isEnabled;

    partial void OnIncludeSubfoldersChanged(bool value)
    {
        _location.IncludeSubfolders = value;
        _ = _save(_location);
    }

    partial void OnIsEnabledChanged(bool value)
    {
        _location.IsEnabled = value;
        _ = _save(_location);
    }
}
