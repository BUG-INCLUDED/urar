using Microsoft.Win32;

namespace Urar.Data.Stores;

/// <summary>Registry reads that quietly return nothing on other systems or when a key is missing.</summary>
internal static class WindowsRegistry
{
    public static string? ReadString(RegistryHive hive, string subKey, string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
            using var key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(name) as string;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <summary>Every sub key under a path, each with its string values.</summary>
    public static IReadOnlyList<Dictionary<string, string>> ReadSubKeys(RegistryHive hive, string subKey, RegistryView view)
    {
        var result = new List<Dictionary<string, string>>();
        if (!OperatingSystem.IsWindows())
        {
            return result;
        }

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var parent = baseKey.OpenSubKey(subKey);
            if (parent is null)
            {
                return result;
            }

            foreach (var name in parent.GetSubKeyNames())
            {
                using var child = parent.OpenSubKey(name);
                if (child is null)
                {
                    continue;
                }

                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["_key"] = name };
                foreach (var valueName in child.GetValueNames())
                {
                    if (child.GetValue(valueName) is string text)
                    {
                        values[valueName] = text;
                    }
                }

                result.Add(values);
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Unreadable means no games found there.
        }

        return result;
    }
}
