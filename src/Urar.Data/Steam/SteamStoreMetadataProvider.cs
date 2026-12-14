using System.Net;
using System.Text.Json;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data.Steam;

/// <summary>The Steam Store's public pages as a metadata source. No key, no account, works for any game that is sold on Steam.</summary>
public sealed class SteamStoreMetadataProvider(HttpClient http, Urar.Application.Discover.ISteamCatalog? catalog = null) : IMetadataProvider
{
    // Steam throttles busy clients. A steady pace keeps a whole-library fetch from being blocked.
    private static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(400);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _lastRequest;

    public string Name => "Steam Store";
    public string Id => "steam";
    public bool NeedsKey => false;
    public bool IsConfigured => true;

    public async Task<string?> CheckConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            await FetchAsync("https://store.steampowered.com/api/storesearch/?term=portal&l=english&cc=us", ct);
            return null;
        }
        catch (MetadataException ex)
        {
            return ex.Message;
        }
    }

    public async Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default)
    {
        var url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(query)}&l=english&cc=us";
        var json = await FetchAsync(url, ct);
        try
        {
            return SteamStoreParser.ParseSearch(json);
        }
        catch (JsonException ex)
        {
            throw new MetadataException("Steam sent something unexpected.", ex);
        }
    }

    public async Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default)
    {
        if (!long.TryParse(externalId, out _))
        {
            return null;
        }

        // The shared catalog keeps one copy of every store page, so Discover and metadata never fetch the same game twice.
        var json = catalog is not null ? await catalog.DetailsJsonAsync(externalId, ct) : null;
        json ??= await FetchAsync($"https://store.steampowered.com/api/appdetails?appids={externalId}&l=english&cc=us", ct);
        try
        {
            return SteamStoreParser.ParseDetails(json, externalId);
        }
        catch (JsonException ex)
        {
            throw new MetadataException("Steam sent something unexpected.", ex);
        }
    }

    private async Task<string> FetchAsync(string url, CancellationToken ct)
    {
        await ThrottleAsync(ct);
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.Forbidden)
            {
                throw new MetadataException("Steam is asking us to slow down. Try again in a few minutes.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new MetadataException($"Steam answered with an error ({(int)response.StatusCode}).");
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException ex)
        {
            throw new MetadataException("Could not reach Steam. Check your internet connection.", ex);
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
