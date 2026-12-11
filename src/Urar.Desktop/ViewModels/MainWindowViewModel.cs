using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Urar.Desktop.ViewModels;

public enum AppSection { Library, Discover, Statistics, Settings }

public sealed partial class MainWindowViewModel : ViewModelBase
{
    public MainWindowViewModel(LibraryViewModel library, SettingsViewModel settings, StatisticsViewModel statistics)
    {
        Statistics = statistics;
        Library = library;
        Settings = settings;

        library.AddFolderRequested = () => settings.AddFolderCommand.ExecuteAsync(null);
        library.FindGamesRequested = () => settings.ScanNowCommand.ExecuteAsync(null);

        // Picking a collection or tag in the sidebar always brings the Library forward.
        library.FilterSelected += () => Section = AppSection.Library;
    }

    public LibraryViewModel Library { get; }
    public SettingsViewModel Settings { get; }
    public StatisticsViewModel Statistics { get; }

    partial void OnSectionChanged(AppSection value)
    {
        if (value == AppSection.Statistics)
        {
            _ = Statistics.LoadAsync();
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLibrary), nameof(IsDiscover), nameof(IsStatistics), nameof(IsSettings), nameof(IsPlaceholder), nameof(PlaceholderText))]
    private AppSection _section = AppSection.Library;

    public bool IsLibrary => Section == AppSection.Library;
    public bool IsDiscover => Section == AppSection.Discover;
    public bool IsStatistics => Section == AppSection.Statistics;
    public bool IsSettings => Section == AppSection.Settings;
    public bool IsPlaceholder => Section is AppSection.Discover;
    public string PlaceholderText => $"{Section} arrives in a later step.";

    [RelayCommand] private void ShowLibrary() => Section = AppSection.Library;
    [RelayCommand] private void ShowDiscover() => Section = AppSection.Discover;
    [RelayCommand] private void ShowStatistics() => Section = AppSection.Statistics;
    [RelayCommand] private void ShowSettings() => Section = AppSection.Settings;
}
