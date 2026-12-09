using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Data;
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
        services.AddSingleton<IImagePicker, ImagePicker>();
        services.AddSingleton<IExecutablePicker, ExecutablePicker>();
        services.AddSingleton<IShell, Shell>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IFolderPicker, FolderPicker>();
        services.AddSingleton<IScanLocationRepository, ScanLocationRepository>();
        services.AddSingleton<ILibraryScanner, LibraryScanner>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<LibraryViewModel>();
        services.AddSingleton<MainWindowViewModel>();
        Services = services.BuildServiceProvider();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var vm = Services.GetRequiredService<MainWindowViewModel>();
            desktop.MainWindow = new MainWindow { DataContext = vm };
            _ = vm.Library.ReloadAsync();
            _ = vm.Settings.StartupAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
