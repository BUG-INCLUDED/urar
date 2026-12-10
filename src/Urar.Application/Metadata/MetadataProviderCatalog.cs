namespace Urar.Application.Metadata;

/// <summary>Remembers which source the user chose as the default for game information.</summary>
public interface IMetadataSettings
{
    /// <summary>The chosen source's id, or null to let URAR choose.</summary>
    string? DefaultProviderId { get; set; }
}

/// <summary>Every metadata source URAR knows, and which one is the default.</summary>
public sealed class MetadataProviderCatalog(IReadOnlyList<IMetadataProvider> providers, IMetadataSettings settings)
{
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

/// <summary>Sends every request to whichever source is the default right now, so a change in Settings applies at once.</summary>
public sealed class ActiveMetadataProvider(MetadataProviderCatalog catalog) : IMetadataProvider
{
    private IMetadataProvider Current => catalog.Default;

    public string Name => Current.Name;
    public string Id => Current.Id;
    public bool NeedsKey => Current.NeedsKey;
    public bool IsConfigured => Current.IsConfigured;

    public Task<string?> CheckConnectionAsync(CancellationToken ct = default) => Current.CheckConnectionAsync(ct);

    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
        Current.SearchAsync(query, ct);

    public Task<Urar.Domain.Games.GameMetadata?> GetAsync(string externalId, CancellationToken ct = default) =>
        Current.GetAsync(externalId, ct);
}
