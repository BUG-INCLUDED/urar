using System.Text.Json;
using Urar.Application.Games;
using Urar.Data;

namespace Urar.Desktop.ViewModels;

/// <summary>Grid and List. Both show the selected game in a panel on the right.</summary>
public enum LibraryViewMode { Split, Grid, List }  // Split is an old saved value; it now means Grid.

public sealed class UiState
{
    public LibraryViewMode ViewMode { get; set; } = LibraryViewMode.Grid;
    public LibrarySort Sort { get; set; } = LibrarySort.Name;
    public LibraryFilter Collection { get; set; } = LibraryFilter.All;
    public bool ScanOnStartup { get; set; } = true;
    public bool ImportStores { get; set; } = true;
    public string? DefaultMetadataSource { get; set; }
    public ViewOptionsData Views { get; set; } = new();
    public double? CardWidth { get; set; }
    public double? ListWidth { get; set; }
    public double? DetailsWidth { get; set; }
    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }
    public bool Maximized { get; set; }
}

/// <summary>What the list, grid and details views show. Saved with the other interface choices.</summary>
public sealed class ViewOptionsData
{
    public bool ListDeveloper { get; set; } = true;
    public bool ListPublisher { get; set; }
    public bool ListReleased { get; set; }
    public bool ListGenres { get; set; } = true;
    public bool ListPlayed { get; set; } = true;
    public bool ListLastPlayed { get; set; }
    public bool ListLaunches { get; set; }
    public bool ListStatus { get; set; } = true;

    public bool GridShowTitle { get; set; } = true;
    public bool GridShowPlaytime { get; set; } = true;
    public bool GridShowDeveloper { get; set; }

    public bool DetailsBanner { get; set; } = true;
    public bool DetailsInfoLine { get; set; } = true;
    public bool DetailsStats { get; set; } = true;
    public bool DetailsAbout { get; set; } = true;
    public bool DetailsScreenshots { get; set; } = true;

    public bool DiscoverInBackground { get; set; } = true;
    public bool HideDlc { get; set; }

    /// <summary>carbon, oled, graphite or light.</summary>
    public string Theme { get; set; } = "carbon";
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
