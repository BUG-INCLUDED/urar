using System.Text.Json;
using Microsoft.Win32;
using Urar.Application.Library;
using Urar.Domain.Games;

namespace Urar.Data.Stores;

/// <summary>Installed GOG games, from the registry entries the GOG installer writes.</summary>
public sealed class GogSource(Func<IReadOnlyList<Dictionary<string, string>>>? readEntries = null) : IStoreSource
{
    private const string GamesKey = @"SOFTWARE\GOG.com\Games";

    public SourceStore Store => SourceStore.Gog;

    public IReadOnlyList<StoreGame> Discover()
    {
        var entries = readEntries?.Invoke() ?? ReadRegistry();

        var found = new List<StoreGame>();
        foreach (var entry in entries)
        {
            if (FromRegistry(entry) is { } game && Directory.Exists(game.InstallPath))
            {
                found.Add(game);
            }
        }

        return found;
    }

    private static IReadOnlyList<Dictionary<string, string>> ReadRegistry() =>
        OperatingSystem.IsWindows()
            ? WindowsRegistry.ReadSubKeys(RegistryHive.LocalMachine, GamesKey, RegistryView.Registry32)
            : [];

    public static StoreGame? FromRegistry(IReadOnlyDictionary<string, string> values)
    {
        // Add-ons and DLC point at the game they belong to. They are not games on their own.
        if (values.TryGetValue("dependsOn", out var parent) && !string.IsNullOrWhiteSpace(parent))
        {
            return null;
        }

        values.TryGetValue("gameID", out var id);
        id ??= values.GetValueOrDefault("_key");
        if (string.IsNullOrWhiteSpace(id)
            || !values.TryGetValue("gameName", out var name) || string.IsNullOrWhiteSpace(name)
            || !values.TryGetValue("path", out var path) || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        values.TryGetValue("exe", out var exe);
        values.TryGetValue("launchParam", out var arguments);

        var executable = string.IsNullOrWhiteSpace(exe) ? null : exe;
        var sure = executable is not null;
        if (executable is null && ReadPrimaryTask(path) is { } task)
        {
            executable = task.Path;
            arguments ??= task.Arguments;
            sure = true;
        }

        return new StoreGame(SourceStore.Gog, id, name, path, executable, sure,
            string.IsNullOrWhiteSpace(arguments) ? null : arguments);
    }

    /// <summary>The main "play" task from the goggame-*.info file in a game's folder.</summary>
    public static (string Path, string? Arguments)? ParsePrimaryTask(string infoJson, string gameFolder)
    {
        using var doc = JsonDocument.Parse(infoJson);
        if (!doc.RootElement.TryGetProperty("playTasks", out var tasks) || tasks.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var task in tasks.EnumerateArray())
        {
            var primary = task.TryGetProperty("isPrimary", out var p) && p.ValueKind == JsonValueKind.True;
            if (!primary || !task.TryGetProperty("path", out var path) || path.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var arguments = task.TryGetProperty("arguments", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
            return (Path.Combine(gameFolder, path.GetString()!), string.IsNullOrWhiteSpace(arguments) ? null : arguments);
        }

        return null;
    }

    private static (string Path, string? Arguments)? ReadPrimaryTask(string gameFolder)
    {
        try
        {
            foreach (var file in Directory.GetFiles(gameFolder, "goggame-*.info"))
            {
                if (ParsePrimaryTask(File.ReadAllText(file), gameFolder) is { } task)
                {
                    return task;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Without the info file the program is found by the normal folder search.
        }

        return null;
    }
}
