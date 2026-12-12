using Urar.Application.Games;
using Urar.Application.Steam;
using Urar.Data.Steam;
using Urar.Domain.Games;

namespace Urar.Tests;

public class SteamAccountTests
{
    private static readonly DateTime Last = new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Steam_games_are_found_by_their_source_id_or_their_steam_page()
    {
        Assert.Equal("440", SteamSync.AppIdOf(new Game { Name = "A", SourceStore = SourceStore.Steam, SourceId = "440" }));
        Assert.Equal("10", SteamSync.AppIdOf(new Game { Name = "B", MetadataSource = MetadataSourceKind.SteamStore, MetadataExternalId = "10" }));
        Assert.Null(SteamSync.AppIdOf(new Game { Name = "C", SourceStore = SourceStore.Gog, SourceId = "99" }));
    }

    [Fact]
    public void Steam_playtime_counts_only_when_larger()
    {
        var game = new Game { Name = "A", TotalPlaytime = TimeSpan.FromHours(3), LastPlayedAtUtc = Last };

        Assert.False(SteamSync.Apply(game, new SteamOwnedGame("1", "A", TimeSpan.FromHours(2), Last.AddDays(-5))));
        Assert.Equal(TimeSpan.FromHours(3), game.TotalPlaytime);

        Assert.True(SteamSync.Apply(game, new SteamOwnedGame("1", "A", TimeSpan.FromHours(10), Last.AddDays(2))));
        Assert.Equal(TimeSpan.FromHours(10), game.TotalPlaytime);
        Assert.Equal(Last.AddDays(2), game.LastPlayedAtUtc);
    }

    [Fact]
    public void Owned_games_are_read_from_steams_answer()
    {
        var games = SteamWebApi.ParseOwnedGames("""
            {"response":{"game_count":2,"games":[
              {"appid":440,"name":"Team Fortress 2","playtime_forever":120,"rtime_last_played":1700000000},
              {"appid":10,"name":"Counter-Strike","playtime_forever":0,"rtime_last_played":0}]}}
            """);

        Assert.Equal(2, games.Count);
        Assert.Equal("440", games[0].AppId);
        Assert.Equal(TimeSpan.FromHours(2), games[0].Playtime);
        Assert.NotNull(games[0].LastPlayedUtc);
        Assert.Null(games[1].LastPlayedUtc);
    }

    [Fact]
    public void A_private_profile_gives_a_clear_problem()
    {
        var ex = Assert.Throws<SteamApiException>(() => SteamWebApi.ParseOwnedGames("""{"response":{}}"""));
        Assert.Contains("Public", ex.Message);
    }

    [Fact]
    public void The_steam_id_is_read_only_from_steams_own_address()
    {
        Assert.Equal("76561198000000000", SteamOpenIdLogin.ReadSteamId("https://steamcommunity.com/openid/id/76561198000000000"));
        Assert.Null(SteamOpenIdLogin.ReadSteamId("https://evil.example/openid/id/76561198000000000"));
        Assert.Null(SteamOpenIdLogin.ReadSteamId("https://steamcommunity.com/openid/id/abc"));
        Assert.Null(SteamOpenIdLogin.ReadSteamId(null));
    }

    [Fact]
    public async Task Sync_updates_only_library_games_steam_knows()
    {
        using var db = new TestDbFactory();
        var repo = new GameRepository(db);
        await repo.AddAsync(new Game { Name = "Known", SourceStore = SourceStore.Steam, SourceId = "440" });
        await repo.AddAsync(new Game { Name = "Other", SourceStore = SourceStore.Gog, SourceId = "7" });

        var store = new MemoryStore(new SteamAccountData("76561198000000000", "key"));
        var api = new FakeApi([new SteamOwnedGame("440", "Known", TimeSpan.FromHours(5), Last), new SteamOwnedGame("999", "Unowned here", TimeSpan.FromHours(1), null)]);
        var result = await new SteamSyncService(repo, api, store).SyncAsync();

        Assert.Equal(new SteamSyncResult(2, 1, 1), result);
        var known = (await repo.ListAsync(new GameQuery())).Single(g => g.Name == "Known");
        Assert.Equal(TimeSpan.FromHours(5), known.TotalPlaytime);
    }

    private sealed class MemoryStore(SteamAccountData data) : ISteamAccountStore
    {
        public SteamAccountData Load() => data;
        public void Save(SteamAccountData d) => data = d;
    }

    private sealed class FakeApi(IReadOnlyList<SteamOwnedGame> games) : ISteamWebApi
    {
        public Task<IReadOnlyList<SteamOwnedGame>> GetOwnedGamesAsync(string apiKey, string steamId, CancellationToken ct = default) => Task.FromResult(games);
    }
}
