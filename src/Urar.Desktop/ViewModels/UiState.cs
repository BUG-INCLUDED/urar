using System.Text.Json;
using Urar.Application.Games;
using Urar.Data;

namespace Urar.Desktop.ViewModels;

/// <summary>Split is the "details view": games on the left, the selected game on the right.</summary>
public enum LibraryViewMode { Split, Grid, List }

public sealed class UiState
{
    public LibraryViewMode ViewMode { get; set; } = LibraryViewMode.Split;
    public LibrarySort Sort { get; set; } = LibrarySort.Name;
    public LibraryFilter Collection { get; set; } = LibraryFilter.All;
    public bool ScanOnStartup { get; set; } = true;
    public bool ImportStores { get; set; } = true;
    public string? DefaultMetadataSource { get; set; }
    public double? CardWidth { get; set; }
    public double? ListWidth { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool Maximized { get; set; }
}

/// <summary>Remembers small interface choices between launches. Failures are ignored on purpose.</summary>
public static class UiStateStore
{
    private static string FilePath => Path.Combine(UrarDatabase.DefaultDirectory, "ui-state.json");

    public static UiState Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                return JsonSerializer.Deserialize<UiState>(File.ReadAllText(FilePath)) ?? new UiState();
            }
        }
        catch (Exception)
        {
            // A missing or damaged file just means defaults.
        }

        return new UiState();
    }

    /// <summary>Changes one remembered choice without losing the others.</summary>
    public static void Update(Action<UiState> change)
    {
        var state = Load();
        change(state);
        Save(state);
    }

    public static void Save(UiState state)
    {
        try
        {
            Directory.CreateDirectory(UrarDatabase.DefaultDirectory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(state));
        }
        catch (Exception)
        {
            // Not worth interrupting the user for.
        }
    }
}

/// <summary>Keeps the chosen game-information source in the same small settings file as the rest of the interface choices.</summary>
public sealed class MetadataSettings : Urar.Application.Metadata.IMetadataSettings
{
    public string? DefaultProviderId
    {
        get => UiStateStore.Load().DefaultMetadataSource;
        set => UiStateStore.Update(s => s.DefaultMetadataSource = value);
    }
}
