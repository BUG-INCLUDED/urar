using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Application.Metadata;
using Urar.Application.Statistics;
using Urar.Application.Steam;
using Urar.Data;
using Urar.Data.Igdb;
using Urar.Data.Stores;
using Urar.Data.Steam;
using Urar.Data.Gog;
using Urar.Desktop.Services;
using Urar.Desktop.ViewModels;

namespace Urar.Desktop;

public partial class App : Avalonia.Application
{
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private bool _crashWindowOpen;

    public override void OnFrameworkInitializationCompleted()
    {
        AppLog.Info($"URAR {AppInfo.Version} starting");
        Avalonia.Threading.Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            AppLog.Error("Unhandled error in the interface", e.Exception);
            ShowCrash(CrashReport.From(e.Exception, isFatal: false));
        };

        try
        {
            StartUp();
        }
        catch (Exception ex)
        {
            AppLog.Error("URAR could not start", ex);
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
            {
                lifetime.MainWindow = new CrashWindow(CrashReport.From(ex, isFatal: true));
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowCrash(CrashReport report)
    {
        if (_crashWindowOpen)
        {
            return;
        }

        try
        {
            _crashWindowOpen = true;
            var window = new CrashWindow(report);
            window.Closed += (_, _) => _crashWindowOpen = false;
            window.Show();
        }
        catch (Exception ex)
        {
            _crashWindowOpen = false;
            AppLog.Error("Could not show the error window", ex);
        }
    }

    private void StartUp()
    {
        if (LibraryBackup.RecoverInterruptedRestore(UrarDatabase.DefaultDatabasePath, ArtworkStore.DefaultDirectory))
        {
            AppLog.Warn("A restore was cut short last time. The library and artwork from before it were put back.");
        }

        var factory = UrarDatabase.CreateFactory(UrarDatabase.DefaultDatabasePath);
        UrarDatabase.InitializeAsync(factory, backupDirectory: UrarDatabase.DefaultBackupDirectory).GetAwaiter().GetResult();

        var services = new ServiceCollection();
        services.AddSingleton(factory);
        services.AddSingleton<IGameRepository, GameRepository>();
        services.AddSingleton<IArtworkStore>(new ArtworkStore(ArtworkStore.DefaultDirectory));
        services.AddSingleton<IGameLauncher, GameLauncher>();
        services.AddSingleton<IMetadataCredentialStore>(new MetadataCredentialStore(MetadataCredentialStore.DefaultPath));
        services.AddSingleton<IMetadataSettings, MetadataSettings>();
        services.AddSingleton<IMetadataPreferences>(new MetadataPreferencesStore(MetadataPreferencesStore.DefaultPath));
        services.AddSingleton<IMetadataSnapshotStore, MetadataSnapshotStore>();
        services.AddSingleton(sp =>
        {
            var http = Network.CreateClient();
            return new MetadataProviderCatalog(
                [
                    new SteamStoreMetadataProvider(http),
                    new GogMetadataProvider(http),
                    new IgdbMetadataProvider(http, sp.GetRequiredService<IMetadataCredentialStore>()),
                ],
                sp.GetRequiredService<IMetadataSettings>(),
                sp.GetRequiredService<IMetadataPreferences>());
        });
        services.AddSingleton<MetadataService>();
        services.AddSingleton<IImagePicker, ImagePicker>();
        services.AddSingleton<IExecutablePicker, ExecutablePicker>();
        services.AddSingleton<IBackupPicker, BackupPicker>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<IShell, Shell>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IFolderPicker, FolderPicker>();
        services.AddSingleton<IScanLocationRepository, ScanLocationRepository>();
        services.AddSingleton<ILibraryScanner, LibraryScanner>();
        services.AddSingleton<IStoreSource, SteamSource>(_ => new SteamSource());
        services.AddSingleton<IStoreSource, EpicSource>(_ => new EpicSource());
        services.AddSingleton<IStoreSource, GogSource>(_ => new GogSource());
        services.AddSingleton<IStoreImporter, StoreImporter>();
        services.AddSingleton<ISteamAccountStore>(new SteamAccountStore(SteamAccountStore.DefaultPath));
        services.AddSingleton<ISteamWebApi>(new SteamWebApi(Network.CreateClient()));
        services.AddSingleton<ISteamLogin>(new SteamOpenIdLogin(Network.CreateClient()));
        services.AddSingleton<SteamAchievementService>();
        services.AddSingleton<SteamAccountViewModel>();
        services.AddSingleton<ISessionStore, SessionStore>();
        services.AddSingleton<StatisticsViewModel>();
        services.AddSingleton<ViewOptions>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        Services = services.BuildServiceProvider();
        AppThemes.Apply(UiStateStore.Load().Views?.Theme);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            _ = vm.Library.ReloadAsync();
            _ = vm.Settings.StartupAsync();
            _ = Task.Run(() => PruneArtworkAsync(factory));
        }
    }

    /// <summary>Removes downloaded pictures nothing uses any more. Quiet and best effort.</summary>
    private static async Task PruneArtworkAsync(IDbContextFactory<UrarDbContext> factory)
    {
        try
        {
            var games = await new GameRepository(factory).ListAsync(new GameQuery(IncludeAll: true));
            var removed = ArtworkStore.PruneUnused(ArtworkStore.DefaultDirectory, [.. games], TimeSpan.FromDays(1));
            if (removed > 0)
            {
                AppLog.Info($"Removed {removed} unused downloaded pictures");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn("Could not clean up downloaded pictures", ex);
        }
    }
}
