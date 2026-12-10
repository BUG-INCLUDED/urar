using System.Text.Json;
using Urar.Application.Metadata;

namespace Urar.Data;

/// <summary>Keeps which sources are on and which one wins each field in a small JSON file.</summary>
public sealed class MetadataPreferencesStore(string path) : IMetadataPreferences
{
    private MetadataPreferences? _current;

    public static string DefaultPath => Path.Combine(UrarDatabase.DefaultDirectory, "metadata-sources.json");

    public MetadataPreferences Current => _current ??= Load();

    public void Save(MetadataPreferences preferences)
    {
        _current = preferences;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(preferences, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The choice still applies until URAR closes.
        }
    }

    private MetadataPreferences Load()
    {
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<MetadataPreferences>(File.ReadAllText(path)) is { } loaded)
            {
                return loaded;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }

        return new MetadataPreferences();
    }
}
