using Urar.Application.Discover;
using Urar.Application.Metadata;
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
    public void Seeds_come_from_local_playtime_and_fall_back_to_the_library_for_new_users()
    {
        var library = new[]
        {
            new Game { Name = "Mine", SourceStore = SourceStore.Steam, SourceId = "1", TotalPlaytime = TimeSpan.FromHours(2) },
            new Game { Name = "Epic Only", TotalPlaytime = TimeSpan.FromHours(9) },
            new Game { Name = "Never Played" },
        };

        var seeds = DiscoverService.BuildSeeds(library);
        Assert.Equal(["Mine", "Epic Only"], seeds.Select(s => s.Name));
        Assert.Null(seeds[1].SteamAppId);

        var fresh = DiscoverService.BuildSeeds([new Game { Name = "B" }, new Game { Name = "A" }]);
        Assert.Equal(["A", "B"], fresh.Select(s => s.Name));
    }

    private sealed class NoStore : IDiscoverStore
    {
        public DiscoverResult? Load() => null;
        public void Save(DiscoverResult result) { }
        public HashSet<string> LoadDismissed() => [];
        public void SaveDismissed(IReadOnlyCollection<string> keys) { }
    }

    [Fact]
    public void An_owned_game_is_left_out_even_under_another_edition_name()
    {
        var service = new DiscoverService(null!, null!, null!, null!, null!, null!, new NoStore(), null!);
        var library = new[] { new Game { Name = "Metro: Last Light Redux" } };
        var owned = new[] { new SteamOwnedGame("5", "Hades", TimeSpan.Zero, null) };

        var (kept, leftOut) = service.LeaveOutOwned(
            [Hit("Q1", "Metro: Last Light", 50), Hit("Q2", "Hades", 40), Hit("Q3", "Something New", 30)], library, owned);

        Assert.Equal(["Something New"], kept.Select(h => h.Name));
        Assert.Equal(2, leftOut);
    }

    [Fact]
    public void Editions_of_one_game_are_listed_once()
    {
        var weights = new Dictionary<string, double> { ["Shooter (FPS & TPS)"] = 5 };
        var facts = new Dictionary<string, WikidataFacts>
        {
            ["Q1"] = new("Q1", ["first-person shooter"], null, null, null, 2013),
            ["Q2"] = new("Q2", ["first-person shooter"], null, null, null, 2014),
        };

        var items = DiscoverRanker.Rank([Hit("Q1", "Metro: Last Light", 40), Hit("Q2", "Metro: Last Light Redux", 20)], facts, weights, 10);

        Assert.Single(items);
    }

    [Fact]
    public void Gog_links_use_the_store_name_without_the_game_prefix()
    {
        Assert.Equal("downwell", DiscoverLinks.GogSlug("game/downwell"));
        Assert.Equal("downwell", DiscoverLinks.GogSlug("downwell"));
        Assert.Null(DiscoverLinks.GogSlug(" "));
        Assert.Equal("https://www.gog.com/en/game/downwell", DiscoverLinks.Gog("game/downwell"));
        Assert.Equal("downwell", WikidataClient.ParseHits("""{"results":{"bindings":[{"game":{"value":"http://www.wikidata.org/entity/Q1"},"gameLabel":{"value":"Downwell"},"gog":{"value":"game/downwell"},"links":{"value":"9"}}]}}""", "genre")[0].GogSlug);
    }

    [Fact]
    public void Recommendations_sort_by_date_price_and_name_with_unknowns_last()
    {
        DiscoverItem I(string name, double score, int? year = null, int? cents = null) => new() { Key = name, Name = name, Score = score, Year = year, PriceCents = cents };
        var items = new[] { I("B", 5, 2015, 1999), I("A", 9), I("C", 1, 2020, 499), I("D", 3, 2010, 0) };

        Assert.Equal(["A", "B", "D", "C"], DiscoverSorting.Apply(items, DiscoverSort.BestMatch).Select(i => i.Name));
        Assert.Equal(["C", "B", "D", "A"], DiscoverSorting.Apply(items, DiscoverSort.Newest).Select(i => i.Name));
        Assert.Equal(["D", "B", "C", "A"], DiscoverSorting.Apply(items, DiscoverSort.Oldest).Select(i => i.Name));
        Assert.Equal(["D", "C", "B", "A"], DiscoverSorting.Apply(items, DiscoverSort.PriceLow).Select(i => i.Name));
        Assert.Equal(["B", "C", "D", "A"], DiscoverSorting.Apply(items, DiscoverSort.PriceHigh).Select(i => i.Name));
        Assert.Equal(["A", "B", "C", "D"], DiscoverSorting.Apply(items, DiscoverSort.Name).Select(i => i.Name));
    }

    [Fact]
    public void Edition_words_at_the_end_of_a_name_are_ignored_but_remakes_stay_different()
    {
        Assert.Equal(MetadataMatcher.BaseKey("Metro 2033"), MetadataMatcher.BaseKey("Metro 2033 Redux"));
        Assert.Equal(MetadataMatcher.BaseKey("The Witcher 3: Wild Hunt"), MetadataMatcher.BaseKey("The Witcher 3: Wild Hunt - Complete Edition"));
        Assert.NotEqual(MetadataMatcher.BaseKey("Resident Evil 2"), MetadataMatcher.BaseKey("Resident Evil 2 Remake"));
        Assert.NotEqual(MetadataMatcher.BaseKey("Hades"), MetadataMatcher.BaseKey("Hades II"));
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
        Assert.Equal("1", StoreLinks.ParseSteamSearch("""{"items":[{"id":1,"name":"Metro: Last Light Redux"}]}""", "Metro: Last Light"));
    }

    [Fact]
    public void Only_an_exact_name_counts_as_the_game_on_gog()
    {
        const string json = """{"products":[{"title":"Hades II","slug":"hades-ii"},{"title":"Hades","slug":"hades"}]}""";
        Assert.Equal("hades", StoreLinks.ParseGogCatalog(json, "Hades"));
        Assert.Null(StoreLinks.ParseGogCatalog(json, "Hades III"));
        Assert.Equal("old", StoreLinks.ParseGogCatalog("""{"products":[{"title":"Old","storeLink":"https://www.gog.com/en/game/old"}]}""", "Old"));
    }

    [Fact]
    public void Epic_search_answers_give_a_store_page_only_for_the_right_game()
    {
        const string json = """
            {"data":{"Catalog":{"searchStore":{"elements":[
              {"title":"Hades II","productSlug":"hades-ii","catalogNs":{"mappings":[]}},
              {"title":"Hades","productSlug":"hades/home","catalogNs":{"mappings":[{"pageSlug":"hades","pageType":"productHome"}]}}]}}}}
            """;
        Assert.Equal("hades", StoreLinks.ParseEpicSearch(json, "Hades"));
        Assert.Null(StoreLinks.ParseEpicSearch(json, "Cyberpunk"));
    }

    [Fact]
    public void Wikidata_release_dates_and_steam_prices_are_read()
    {
        var facts = Assert.Single(WikidataClient.ParseFacts("""{"results":{"bindings":[{"game":{"value":"http://www.wikidata.org/entity/Q1"},"released":{"value":"2013-05-14T00:00:00Z"}}]}}"""));
        Assert.Equal(new DateOnly(2013, 5, 14), facts.Released);
        Assert.Equal(2013, facts.Year);

        var card = SteamStoreCards.Parse("""{"9":{"success":true,"data":{"is_free":false,"price_overview":{"final":1499,"final_formatted":"$14.99"},"release_date":{"date":"14 May, 2013"}}}}""", "9");
        Assert.Equal(1499, card!.PriceCents);
        Assert.Equal(new DateOnly(2013, 5, 14), card.Released);
    }
}
