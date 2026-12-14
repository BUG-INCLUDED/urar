using Urar.Application.Discover;
using Urar.Application.Steam;
using Urar.Data.Discover;
using Urar.Data.Steam;

namespace Urar.Tests;

public class StoreRulesTests
{
    private static StoreCandidate C(string id, string name) => new(id, name);

    [Fact]
    public void Name_keys_ignore_marks_the_and_bracketed_years()
    {
        Assert.Contains("doom", StoreRules.NameKeys("DOOM (2016)"));
        Assert.Contains(StoreRules.NameKeys("Metro: Last Light Redux"), k => k == "metrolastlight");
        Assert.Equal(StoreRules.NameKeys("Diablo IV")[0], StoreRules.NameKeys("Diablo 4")[0]);
    }

    [Fact]
    public void Latest_edition_wins_over_the_original()
    {
        var pick = StoreRules.PickLatest("Metro: Last Light", [C("1", "Metro: Last Light"), C("2", "Metro: Last Light Redux"), C("3", "Metro Exodus")]);
        Assert.Equal("2", pick?.Id);
    }

    [Fact]
    public void Remastered_beats_complete_beats_plain()
    {
        var pick = StoreRules.PickLatest("Mass Effect", [C("1", "Mass Effect"), C("2", "Mass Effect Complete Edition"), C("3", "Mass Effect Remastered")]);
        Assert.Equal("3", pick?.Id);
    }

    [Fact]
    public void A_remake_is_a_different_game()
    {
        var pick = StoreRules.PickLatest("Resident Evil 2", [C("1", "Resident Evil 2"), C("2", "Resident Evil 2 Remake")]);
        Assert.Equal("1", pick?.Id);
    }

    [Fact]
    public void Add_ons_and_other_games_are_not_picked()
    {
        Assert.Null(StoreRules.PickLatest("Portal", [C("1", "Portal Soundtrack"), C("2", "Portal 2")]));
        Assert.Equal("5", StoreRules.PickLatest("Portal", [C("1", "Portal Soundtrack"), C("5", "Portal")])?.Id);
    }

    [Theory]
    [InlineData("Skyrim Expansion Pack", true)]
    [InlineData("Game - Season Pass", true)]
    [InlineData("Game Original Soundtrack", true)]
    [InlineData("Demolition Man", false)]
    [InlineData("Portal 2", false)]
    public void Name_patterns_find_add_ons(string name, bool expected) => Assert.Equal(expected, StoreRules.LooksLikeAddOn(name));

    [Fact]
    public void Steam_type_decides_when_known()
    {
        var owned = new HashSet<string>();
        Assert.Equal(ItemKind.Dlc, StoreRules.Classify("Anything", "dlc", "Base Game", owned).Kind);
        Assert.Equal("Base Game", StoreRules.Classify("Anything", "dlc", "Base Game", owned).BaseGame);
        Assert.Equal(ItemKind.Game, StoreRules.Classify("Portal Expansion", "game", null, owned).Kind);
    }

    [Fact]
    public void A_title_that_starts_with_an_owned_game_is_marked()
    {
        var owned = new HashSet<string> { Urar.Application.Metadata.MetadataMatcher.BaseKey("Half-Life 2") };
        var (kind, baseGame) = StoreRules.Classify("Half-Life 2: Episode One", null, null, owned);
        Assert.Equal(ItemKind.Dlc, kind);
        Assert.Equal("Half-Life 2", baseGame);
        Assert.Equal(ItemKind.Game, StoreRules.Classify("Metro: Last Light", null, null, owned).Kind);
    }

    [Fact]
    public void Availability_follows_the_store_page()
    {
        Assert.Equal(StoreAvailability.Unknown, StoreRules.Availability(null));
        Assert.Equal(StoreAvailability.Available, StoreRules.Availability(new StoreCard(null, null, "$5", 500)));
        Assert.Equal(StoreAvailability.Available, StoreRules.Availability(new StoreCard(null, null, "Free", 0)));
        Assert.Equal(StoreAvailability.ComingSoon, StoreRules.Availability(new StoreCard(null, null, null, ComingSoon: true)));
        Assert.Equal(StoreAvailability.Available, StoreRules.Availability(new StoreCard(null, null, null)));
        Assert.Equal(StoreAvailability.NotForSale, StoreRules.Availability(new StoreCard(null, null, null, NoPurchaseOption: true)));
        Assert.False(StoreRules.ShowsButton(StoreAvailability.NotForSale));
    }

    [Fact]
    public void One_genre_cannot_fill_the_list()
    {
        var items = Enumerable.Range(0, 12).Select(i => new DiscoverItem { Key = "s" + i, Name = "S" + i, Genres = ["Shooter"] })
            .Concat(Enumerable.Range(0, 3).Select(i => new DiscoverItem { Key = "p" + i, Name = "P" + i, Genres = ["Puzzle"] }))
            .ToList();
        var top = StoreRules.LimitPerGenre(items, 9);
        Assert.Equal(9, top.Count);
        Assert.Equal(3, top.Take(6).Count(i => i.Genres[0] == "Puzzle"));
        Assert.True(top.Take(6).Count(i => i.Genres[0] == "Shooter") <= 3);
    }

