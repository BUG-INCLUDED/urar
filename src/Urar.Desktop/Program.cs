using Avalonia;
using Urar.Data;

namespace Urar.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Two copies would fight over the same library file, so a second start does nothing.
        using var instance = new Mutex(true, @"Local\URAR-7c1f3a52-single-instance", out var isFirst);
        if (!isFirst)
        {
            return 0;
        }

        AppLog.Initialize();

        // A window app has no console, so a crash at start-up would be silent. It goes to the log instead.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Record(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => Record(e.Exception);
        try
        {
            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Record(ex);
            return 1;
        }
        finally
        {
            AppLog.Shutdown();
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    private static void Record(object? error)
    {
        AppLog.Error("Unhandled error", error as Exception);

        // A second, plain copy for the case where the log itself could not be opened.
        try
        {
            var dir = UrarDatabase.DefaultDirectory;
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "crash.log"), LogRedactor.Redact($"{DateTime.Now:u}\n{error}\n\n"));
        }
        catch (Exception)
        {
            // Nothing more can be done.
        }
    }
}
