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
        get => Picked() ?? [Default];
    }

    private List<IMetadataProvider>? Picked()
    {
        var chosen = _preferences.Current.EnabledSources;
        if (chosen is null)
        {
            return null;
        }

        var picked = providers.Where(p => chosen.Contains(p.Id) && (!p.NeedsKey || p.IsConfigured)).ToList();
        return picked.Count > 0 ? picked : null;
    }

    /// <summary>True while the user has not chosen sources by hand: URAR asks the first source in the automatic order, then the next one if it fails.</summary>
    public bool IsAutomatic => Picked() is null;

    /// <summary>
    /// The automatic order. With a saved IGDB key (or any source that needs one) that source goes first, then Steam,
    /// then GOG, then anything else. A source picked as the default in Settings goes first instead.
    /// </summary>
    public IReadOnlyList<IMetadataProvider> AutomaticChain
    {
        get
        {
            var ready = providers.Where(p => !p.NeedsKey || p.IsConfigured).ToList();
            var order = new List<IMetadataProvider>();
            if (ready.FirstOrDefault(p => p.Id == settings.DefaultProviderId) is { } chosen)
            {
                order.Add(chosen);
            }
            else
            {
                order.AddRange(ready.Where(p => p.NeedsKey));
            }

            foreach (var id in new[] { "steam", "gog" })
            {
                if (ready.FirstOrDefault(p => p.Id == id) is { } p && !order.Contains(p))
                {
                    order.Add(p);
                }
            }

            order.AddRange(ready.Where(p => !order.Contains(p)));
            return order.Count > 0 ? order : [providers[0]];
        }
    }

    /// <summary>The sources tried one after another when the automatic first choice does not know a game or is blocked.</summary>
    public IReadOnlyList<IMetadataProvider> Fallbacks => IsAutomatic ? AutomaticChain.Skip(1).ToList() : [];

    /// <summary>Every source whose saved answers count: the switched-on ones and, in automatic mode, the fallbacks.</summary>
    public IReadOnlyList<IMetadataProvider> Participating => [.. Enabled, .. Fallbacks.Where(f => Enabled.All(e => e.Id != f.Id))];

    public bool IsEnabled(string id) => Enabled.Any(p => p.Id == id);

    /// <summary>The source used to search by name when the user matches a game by hand.</summary>
    public IMetadataProvider Primary => Enabled.FirstOrDefault(p => p.Id == Default.Id) ?? Enabled[0];

    public IReadOnlyList<IMetadataProvider> All => providers;

    /// <summary>The first source in the automatic order: the user's default, or IGDB with a key, or Steam.</summary>
    public IMetadataProvider Default => AutomaticChain[0];

    public IMetadataProvider? Find(string id) => providers.FirstOrDefault(p => p.Id == id);
}