    [Fact]
    public void A_missing_price_alone_does_not_hide_a_game_but_no_way_to_buy_does()
    {
        var bundleOnly = SteamStoreCards.Parse("""{"1":{"success":true,"data":{"name":"A","type":"game","package_groups":[{"name":"default"}]}}}""", "1");
        Assert.Equal(StoreAvailability.Available, StoreRules.Availability(bundleOnly));
        var delisted = SteamStoreCards.Parse("""{"2":{"success":true,"data":{"name":"B","type":"game","packages":[],"package_groups":[]}}}""", "2");
        Assert.Equal(StoreAvailability.NotForSale, StoreRules.Availability(delisted));
    }

    [Fact]
    public void Link_stats_count_each_store()
    {
        var items = new List<DiscoverItem>
        {
            new() { Key = "a", SteamAppId = "1", GogSlug = "game/a" },
            new() { Key = "b", EpicSlug = "b" },
            new() { Key = "c" },
        };
        Assert.Equal("Links: Steam 1 of 3 · GOG 1 · Epic 1", DiscoverService.LinkStats(items));
    }

    [Fact]
    public void The_mix_branches_out_of_the_top_genre()
    {
        var shooters = Enumerable.Range(0, 20).Select(i => new DiscoverItem { Key = "s" + i, Name = "S" + i, Genres = ["Shooter"], Score = 100 - i });
        var others = Enumerable.Range(0, 6).Select(i => new DiscoverItem { Key = "r" + i, Name = "R" + i, Genres = [i % 2 == 0 ? "RPG" : "Strategy"], Score = 10 - i });
        var mixed = StoreRules.Mix(shooters.Concat(others).ToList(), "Shooter", 12);
        Assert.Equal(12, mixed.Count);
        Assert.True(mixed.Take(8).Count(i => i.Genres[0] != "Shooter") >= 3);
    }

    [Fact]
    public void Steam_page_facts_are_read()
    {
        var card = SteamStoreCards.Parse("""{"3":{"success":true,"data":{"name":"G","developers":["Rockstar North"],"publishers":["Rockstar Games"],"genres":[{"id":"1","description":"Action"}]}}}""", "3");
        Assert.Equal("Rockstar North", card?.Developers?[0]);
        Assert.Equal("Rockstar Games", card?.Publishers?[0]);
        Assert.Equal("Action", card?.Genres?[0]);
    }

    [Fact]
    public void Steam_app_list_is_parsed_and_indexed()
    {
        var apps = SteamCatalog.ParseAppList("""{"applist":{"apps":[{"appid":1,"name":"Metro: Last Light Redux"},{"appid":2,"name":""},{"appid":3,"name":"Portal"}]}}""");
        Assert.Equal(2, apps.Count);
        var index = SteamCatalog.BuildIndex(apps);
        Assert.Equal("1", index["metrolastlight"][0].Id);
    }

    [Fact]
    public void Store_card_reads_type_fullgame_and_coming_soon()
    {
        var card = SteamStoreCards.Parse("""{"7":{"success":true,"data":{"name":"Add","type":"dlc","fullgame":{"appid":"1","name":"Base"},"release_date":{"coming_soon":true,"date":"Soon"}}}}""", "7");
        Assert.Equal("dlc", card?.Type);
        Assert.Equal("Base", card?.FullGameName);
        Assert.True(card?.ComingSoon);
    }

    private sealed class Account(SteamAccountData data) : ISteamAccountStore
    {
        public SteamAccountData Load() => data;
        public void Save(SteamAccountData d) { }
    }

    private sealed class Web(string? country) : ISteamWebApi
    {
        public Task<IReadOnlyList<SteamAchievement>> GetAchievementsAsync(string apiKey, string steamId, string appId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SteamAchievement>>([]);
        public Task<IReadOnlyList<SteamOwnedGame>> GetOwnedGamesAsync(string apiKey, string steamId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<SteamOwnedGame>>([]);
        public Task<string?> GetCountryAsync(string apiKey, string steamId, CancellationToken ct = default) => Task.FromResult(country);
    }

    [Fact]
    public async Task Region_prefers_the_steam_account_then_the_computer_then_the_us()
    {
        var linked = new Account(new SteamAccountData("1", "k"));
        Assert.Equal("ma", await new StoreRegion(linked, new Web("MA"), () => "FR").CountryAsync());
        Assert.Equal("fr", await new StoreRegion(linked, new Web(null), () => "FR").CountryAsync());
        Assert.Equal("fr", await new StoreRegion(new Account(new SteamAccountData()), new Web("MA"), () => "FR").CountryAsync());
        Assert.Equal("us", await new StoreRegion(new Account(new SteamAccountData()), new Web(null), () => "IV").CountryAsync());
    }

    [Fact]
    public void Steam_profile_country_is_read()
    {
        Assert.Equal("MA", SteamWebApi.ParseCountry("""{"response":{"players":[{"loccountrycode":"MA"}]}}"""));
        Assert.Null(SteamWebApi.ParseCountry("""{"response":{"players":[{}]}}"""));
    }
}
