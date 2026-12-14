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

    /// <summary>The country on the player's Steam profile (two letters), or null when it is not shown.</summary>
    Task<string?> GetCountryAsync(string apiKey, string steamId, CancellationToken ct = default) => Task.FromResult<string?>(null);
}

public interface ISteamLogin
{
    /// <summary>Opens Steam's own sign-in page and returns the SteamID once Steam confirms it. The password never reaches URAR.</summary>
    Task<string> SignInAsync(Action<string> openUrl, CancellationToken ct = default);
}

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
}
