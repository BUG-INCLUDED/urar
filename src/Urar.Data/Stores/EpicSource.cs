using System.Text.Json;
using Urar.Application.Library;
using Urar.Domain.Games;

namespace Urar.Data.Stores;

/// <summary>Installed Epic games, from the launcher's .item files in ProgramData.</summary>
public sealed class EpicSource(string? manifestsFolder = null) : IStoreSource
{
    public SourceStore Store => SourceStore.Epic;

    public IReadOnlyList<StoreGame> Discover()
    {
        var found = new List<StoreGame>();
        var folder = manifestsFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(folder))
        {
            return found;
        }

        string[] files;
        try
        {
            files = Directory.GetFiles(folder, "*.item");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return found;
        }

        foreach (var file in files)
        {
            try
            {
                if (ParseItem(File.ReadAllText(file)) is { } game && Directory.Exists(game.InstallPath))
                {
                    found.Add(game);
                }
            }
            catch (Exception ex) when (ex is IOException or JsonException)
            {
                // One damaged file never stops the rest.
            }
        }

        return found;
    }

    public static StoreGame? ParseItem(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var item = doc.RootElement;
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (Flag(item, "bIsIncompleteInstall") || !IsGame(item))
        {
            return null;
        }

        var id = Text(item, "AppName");
        var name = Text(item, "DisplayName");
        var location = Text(item, "InstallLocation");
        if (id is null || name is null || location is null)
        {
            return null;
        }

        var launch = Text(item, "LaunchExecutable");
        var executable = launch is null ? null : Path.Combine(location, launch);
        var arguments = Text(item, "LaunchCommand");

        return new StoreGame(SourceStore.Epic, id, name, location, executable, executable is not null, arguments);
    }

    // Epic keeps engines and other components in the same folder. Real games are tagged "games".
    private static bool IsGame(JsonElement item)
    {
        if (!item.TryGetProperty("AppCategories", out var categories) || categories.ValueKind != JsonValueKind.Array)
        {
            return true;
        }

        return categories.EnumerateArray().Any(c => string.Equals(c.GetString(), "games", StringComparison.OrdinalIgnoreCase));
    }

    private static bool Flag(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
            ? v.GetString()!.Trim()
            : null;
}
