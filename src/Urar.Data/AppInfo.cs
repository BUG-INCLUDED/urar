using System.Reflection;

namespace Urar.Data;

public static class AppInfo
{
    public const string Repository = "https://github.com/BUG-INCLUDED/urar";

    /// <summary>The version from the build, for example 0.1.0-alpha.1.</summary>
    public static string Version { get; } = Clean(
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        typeof(AppInfo).Assembly.GetName().Version);

    /// <summary>Drops the build metadata after '+' (the commit) and keeps the pre-release part.</summary>
    public static string Clean(string? informational, Version? fallback)
    {
        var text = informational?.Split('+')[0].Trim();
        return string.IsNullOrEmpty(text) ? fallback?.ToString(3) ?? "0.0.0" : text;
    }
}
