using System.Collections.Concurrent;
using Urar.Domain.Games;

namespace Urar.Application.Steam;

/// <summary>Reads a game's achievements from Steam once per run and remembers them, so opening a game again costs nothing.</summary>
public sealed class SteamAchievementService(ISteamWebApi api, ISteamAccountStore store)
{
    private readonly ConcurrentDictionary<string, IReadOnlyList<SteamAchievement>> _cache = new();

    /// <summary>Null when this game cannot have Steam achievements here: no Steam id, or no Steam connection.</summary>
    public async Task<IReadOnlyList<SteamAchievement>?> GetAsync(Game game, CancellationToken ct = default)
    {
        var account = store.Load();
        if (!account.IsConnected || SteamSync.AppIdOf(game) is not { } appId)
        {
            return null;
        }

        if (_cache.TryGetValue(appId, out var cached))
        {
            return cached;
        }

        var list = await api.GetAchievementsAsync(account.ApiKey!, account.SteamId!, appId, ct);
        var ordered = Order(list);
        _cache[appId] = ordered;
        return ordered;
    }

    /// <summary>Forget what was read, so the next look asks Steam again.</summary>
    public void Forget() => _cache.Clear();

    /// <summary>Unlocked first, newest on top; then the rest, the most commonly earned first.</summary>
    public static IReadOnlyList<SteamAchievement> Order(IEnumerable<SteamAchievement> list) => list
        .OrderByDescending(a => a.Unlocked)
        .ThenByDescending(a => a.UnlockedAtUtc ?? DateTime.MinValue)
        .ThenByDescending(a => a.GlobalPercent ?? -1)
        .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
        .ToList();
}
