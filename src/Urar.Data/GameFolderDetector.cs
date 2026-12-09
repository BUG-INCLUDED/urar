using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Urar.Data;

public sealed record DetectedGame(string Folder, string Executable, string Name, bool Confident, string? Developer);

/// <summary>
/// Finds games inside a scan location. A game is a folder that holds a real executable,
/// either directly or in a usual binaries folder such as bin or x64.
/// </summary>
public static partial class GameFolderDetector
{
    private const int MaxDepth = 3;

    private static readonly string[] IgnoredPrefixes =
    [
        "unins", "setup", "install", "vc_redist", "vcredist", "dxsetup", "dotnet",
        "crashreport", "crashhandler", "unitycrashhandler", "redist", "updater",
    ];

    private static readonly HashSet<string> GenericFolderNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "content", "game", "games", "bin", "binaries", "data", "app", "release", "x64", "win64", "program",
    };

    private static readonly HashSet<string> GenericProductNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "unity", "unityplayer", "unrealengine", "unreal", "java", "electron", "microsoftwindowsoperatingsystem", "game",
    };

    private static readonly HashSet<string> GenericCompanies = new(StringComparer.OrdinalIgnoreCase)
    {
        "epicgames", "unitytechnologies", "microsoft", "microsoftcorporation", "unknown",
    };

    private static readonly HashSet<string> BinaryFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "bin32", "bin64", "binaries", "win32", "win64", "x86", "x64", "game", "release",
        "content", "windowsnoeditor", "shipping", "retail",
    };

    // Folders that hold support files, never a game of their own.
    private static readonly HashSet<string> SupportFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "redist", "_redist", "_commonredist", "commonredist", "redistributables", "windows", "engine",
        "directx", "dotnet", "vcredist", "support", "prerequisites", "localization",
    };

    /// <param name="includeSubfolders">
    /// When true, folders without an executable are treated as containers (for example a publisher
    /// folder) and searched up to three levels deep.
    /// </param>
    public static IReadOnlyList<DetectedGame> Detect(string root, bool includeSubfolders)
    {
        var found = new List<DetectedGame>();
        Walk(root, includeSubfolders, 1, found);
        return found;
    }

    /// <summary>Finds the program that starts a game in one known game folder (used for store installs).</summary>
    public static (string Path, bool Confident)? FindLaunchProgram(string gameFolder) => FindExecutable(gameFolder);

    /// <summary>The folder name wins. The executable's name is used only when the folder name says nothing (Game, bin, v1.2).</summary>
    public static string ChooseName(string folder, string executable)
    {
        var folderName = Path.GetFileName(folder);
        var key = Normalize(folderName);
        var useless = key.Length < 2 || GenericFolderNames.Contains(key) || VersionLike().IsMatch(folderName);
        if (!useless)
        {
            return CleanName(folderName);
        }

        var product = CleanProductName(ReadVersionInfo(executable)?.ProductName);
        if (product is not null)
        {
            return product;
        }

        var fromExe = BuildSuffix().Replace(Path.GetFileNameWithoutExtension(executable), string.Empty);
        return Normalize(fromExe).Length >= 2 ? CleanName(fromExe) : CleanName(folderName);
    }

    /// <summary>The product name stored inside an executable, or null when it is missing or generic (Unity, Unreal Engine...).</summary>
    public static string? CleanProductName(string? productName)
    {
        if (string.IsNullOrWhiteSpace(productName))
        {
            return null;
        }

        var name = Spaces().Replace(productName.Replace("®", string.Empty).Replace("™", string.Empty), " ").Trim();
        var key = Normalize(name);
        return key.Length < 2 || GenericProductNames.Contains(key) ? null : name;
    }

    /// <summary>The company stored inside an executable, without "Inc." and the like. Null for engine makers and blanks.</summary>
    public static string? CleanCompanyName(string? company)
    {
        if (string.IsNullOrWhiteSpace(company))
        {
            return null;
        }

        var name = CompanySuffix().Replace(company.Trim(), string.Empty).Trim().TrimEnd(',').Trim();
        var key = Normalize(name);
        return key.Length < 2 || GenericCompanies.Contains(key) ? null : name;
    }

    /// <summary>For a game the user adds by hand: the game's folder (climbing out of bin, x64 and the like) and its name.</summary>
    public static (string Folder, string Name) DescribeExecutable(string executable)
    {
        var folder = Path.GetDirectoryName(executable) ?? string.Empty;
        for (var i = 0; i < 3 && BinaryFolders.Contains(Path.GetFileName(folder)) && Path.GetDirectoryName(folder) is { Length: > 0 } parent; i++)
        {
            folder = parent;
        }

        return (folder, ChooseName(folder, executable));
    }

    public static string? DeveloperOf(string executable) => ReadDeveloper(executable);

    private static string? ReadDeveloper(string executable) => CleanCompanyName(ReadVersionInfo(executable)?.CompanyName);

    private static FileVersionInfo? ReadVersionInfo(string executable)
    {
        try
        {
            return FileVersionInfo.GetVersionInfo(executable);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    public static string CleanName(string folderName)
    {
        var name = folderName.Replace('_', ' ').Replace('.', ' ');
        name = LowerToUpper().Replace(name, " ");
        name = Spaces().Replace(name, " ").Trim();
        return name.Length == 0 ? folderName : name;
    }

    private static void Walk(string directory, bool deep, int depth, List<DetectedGame> found)
    {
        foreach (var child in SafeDirectories(directory))
        {
            if (SupportFolders.Contains(Path.GetFileName(child)))
            {
                continue;
            }

            if (FindExecutable(child) is var (executable, confident))
            {
                found.Add(new DetectedGame(child, executable, ChooseName(child, executable), confident, ReadDeveloper(executable)));
            }
            else if (deep && depth < MaxDepth)
            {
                Walk(child, deep, depth + 1, found);
            }
        }
    }

    /// <summary>
    /// Confident means the executable is named like the folder, or it is the only real candidate.
    /// </summary>
    private static (string Path, bool Confident)? FindExecutable(string folder)
    {
        var candidates = Real(SafeFiles(folder));
        if (candidates.Count == 0)
        {
            CollectFromBinaryFolders(folder, 1, candidates);
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        var key = Normalize(Path.GetFileName(folder));
        var match = candidates.FirstOrDefault(f => Normalize(Path.GetFileNameWithoutExtension(f)) == key);
        return match is not null
            ? (match, true)
            : (candidates.OrderByDescending(SafeLength).First(), candidates.Count == 1);
    }

    private static void CollectFromBinaryFolders(string folder, int depth, List<string> into)
    {
        foreach (var sub in SafeDirectories(folder).Where(d => BinaryFolders.Contains(Path.GetFileName(d))))
        {
            into.AddRange(Real(SafeFiles(sub)));
            if (depth < 3)
            {
                CollectFromBinaryFolders(sub, depth + 1, into);
            }
        }
    }

    private static List<string> Real(IEnumerable<string> executables) =>
        executables
            .Where(f => !IgnoredPrefixes.Any(p => Path.GetFileName(f).StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    private static string Normalize(string text) =>
        new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static long SafeLength(string file)
    {
        try { return new FileInfo(file).Length; }
        catch (IOException) { return 0; }
    }

    private static List<string> SafeDirectories(string directory)
    {
        try
        {
            return Directory.EnumerateDirectories(directory)
                .Where(d =>
                {
                    var name = Path.GetFileName(d);
                    return !name.StartsWith('$') && !name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static List<string> SafeFiles(string directory)
    {
        try
        {
            return Directory.EnumerateFiles(directory, "*.exe").ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    [GeneratedRegex(@",?\s*(inc\.?|ltd\.?|llc|gmbh|corp\.?|corporation|co\.)$", RegexOptions.IgnoreCase)]
    private static partial Regex CompanySuffix();

    [GeneratedRegex(@"^v?\d+([._-]\d+)*$", RegexOptions.IgnoreCase)]
    private static partial Regex VersionLike();

    [GeneratedRegex(@"([-_ ]?(win64|win32|x64|x86|shipping|launcher))+$", RegexOptions.IgnoreCase)]
    private static partial Regex BuildSuffix();

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex LowerToUpper();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
