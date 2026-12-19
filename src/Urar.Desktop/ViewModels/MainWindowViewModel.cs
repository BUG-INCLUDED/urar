using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Urar.Desktop.ViewModels;

public enum AppSection { Library, Statistics, Settings }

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

        // A game that ends while Statistics is open updates it, instead of leaving old numbers on the page.
        library.SessionRecorded += () =>
        {
            if (Section == AppSection.Statistics)
            {
                _ = statistics.LoadAsync();
            }
        };

        // A click on a game, genre or studio in Statistics opens the Library showing just that.
        statistics.OpenInLibrary = link =>
        {
            Section = AppSection.Library;
            _ = library.ShowLinkAsync(link);
        };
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
    [NotifyPropertyChangedFor(nameof(IsLibrary), nameof(IsStatistics), nameof(IsSettings))]
    private AppSection _section = AppSection.Library;

    public bool IsLibrary => Section == AppSection.Library;
    public bool IsStatistics => Section == AppSection.Statistics;
    public bool IsSettings => Section == AppSection.Settings;

    [RelayCommand] private void ShowLibrary() => Section = AppSection.Library;
    [RelayCommand] private void ShowStatistics() => Section = AppSection.Statistics;
    [RelayCommand] private void ShowSettings() => Section = AppSection.Settings;
}
