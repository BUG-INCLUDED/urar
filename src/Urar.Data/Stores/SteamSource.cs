using Microsoft.Win32;
using Urar.Application.Library;
using Urar.Domain.Games;

namespace Urar.Data.Stores;

/// <summary>Installed Steam games, from libraryfolders.vdf and each appmanifest_*.acf.</summary>
public sealed class SteamSource(string? steamRoot = null) : IStoreSource
{
    // Steam lists tools and runtimes next to games. They are not games.
    private static readonly string[] NotGames =
    [
        "Steamworks Common Redistributables", "Proton", "Steam Linux Runtime", "Steam Controller Configs",
        "Source SDK Base", "SteamVR", "Steam Play",
    ];

    public SourceStore Store => SourceStore.Steam;

    public IReadOnlyList<StoreGame> Discover()
    {
        var found = new List<StoreGame>();
        var root = steamRoot ?? FindSteamRoot();
        if (root is null || !Directory.Exists(root))
        {
            return found;
        }

        foreach (var library in LibraryFolders(root))
        {
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps))
            {
                continue;
            }

            foreach (var file in SafeFiles(steamApps, "appmanifest_*.acf"))
            {
                try
                {
                    if (ParseManifest(File.ReadAllText(file), steamApps) is not { } game || !Directory.Exists(game.InstallPath))
                    {
                        continue;
                    }

                    var program = GameFolderDetector.FindLaunchProgram(game.InstallPath);
                    found.Add(program is { } p ? game with { Executable = p.Path, ExecutableIsSure = p.Confident } : game);
                }
                catch (IOException)
                {
                    // A manifest Steam is rewriting right now is skipped until the next import.
                }
            }
        }

        return found;
    }

    public static IReadOnlyList<string> ParseLibraryFolders(string vdfText, string steamRoot)
    {
        var folders = new List<string> { steamRoot };
        var root = Vdf.Parse(vdfText);
        if (root.Children.TryGetValue("libraryfolders", out var list))
        {
            foreach (var entry in list.Children.Values)
            {
                if (entry.Get("path") is { Length: > 0 } path)
                {
                    folders.Add(path);
                }
            }
        }

        return folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static StoreGame? ParseManifest(string acfText, string steamAppsFolder)
    {
        var state = Vdf.Parse(acfText).Children.GetValueOrDefault("AppState");
        if (state is null || state.Get("appid") is not { Length: > 0 } id
            || state.Get("name") is not { Length: > 0 } name || state.Get("installdir") is not { Length: > 0 } dir)
        {
            return null;
        }

        if (NotGames.Any(n => name.StartsWith(n, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return new StoreGame(SourceStore.Steam, id, name, Path.Combine(steamAppsFolder, "common", dir));
    }

    private static IReadOnlyList<string> LibraryFolders(string root)
    {
        var file = Path.Combine(root, "steamapps", "libraryfolders.vdf");
        try
        {
            return File.Exists(file) ? ParseLibraryFolders(File.ReadAllText(file), root) : [root];
        }
        catch (IOException)
        {
            return [root];
        }
    }

    private static string? FindSteamRoot()
    {
        var fromRegistry = OperatingSystem.IsWindows()
            ? WindowsRegistry.ReadString(RegistryHive.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            : null;
        if (!string.IsNullOrWhiteSpace(fromRegistry) && Directory.Exists(fromRegistry))
        {
            return Path.GetFullPath(fromRegistry);
        }

        var fallback = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        return Directory.Exists(fallback) ? fallback : null;
    }

    private static string[] SafeFiles(string folder, string pattern)
    {
        try
        {
            return Directory.GetFiles(folder, pattern);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
