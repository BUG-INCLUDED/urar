namespace Urar.Data;

public static class AppInfo
{
    public const string Repository = "https://github.com/BUG-INCLUDED/urar";

    /// <summary>The version from the build, for example 0.1.0.</summary>
    public static string Version { get; } = typeof(AppInfo).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
}
