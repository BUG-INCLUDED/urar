using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Urar.Desktop.ViewModels;

/// <summary>The full-window screenshot viewer: one large picture, arrows to move, a click or Esc to close.</summary>
public sealed partial class ScreenshotViewerViewModel : ObservableObject
{
    private IReadOnlyList<string> _paths = [];

    [ObservableProperty]
    private bool _isOpen;

    [ObservableProperty]
    private Bitmap? _currentImage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CounterText))]
    private int _index;

    public bool HasMany => _paths.Count > 1;
    public string CounterText => _paths.Count == 0 ? string.Empty : $"{Index + 1} / {_paths.Count}";

    public void Open(IReadOnlyList<string> paths, int index)
    {
        if (paths.Count == 0)
        {
            return;
        }

        _paths = paths;
        OnPropertyChanged(nameof(HasMany));
        Index = Math.Clamp(index, 0, paths.Count - 1);
        Show();
        IsOpen = true;
    }

    [RelayCommand]
    private void Next()
    {
        if (_paths.Count > 1)
        {
            Index = (Index + 1) % _paths.Count;
            Show();
        }
    }

    [RelayCommand]
    private void Previous()
    {
        if (_paths.Count > 1)
        {
            Index = (Index - 1 + _paths.Count) % _paths.Count;
            Show();
        }
    }

    [RelayCommand]
    private void Close()
    {
        IsOpen = false;
        CurrentImage = null;
    }

    // Large enough to fill a big screen without keeping a huge picture in memory.
    private void Show() => CurrentImage = ImageLoader.Load(_paths[Index], 2200);
}
