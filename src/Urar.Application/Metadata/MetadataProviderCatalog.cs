namespace Urar.Application.Metadata;

/// <summary>Remembers which source the user chose as the default for game information.</summary>
public interface IMetadataSettings
{
    /// <summary>The chosen source's id, or null to let URAR choose.</summary>
    string? DefaultProviderId { get; set; }
}

/// <summary>Every metadata source URAR knows, and which one is the default.</summary>
public sealed class MetadataProviderCatalog(
    IReadOnlyList<IMetadataProvider> providers,
    IMetadataSettings settings,
    IMetadataPreferences? preferences = null)
{
    private readonly IMetadataPreferences _preferences = preferences ?? new InMemoryMetadataPreferences();

    public MetadataPreferences Preferences => _preferences.Current;

    public void SavePreferences(MetadataPreferences value) => _preferences.Save(value);

    /// <summary>
    /// The sources that are asked: the ones the user switched on (that are ready to use), or with no choice yet,
    /// just the default source. Never empty.
    /// </summary>
    public IReadOnlyList<IMetadataProvider> Enabled
    {
        get
        {
            var chosen = _preferences.Current.EnabledSources;
            if (chosen is not null)
            {
                var picked = providers.Where(p => chosen.Contains(p.Id) && (!p.NeedsKey || p.IsConfigured)).ToList();
                if (picked.Count > 0)
                {
                    return picked;
                }
            }

            return [Default];
        }
    }

    public bool IsEnabled(string id) => Enabled.Any(p => p.Id == id);

    /// <summary>The source used to search by name when the user matches a game by hand.</summary>
    public IMetadataProvider Primary => Enabled.FirstOrDefault(p => p.Id == Default.Id) ?? Enabled[0];

    public IReadOnlyList<IMetadataProvider> All => providers;

    /// <summary>
    /// The user's choice. With no choice, a source that has its key set up (it is the richer one), otherwise
    /// the first source that needs no key.
    /// </summary>
    public IMetadataProvider Default =>
        providers.FirstOrDefault(p => p.Id == settings.DefaultProviderId)
        ?? providers.FirstOrDefault(p => p.NeedsKey && p.IsConfigured)
        ?? providers.FirstOrDefault(p => !p.NeedsKey)
        ?? providers[0];

    public IMetadataProvider? Find(string id) => providers.FirstOrDefault(p => p.Id == id);
}
