using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Urar.Desktop.ViewModels;

public enum AppSection { Library, Discover, Statistics, Settings }

public sealed partial class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(LibraryViewModel library)
    {
        Library = library;

        // Picking a collection or tag in the sidebar always brings the Library forward.
        library.FilterSelected += () => Section = AppSection.Library;
    }

    public LibraryViewModel Library { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibrary), nameof(IsDiscover), nameof(IsStatistics), nameof(IsSettings), nameof(PlaceholderText))]
    private AppSection _section = AppSection.Library;

    public bool IsLibrary => Section == AppSection.Library;
    public bool IsDiscover => Section == AppSection.Discover;
    public bool IsStatistics => Section == AppSection.Statistics;
    public bool IsSettings => Section == AppSection.Settings;
    public string PlaceholderText => $"{Section} arrives in a later step.";

    [RelayCommand] private void ShowLibrary() => Section = AppSection.Library;
    [RelayCommand] private void ShowDiscover() => Section = AppSection.Discover;
    [RelayCommand] private void ShowStatistics() => Section = AppSection.Statistics;
    [RelayCommand] private void ShowSettings() => Section = AppSection.Settings;
}
