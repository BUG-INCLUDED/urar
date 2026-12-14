using System.Runtime.InteropServices;
using Urar.Data;

namespace Urar.Desktop.Services;

/// <summary>What the "Something went wrong" window says. Details are redacted and stay on this computer.</summary>
internal sealed record CrashReport(string Title, string Message, string Details, bool IsFatal)
{
    public static CrashReport From(Exception error, bool isFatal)
    {
        var (title, message) = error switch
        {
            DatabaseTooNewException => ("This library needs a newer URAR", error.Message),
            DatabaseUpgradeException => ("Your library could not be upgraded", error.Message + " Your games are unchanged."),
            DatabaseDamagedException => ("Your library file looks damaged", error.Message),
            _ => ("Something went wrong", isFatal
                ? "URAR could not start. Your library has not been changed."
                : "URAR hit an unexpected problem. Your library is safe and you can keep using URAR."),
        };

        var details = LogRedactor.Redact(
            $"URAR {AppInfo.Version}\n{DateTime.Now:u}\n{RuntimeInformation.OSDescription}\n\n{error}");
        return new CrashReport(title, message, details, isFatal);
    }
}
