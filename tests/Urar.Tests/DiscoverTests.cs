using Urar.Application.Discover;
using Urar.Application.Steam;
using Urar.Data.Discover;
using Urar.Domain.Games;

namespace Urar.Tests;

public class DiscoverTests
{
    [Fact]
    public void Source_genre_labels_map_to_our_list_and_the_rest_is_ignored()
    {
        var genres = DiscoverGenres.Map(["first-person shooter", "metroidvania", "survival horror", "action role-playing game", "video game"]);

        Assert.Contains("Shooter (FPS & TPS)", genres);
        Assert.Contains("Metroidvania", genres);
        Assert.Contains("Survival Horror", genres);
        Assert.DoesNotContain("Survival", genres);
        Assert.Contains("Action RPG (ARPG)", genres);
        Assert.Equal(4, genres.Count);
    }

    [Fact]
    public void Every_genre_of_ours_has_a_name_to_ask_wikidata_with()
    {
        Assert.Equal(34, DiscoverGenres.All.Count);
        Assert.All(DiscoverGenres.All, g => Assert.NotEmpty(DiscoverGenres.WikidataLabels(g)));
    }

    private static WikidataHit Hit(string q, string name, int links, string relation = "genre", string? because = null) =>
        new(q, name, "1", null, links, relation, because);

    [Fact]
    public void Genre_comes_first_then_series_developer_and_publisher_then_fame()
    {
        var weights = new Dictionary<string, double> { ["Metroidvania"] = 10, ["Platformer"] = 2 };
        var facts = new Dictionary<string, WikidataFacts>
        {
            ["Q1"] = new("Q1", ["metroidvania"], null, null, null, 2020),
            ["Q2"] = new("Q2", ["sports video game"], null, null, "Big Series", 2019),
            ["Q3"] = new("Q3", ["metroidvania"], "Dev", null, null, 2021),
        };

        var items = DiscoverRanker.Rank(
            [Hit("Q1", "Fits the genre", 20), Hit("Q2", "Same series, wrong genre", 90, "series", "Old Favourite"), Hit("Q3", "Fits and same studio", 20, "developer", "Old Favourite")],
            facts, weights, 10);

        Assert.Equal(["Fits and same studio", "Fits the genre", "Same series, wrong genre"], items.Select(i => i.Name));
        Assert.Contains("Same developer as Old Favourite", items[0].Reasons);
        Assert.Contains("You play a lot of Metroidvania", items[1].Reasons);
        Assert.Contains("Same series as Old Favourite", items[2].Reasons);
    }

    [Fact]
    public void A_game_with_no_link_to_the_user_is_not_recommended()
    {
        var facts = new Dictionary<string, WikidataFacts> { ["Q1"] = new("Q1", ["something odd"], null, null, null, null) };
        var items = DiscoverRanker.Rank([Hit("Q1", "Unrelated", 50)], facts, new Dictionary<string, double> { ["Metroidvania"] = 5 }, 10);
        Assert.Empty(items);
    }

    [Fact]
    public void Seeds_are_the_most_played_with_steam_hours_filling_in()
    {
        var library = new[]
        {
            new Game { Name = "Mine", SourceStore = SourceStore.Steam, SourceId = "1", TotalPlaytime = TimeSpan.FromHours(2) },
            new Game { Name = "Epic Only", TotalPlaytime = TimeSpan.FromHours(9) },
            new Game { Name = "Never Played" },
        };
        var owned = new[] { new SteamOwnedGame("1", "Mine", TimeSpan.FromHours(50), null), new SteamOwnedGame("2", "Not In Library", TimeSpan.FromHours(30), null) };

        var seeds = DiscoverService.BuildSeeds(library, owned);

        Assert.Equal(["Mine", "Not In Library", "Epic Only"], seeds.Select(s => s.Name));
        Assert.Equal(50, seeds[0].Hours);
        Assert.Null(seeds[2].SteamAppId);
    }

    [Fact]
    public void Queries_escape_quotes_in_names()
    {
        var query = WikidataClient.BuildRelativesQuery(["Baldur's \"Gate\""], byName: true);
        Assert.Contains("\"Baldur's \\\"Gate\\\"\"@en", query);
        Assert.Contains("wdt:P1733", WikidataClient.BuildRelativesQuery(["440"], byName: false));
    }

    [Fact]
    public void Wikidata_rows_become_hits_and_facts()
    {
        var hits = WikidataClient.ParseHits("""
            {"results":{"bindings":[
              {"game":{"value":"http://www.wikidata.org/entity/Q123"},"gameLabel":{"value":"Hollow Knight"},"steam":{"value":"367520"},"links":{"value":"61"},
               "rel":{"value":"developer"},"seed":{"value":"http://www.wikidata.org/entity/Q9"},"seedLabel":{"value":"Some Game"}},
              {"game":{"value":"http://www.wikidata.org/entity/Q5"},"gameLabel":{"value":"Q5"},"links":{"value":"3"}}]}}
            """, "genre");

        var hit = Assert.Single(hits);
        Assert.Equal("Q123", hit.QId);
        Assert.Equal("367520", hit.SteamAppId);
        Assert.Equal(61, hit.Links);
        Assert.Equal("developer", hit.Relation);
        Assert.Equal("Some Game", hit.Because);
        Assert.Equal("Q9", hit.SeedQId);

        var facts = Assert.Single(WikidataClient.ParseFacts("""
            {"results":{"bindings":[{"game":{"value":"http://www.wikidata.org/entity/Q123"},"genres":{"value":"metroidvania|platform game"},
              "dev":{"value":"Team Cherry"},"year":{"value":"2017"}}]}}
            """));
        Assert.Equal(["metroidvania", "platform game"], facts.Genres);
        Assert.Equal("Team Cherry", facts.Developer);
        Assert.Equal(2017, facts.Year);
    }

    [Fact]
    public void Steam_store_page_data_gives_description_picture_and_price()
    {
        var card = SteamStoreCards.Parse("""
            {"367520":{"success":true,"data":{"short_description":"A bug adventure.","header_image":"https://x/h.jpg","is_free":false,"price_overview":{"final_formatted":"$14.99"}}}}
            """, "367520");

        Assert.Equal("A bug adventure.", card!.Description);
        Assert.Equal("$14.99", card.Price);
        Assert.Null(SteamStoreCards.Parse("""{"1":{"success":false}}""", "1"));
    }
}

public class StoreLinkTests
{
    [Fact]
    public void Only_an_exact_name_counts_as_the_game_on_steam()
    {
        const string json = """{"items":[{"id":1,"name":"Metro: Last Light Redux"},{"id":43160,"name":"Metro: Last Light"}]}""";
        Assert.Equal("43160", StoreLinks.ParseSteamSearch(json, "Metro Last Light"));
        Assert.Null(StoreLinks.ParseSteamSearch(json, "Metro 2033"));
    }

    [Fact]
    public void Only_an_exact_name_counts_as_the_game_on_gog()
    {
        const string json = """{"products":[{"title":"Hades II","slug":"hades-ii"},{"title":"Hades","slug":"hades"}]}""";
        Assert.Equal("hades", StoreLinks.ParseGogCatalog(json, "Hades"));
        Assert.Null(StoreLinks.ParseGogCatalog(json, "Hades III"));
        Assert.Equal("old", StoreLinks.ParseGogCatalog("""{"products":[{"title":"Old","storeLink":"https://www.gog.com/en/game/old"}]}""", "Old"));
    }
}
