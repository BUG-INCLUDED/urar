using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Application.Steam;

/// <summary>The user's Steam identity and personal Web API key. Both stay on this computer.</summary>
public sealed record SteamAccountData(string? SteamId = null, string? ApiKey = null)
{
    public bool IsConnected => !string.IsNullOrWhiteSpace(SteamId) && !string.IsNullOrWhiteSpace(ApiKey);
}

public interface ISteamAccountStore
{
    SteamAccountData Load();
    void Save(SteamAccountData data);
}

public sealed record SteamOwnedGame(string AppId, string Name, TimeSpan Playtime, DateTime? LastPlayedUtc);

/// <summary>A problem to show the user as it is: a rejected key, a private profile, no connection.</summary>
public sealed class SteamApiException(string message) : Exception(message);

/// <summary>One achievement of a game for this player. GlobalPercent is how many players unlocked it, when Steam says.</summary>
public sealed record SteamAchievement(string ApiName, string Name, string Description, bool Unlocked, DateTime? UnlockedAtUtc, double? GlobalPercent);

public interface ISteamWebApi
{
    /// <summary>The player's achievements for one game. Empty when the game has none.</summary>
    Task<IReadOnlyList<SteamAchievement>> GetAchievementsAsync(string apiKey, string steamId, string appId, CancellationToken ct = default);

    Task<IReadOnlyList<SteamOwnedGame>> GetOwnedGamesAsync(string apiKey, string steamId, CancellationToken ct = default);
}

public interface ISteamLogin
{
    /// <summary>Opens Steam's own sign-in page and returns the SteamID once Steam confirms it. The password never reaches URAR.</summary>
    Task<string> SignInAsync(Action<string> openUrl, CancellationToken ct = default);
}

public sealed record SteamSyncResult(int Owned, int Matched, int Updated);

public static class SteamSync
{
    /// <summary>The Steam app id of a library game, from where it was found or from the Steam page its information came from.</summary>
    public static string? AppIdOf(Game game)
    {
        if (game.SourceStore == SourceStore.Steam && !string.IsNullOrWhiteSpace(game.SourceId))
        {
            return game.SourceId;
        }

        return game.MetadataSource == MetadataSourceKind.SteamStore && !string.IsNullOrWhiteSpace(game.MetadataExternalId)
            ? game.MetadataExternalId
            : null;
    }

    /// <summary>Steam's lifetime figures count when they are larger, so hours URAR also saw are never counted twice.</summary>
    public static bool Apply(Game game, SteamOwnedGame owned)
    {
        var changed = false;
        if (owned.Playtime > game.TotalPlaytime)
        {
            game.TotalPlaytime = owned.Playtime;
            changed = true;
        }

        if (owned.LastPlayedUtc is { } last && (game.LastPlayedAtUtc is null || last > game.LastPlayedAtUtc))
        {
            game.LastPlayedAtUtc = last;
            changed = true;
        }

        return changed;
    }
}

/// <summary>Brings Steam's playtime and last-played dates into games already in the library. Adds no games.</summary>
public sealed class SteamSyncService(IGameRepository games, ISteamWebApi api, ISteamAccountStore store)
{
    public bool IsConnected => store.Load().IsConnected;

    public async Task<SteamSyncResult> SyncAsync(CancellationToken ct = default)
    {
        var account = store.Load();
        if (!account.IsConnected)
        {
            throw new SteamApiException("Sign in with Steam and save your key first.");
        }

        var owned = await api.GetOwnedGamesAsync(account.ApiKey!, account.SteamId!, ct);
        var byId = new Dictionary<string, SteamOwnedGame>();
        foreach (var o in owned)
        {
            byId.TryAdd(o.AppId, o);
        }

        var library = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        int matched = 0, updated = 0;
        foreach (var game in library)
        {
            if (SteamSync.AppIdOf(game) is not { } id || !byId.TryGetValue(id, out var o))
            {
                continue;
            }

            matched++;
            if (SteamSync.Apply(game, o))
            {
                await games.UpdateAsync(game, ct);
                updated++;
            }
        }

        return new SteamSyncResult(owned.Count, matched, updated);
    }
}
