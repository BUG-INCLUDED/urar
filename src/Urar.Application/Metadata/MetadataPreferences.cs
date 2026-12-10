namespace Urar.Application.Metadata;

/// <summary>Which sources are asked, and which one wins each field.</summary>
public sealed class MetadataPreferences
{
    public const string Best = "best";
    public const string PreferSteam = "steam";
    public const string PreferIgdb = "igdb";
    public const string Custom = "custom";

    /// <summary>The ids of the sources that are switched on. Null means automatic: only the default source.</summary>
    public List<string>? EnabledSources { get; set; }

    /// <summary>"best", "steam", "igdb" or "custom".</summary>
    public string Preset { get; set; } = Best;

    /// <summary>Field name to the source that should be tried first for it. Used by the custom preset.</summary>
    public Dictionary<string, string> Preferred { get; set; } = [];
}

public interface IMetadataPreferences
{
    MetadataPreferences Current { get; }
    void Save(MetadataPreferences preferences);
}

public sealed class InMemoryMetadataPreferences : IMetadataPreferences
{
    public MetadataPreferences Current { get; private set; } = new();
    public void Save(MetadataPreferences preferences) => Current = preferences;
}
