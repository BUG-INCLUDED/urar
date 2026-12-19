using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data.Gog;

/// <summary>GOG's store as a metadata source. No key, no account. Covers games sold on GOG, with the best data for DRM-free classics.</summary>
public sealed class GogMetadataProvider(HttpClient http) : IMetadataProvider
{
    private static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(400);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, GameMetadata> _catalogFacts = new();
    private DateTime _lastRequest;

    public string Name => "GOG";
    public string Id => "gog";
    public bool NeedsKey => false;
    public bool IsConfigured => true;

    public async Task<string?> CheckConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            await FetchAsync(CatalogUrl("portal"), ct);
            return null;
        }
        catch (MetadataException ex)
        {
            return ex.Message;
        }
    }

    public async Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default)
    {
        var entries = await SearchCatalogAsync(query, ct);
        return entries.Select(e => e.Match).ToList();
    }

    public async Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default)
    {
        if (!long.TryParse(externalId, out _))
        {
            return null;
        }

        _catalogFacts.TryGetValue(externalId, out var facts);

        GameMetadata? product = null;
        try
        {
            var json = await FetchAsync($"https://api.gog.com/products/{externalId}?expand=description,screenshots&locale=en-US", ct);
            product = GogStoreParser.ParseProduct(json, externalId);
        }
        catch (MetadataException) when (facts is not null)
        {
            // The product page is a bonus. The catalog facts are enough on their own.
        }
        catch (JsonException ex) when (facts is null)
        {
            throw new MetadataException("GOG sent something unexpected.", ex);
        }
        catch (JsonException)
        {
            // Same: keep the catalog facts.
        }

        // Picked without searching first (or after a restart): find the catalog entry by the product's own title.
        if (facts is null && product?.Name is { } title)
        {
            var entries = await SearchCatalogAsync(title, ct);
            facts = entries.FirstOrDefault(e => e.Match.ExternalId == externalId)?.Facts;
        }

        return GogStoreParser.Combine(facts, product);
    }

    private async Task<IReadOnlyList<GogCatalogEntry>> SearchCatalogAsync(string query, CancellationToken ct)
    {
        var json = await FetchAsync(CatalogUrl(query), ct);
        try
        {
            var entries = GogStoreParser.ParseCatalog(json);
            foreach (var entry in entries)
            {
                _catalogFacts[entry.Match.ExternalId] = entry.Facts;
            }

            return entries;
        }
        catch (JsonException ex)
        {
            throw new MetadataException("GOG sent something unexpected.", ex);
        }
    }

    private static string CatalogUrl(string query) =>
        $"https://catalog.gog.com/v1/catalog?limit=10&query=like%3A{Uri.EscapeDataString(query)}&order=desc%3Ascore&productType=in%3Agame%2Cpack&page=1&countryCode=US&locale=en-US&currencyCode=USD";

    private async Task<string> FetchAsync(string url, CancellationToken ct)
    {
        await ThrottleAsync(ct);
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden)
            {
                throw new MetadataException("GOG is asking us to slow down. Try again in a few minutes.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new MetadataException($"GOG answered with an error ({(int)response.StatusCode}).");
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException ex)
        {
            throw new MetadataException("Could not reach GOG. Check your internet connection.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new MetadataException("GOG took too long to answer. Try again in a moment.", ex);
        }
    }

    private async Task ThrottleAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = MinimumGap - (DateTime.UtcNow - _lastRequest);
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, ct);
            }

            _lastRequest = DateTime.UtcNow;
        }
        finally
        {
            _gate.Release();
        }
    }
}
