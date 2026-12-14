using Avalonia;

namespace Urar.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // A window app has no console, so a crash at start-up would be silent. It is written to a file instead.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Log(e.Exception);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Log(ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static void Log(object? error)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UrarData");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), $"{DateTime.Now:u}\n{error}\n\n");
        }
        catch (IOException)
        {
            // Nothing more can be done.
        }
    }
}
