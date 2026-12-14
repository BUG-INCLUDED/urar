using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Urar.Application.Artwork;
using Urar.Application.Discover;
using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Application.Metadata;
using Urar.Application.Statistics;
using Urar.Application.Steam;
using Urar.Data;
using Urar.Data.Discover;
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

    public override void OnFrameworkInitializationCompleted()
    {
        var factory = UrarDatabase.CreateFactory(UrarDatabase.DefaultDatabasePath);
        UrarDatabase.InitializeAsync(factory).GetAwaiter().GetResult();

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
            var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("URAR (game library; open source)");
            return new MetadataProviderCatalog(
                [
                    new SteamStoreMetadataProvider(http, sp.GetRequiredService<ISteamCatalog>()),
                    new GogMetadataProvider(http),
                    new IgdbMetadataProvider(http, sp.GetRequiredService<IMetadataCredentialStore>()),
                ],
                sp.GetRequiredService<IMetadataSettings>(),
                sp.GetRequiredService<IMetadataPreferences>());
        });
        services.AddSingleton<MetadataService>();
        services.AddSingleton<IImagePicker, ImagePicker>();
        services.AddSingleton<IExecutablePicker, ExecutablePicker>();
        services.AddSingleton<IShell, Shell>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IFolderPicker, FolderPicker>();
        services.AddSingleton<IScanLocationRepository, ScanLocationRepository>();
        services.AddSingleton<ILibraryScanner, LibraryScanner>();
        services.AddSingleton<IStoreSource, SteamSource>(_ => new SteamSource());
        services.AddSingleton<IStoreSource, EpicSource>(_ => new EpicSource());
        services.AddSingleton<IStoreSource, GogSource>(_ => new GogSource());
        services.AddSingleton<IStoreImporter, StoreImporter>();
        services.AddSingleton<IWikidataClient>(new WikidataClient(new HttpClient { Timeout = TimeSpan.FromSeconds(70) }));
        services.AddSingleton<IStoreRegion>(sp => new StoreRegion(sp.GetRequiredService<ISteamAccountStore>(), sp.GetRequiredService<ISteamWebApi>()));
        services.AddSingleton(sp => new SteamCatalog(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, sp.GetRequiredService<IStoreRegion>(), SteamCatalog.DefaultDirectory));
        services.AddSingleton<ISteamCatalog>(sp => sp.GetRequiredService<SteamCatalog>());
        services.AddSingleton<ISteamStoreCards>(sp => sp.GetRequiredService<SteamCatalog>());
        services.AddSingleton<IStoreLinks>(new StoreLinks(new HttpClient { Timeout = TimeSpan.FromSeconds(20) }));
        services.AddSingleton<IDiscoverStore>(new DiscoverStore(DiscoverStore.DefaultDirectory));
        services.AddSingleton<IDiscoverImages>(new DiscoverImages(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }, DiscoverImages.DefaultDirectory));
        services.AddSingleton<DiscoverService>();
        services.AddSingleton<DiscoverViewModel>();
        services.AddSingleton<ISteamAccountStore>(new SteamAccountStore(SteamAccountStore.DefaultPath));
        services.AddSingleton<ISteamWebApi>(new SteamWebApi(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }));
        services.AddSingleton<ISteamLogin>(new SteamOpenIdLogin(new HttpClient { Timeout = TimeSpan.FromSeconds(30) }));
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
            vm.Discover.ShowCached();
            _ = vm.Settings.StartupAsync();

            // Discover refreshes quietly a minute after start, so it never slows the launcher down.
            _ = Task.Run(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(60));
                await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => vm.Discover.StartInBackgroundAsync());
            });
        }

        base.OnFrameworkInitializationCompleted();
    }
}
