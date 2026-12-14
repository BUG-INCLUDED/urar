using Serilog;
using Serilog.Events;

namespace Urar.Data;

/// <summary>
/// URAR's log file: one file per day in the data folder, the last 14 kept. Everything is passed through
/// <see cref="LogRedactor"/> first, so keys and secrets are never written. Nothing is sent anywhere.
/// </summary>
public static class AppLog
{
    private static Serilog.Core.Logger? _logger;

    public static string DefaultDirectory => Path.Combine(UrarDatabase.DefaultDirectory, "logs");

    public static void Initialize(string? directory = null)
    {
        try
        {
            _logger = new Serilog.LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    Path.Combine(directory ?? DefaultDirectory, "urar-.log"),
                    rollingInterval: Serilog.RollingInterval.Day,
                    retainedFileCountLimit: 14,
                    shared: true,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}")
                .CreateLogger();
        }
        catch (Exception)
        {
            // Not being able to log must never stop the app.
            _logger = null;
        }
    }

    public static void Shutdown()
    {
        _logger?.Dispose();
        _logger = null;
    }

    public static void Info(string message) => Write(LogEventLevel.Information, message, null);

    public static void Warn(string message, Exception? error = null) => Write(LogEventLevel.Warning, message, error);

    public static void Error(string message, Exception? error = null) => Write(LogEventLevel.Error, message, error);

    private static void Write(LogEventLevel level, string message, Exception? error)
    {
        try
        {
            var text = LogRedactor.Redact(error is null ? message : $"{message}\n{error}");
            _logger?.Write(level, "{Text}", text);
        }
        catch (Exception)
        {
            // Logging is best effort.
        }
    }
}
