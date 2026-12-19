using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Urar.Application.Metadata;
using Urar.Domain.Games;

namespace Urar.Data.Igdb;

/// <summary>IGDB through Twitch's developer sign-in. Needs the user's own free key.</summary>
public sealed class IgdbMetadataProvider(HttpClient http, IMetadataCredentialStore credentials) : IMetadataProvider
{
    private const string TokenUrl = "https://id.twitch.tv/oauth2/token";
    private const string GamesUrl = "https://api.igdb.com/v4/games";

    // IGDB allows four requests a second. Stay a little under it.
    private static readonly TimeSpan MinimumGap = TimeSpan.FromMilliseconds(280);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private string? _token;
    private string? _tokenOwner;
    private DateTime _tokenExpires;
    private DateTime _lastRequest;

    public string Name => "IGDB";
    public string Id => "igdb";
    public bool NeedsKey => true;

    public bool IsConfigured => credentials.Load() is not null;

    public async Task<string?> CheckConnectionAsync(CancellationToken ct = default)
    {
        try
        {
            _token = null;
            await GetTokenAsync(ct);
            return null;
        }
        catch (MetadataException ex)
        {
            return ex.Message;
        }
    }

    public async Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default)
    {
        var safe = query.Replace("\\", " ", StringComparison.Ordinal).Replace("\"", " ", StringComparison.Ordinal);
        var body = $"search \"{safe}\"; fields name,first_release_date,cover.image_id,involved_companies.developer,involved_companies.company.name; where version_parent = null; limit 8;";
        return IgdbParser.ParseSearch(await PostAsync(body, ct));
    }

    public async Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default)
    {
        if (!long.TryParse(externalId, out var id))
        {
            return null;
        }

        var body = $"fields name,summary,first_release_date,genres.name,collections.name,franchises.name,cover.image_id,artworks.image_id,screenshots.image_id,involved_companies.developer,involved_companies.publisher,involved_companies.company.name; where id = {id};";
        return IgdbParser.ParseGame(await PostAsync(body, ct));
    }

    private async Task<string> PostAsync(string body, CancellationToken ct)
    {
        var keys = credentials.Load() ?? throw new MetadataException("Add your IGDB key in Settings first.");
        var token = await GetTokenAsync(ct);
        await ThrottleAsync(ct);

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, GamesUrl)
            {
                Content = new StringContent(body, Encoding.UTF8, "text/plain"),
            };
            request.Headers.Add("Client-ID", keys.ClientId);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                _token = null;
                throw new MetadataException("IGDB did not accept your key. Check it in Settings.");
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new MetadataException("IGDB is asking us to slow down. Try again in a minute.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new MetadataException($"IGDB answered with an error ({(int)response.StatusCode}).");
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException ex)
        {
            throw new MetadataException("Could not reach IGDB. Check your internet connection.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new MetadataException("IGDB took too long to answer. Try again in a moment.", ex);
        }
        catch (JsonException ex)
        {
            throw new MetadataException("IGDB sent something unexpected.", ex);
        }
    }

    private async Task<string> GetTokenAsync(CancellationToken ct)
    {
        var keys = credentials.Load() ?? throw new MetadataException("Add your IGDB key in Settings first.");
        if (_token is not null && _tokenOwner == keys.ClientId && DateTime.UtcNow < _tokenExpires)
        {
            return _token;
        }

        try
        {
            using var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = keys.ClientId,
                ["client_secret"] = keys.ClientSecret,
                ["grant_type"] = "client_credentials",
            });
            using var response = await http.PostAsync(TokenUrl, content, ct);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
            {
                throw new MetadataException("Twitch did not accept that Client ID and secret.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new MetadataException($"Twitch answered with an error ({(int)response.StatusCode}).");
            }

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var token = doc.RootElement.GetProperty("access_token").GetString()
                ?? throw new MetadataException("Twitch did not send a sign-in token.");
            var seconds = doc.RootElement.TryGetProperty("expires_in", out var e) ? e.GetInt32() : 3600;

            _token = token;
            _tokenOwner = keys.ClientId;
            _tokenExpires = DateTime.UtcNow.AddSeconds(Math.Max(60, seconds - 60));
            return token;
        }
        catch (HttpRequestException ex)
        {
            throw new MetadataException("Could not reach Twitch. Check your internet connection.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new MetadataException("Twitch took too long to answer. Try again in a moment.", ex);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException)
        {
            throw new MetadataException("Twitch sent something unexpected.", ex);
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
