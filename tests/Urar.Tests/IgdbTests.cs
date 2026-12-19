using System.Net;
using Urar.Application.Artwork;
using Urar.Application.Metadata;
using Urar.Data;
using Urar.Data.Igdb;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class IgdbParserTests
{
    private const string SearchJson = """
        [
          { "id": 1942, "name": "The Witcher 3: Wild Hunt", "first_release_date": 1431993600,
            "cover": { "id": 1, "image_id": "co1wyy" },
            "involved_companies": [
              { "developer": false, "company": { "name": "Bandai Namco" } },
              { "developer": true, "company": { "name": "CD PROJEKT RED" } } ] },
          { "id": 7, "name": "No extras" }
        ]
        """;

    private const string GameJson = """
        [{ "id": 1942, "name": "The Witcher 3: Wild Hunt", "summary": "Hunt monsters.",
           "first_release_date": 1431993600,
           "genres": [ { "name": "RPG" }, { "name": "Adventure" } ],
           "collections": [ { "name": "The Witcher" } ],
           "franchises": [ { "name": "The Witcher" } ],
           "cover": { "image_id": "co1wyy" },
           "artworks": [ { "image_id": "ar1" } ],
           "screenshots": [ { "image_id": "sc1" } ],
           "involved_companies": [
             { "developer": true, "publisher": false, "company": { "name": "CD PROJEKT RED" } },
             { "developer": false, "publisher": true, "company": { "name": "Bandai Namco" } } ] }]
        """;

    [Fact]
    public void Search_reads_name_year_developer_and_cover()
    {
        var results = IgdbParser.ParseSearch(SearchJson);

        Assert.Equal(2, results.Count);
        Assert.Equal("1942", results[0].ExternalId);
        Assert.Equal(2015, results[0].Year);
        Assert.Equal("CD PROJEKT RED", results[0].Developer);
        Assert.Equal("https://images.igdb.com/igdb/image/upload/t_cover_small/co1wyy.jpg", results[0].CoverUrl);
        Assert.Null(results[1].Developer);
        Assert.Null(results[1].CoverUrl);
    }

    [Fact]
    public void Game_reads_every_field()
    {
        var meta = IgdbParser.ParseGame(GameJson);

        Assert.NotNull(meta);
        Assert.Equal("CD PROJEKT RED", meta.Developer);
        Assert.Equal("Bandai Namco", meta.Publisher);
        Assert.Equal("Hunt monsters.", meta.Description);
        Assert.Equal(new DateOnly(2015, 5, 19), meta.ReleaseDate);
        Assert.Equal(["RPG", "Adventure"], meta.Genres);
        Assert.Equal("The Witcher", meta.Series);
        Assert.Equal("The Witcher", meta.Franchise);
        Assert.EndsWith("t_cover_big/co1wyy.jpg", meta.CoverUrl);
        Assert.EndsWith("t_1080p/ar1.jpg", meta.HeroUrl);
    }

    [Fact]
    public void Game_falls_back_to_a_screenshot_when_there_is_no_artwork()
    {
        var meta = IgdbParser.ParseGame("""[{ "id": 5, "name": "X", "screenshots": [ { "image_id": "sc9" } ] }]""");

        Assert.EndsWith("t_1080p/sc9.jpg", meta!.HeroUrl);
    }

    [Fact]
    public void Game_reads_up_to_five_screenshots()
    {
        var shots = string.Join(",", Enumerable.Range(1, 8).Select(i => $$"""{ "image_id": "s{{i}}" }"""));
        var meta = IgdbParser.ParseGame($$"""[{ "id": 1, "name": "X", "screenshots": [ {{shots}} ] }]""");

        Assert.Equal(5, meta!.ScreenshotUrls!.Count);
        Assert.EndsWith("t_screenshot_big/s1.jpg", meta.ScreenshotUrls[0]);
    }

    [Fact]
    public void Empty_answer_means_no_game()
    {
        Assert.Null(IgdbParser.ParseGame("[]"));
        Assert.Empty(IgdbParser.ParseSearch("[]"));
    }
}

public sealed class MetadataMatcherTests
{
    private static MetadataMatch M(string name) => new(MetadataSourceKind.Igdb, name, name);

    [Theory]
    [InlineData("The Witcher 3 - Wild Hunt", "The Witcher 3: Wild Hunt")]
    [InlineData("hollow knight", "Hollow Knight")]
    [InlineData("Dark Souls III", "Dark Souls III")]
    [InlineData("Diablo 4", "Diablo IV")]
    [InlineData("Diablo IV", "Diablo 4")]
    [InlineData("Mega Man X", "Mega Man 10")]
    [InlineData("Fire & Ice", "Fire and Ice")]
    public void Same_game_is_matched(string folderName, string igdbName)
    {
        Assert.Equal(igdbName, MetadataMatcher.Best(folderName, [M("Something Else"), M(igdbName)])?.Name);
    }

    [Fact]
    public void Edition_suffix_still_matches()
    {
        Assert.NotNull(MetadataMatcher.Best("Hades", [M("Hades: Definitive Edition")]));
    }

    [Theory]
    [InlineData("Hades", "Hades II")]
    [InlineData("Doom", "Doom 3")]
    [InlineData("Portal", "Portal 2")]
    [InlineData("Portal", "Portal Stories")]
    [InlineData("Alpha", "Zeta")]
    public void A_sequel_or_other_game_is_not_matched(string name, string other)
    {
        Assert.Null(MetadataMatcher.Best(name, [M(other)]));
    }

    [Fact]
    public void Exact_match_wins_over_an_earlier_close_one()
    {
        Assert.Equal("Portal", MetadataMatcher.Best("Portal", [M("Portal Stories"), M("Portal")])?.Name);
    }
}

public sealed class QueryVariantTests
{
    [Fact]
    public void Folder_leftovers_are_removed_in_a_second_query()
    {
        Assert.Equal(["Hades (GOG) v1.2.3", "Hades"], MetadataService.QueryVariants("Hades (GOG) v1.2.3"));
        Assert.Equal(["Cyberpunk 2077 Build 4411", "Cyberpunk 2077"], MetadataService.QueryVariants("Cyberpunk 2077 Build 4411"));
    }

    [Fact]
    public void A_clean_name_has_one_query()
    {
        Assert.Equal(["Clair Obscur: Expedition 33"], MetadataService.QueryVariants("Clair Obscur: Expedition 33"));
    }
}

public sealed class IgdbProviderTests
{
    private sealed class FakeStore(MetadataCredentials? credentials) : IMetadataCredentialStore
    {
        public MetadataCredentials? Load() => credentials;
        public void Save(MetadataCredentials? c) { }
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json) };

    [Fact]
    public async Task Search_signs_in_once_then_sends_the_key_and_token()
    {
        var handler = new FakeHandler(r => r.RequestUri!.Host == "id.twitch.tv"
            ? Json("""{ "access_token": "tok", "expires_in": 5000 }""")
            : Json("""[{ "id": 3, "name": "Celeste" }]"""));
        var provider = new IgdbMetadataProvider(new HttpClient(handler), new FakeStore(new("id", "secret")));

        var first = await provider.SearchAsync("Celeste");
        await provider.SearchAsync("Celeste");

        Assert.Equal("Celeste", first[0].Name);
        Assert.Equal(1, handler.Requests.Count(r => r.RequestUri!.Host == "id.twitch.tv"));
        var api = handler.Requests.Last();
        Assert.Equal("id", api.Headers.GetValues("Client-ID").Single());
        Assert.Equal("tok", api.Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task Without_a_key_the_provider_says_so()
    {
        var provider = new IgdbMetadataProvider(new HttpClient(new FakeHandler(_ => Json("[]"))), new FakeStore(null));

        Assert.False(provider.IsConfigured);
        await Assert.ThrowsAsync<MetadataException>(() => provider.SearchAsync("x"));
    }

    [Fact]
    public async Task A_rejected_key_gives_a_readable_message()
    {
        var provider = new IgdbMetadataProvider(
            new HttpClient(new FakeHandler(_ => Json("{}", HttpStatusCode.BadRequest))), new FakeStore(new("id", "bad")));

        var problem = await provider.CheckConnectionAsync();

        Assert.Contains("did not accept", problem);
    }

    [Fact]
    public async Task Quotes_in_a_name_cannot_break_the_query()
    {
        string? body = null;
        var handler = new FakeHandler(r =>
        {
            if (r.RequestUri!.Host == "id.twitch.tv")
            {
                return Json("""{ "access_token": "t", "expires_in": 5000 }""");
            }

            body = r.Content!.ReadAsStringAsync().Result;
            return Json("[]");
        });
        var provider = new IgdbMetadataProvider(new HttpClient(handler), new FakeStore(new("id", "s")));

        await provider.SearchAsync("Say \"hi\"; limit 500");

        Assert.StartsWith("search \"Say  hi ; limit 500\";", body);
    }
}

public sealed class MetadataServiceTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _repo;

    public MetadataServiceTests() => _repo = new GameRepository(_db);

    public void Dispose() => _db.Dispose();

    private sealed class FakeProvider(params MetadataMatch[] matches) : IMetadataProvider
    {
        public string Name => "Fake";
        public bool IsConfigured => true;
        public bool Fail { get; set; }
        public Task<string?> CheckConnectionAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
            Fail ? throw new MetadataException("offline") : Task.FromResult<IReadOnlyList<MetadataMatch>>(matches);

        public Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default) =>
            Task.FromResult<GameMetadata?>(new GameMetadata
            {
                Source = MetadataSourceKind.Igdb,
                ExternalId = externalId,
                Name = "Celeste",
                Developer = "Maddy Makes Games",
                Description = "Climb.",
                CoverUrl = "https://example.test/cover.jpg",
                ScreenshotUrls = ["https://example.test/s1.jpg", "https://example.test/s2.jpg"],
            });
    }

    private sealed class FakeArtwork : IArtworkStore
    {
        public List<ArtworkKind> Downloads { get; } = [];
        public Task<string> ImportAsync(Guid gameId, ArtworkKind kind, string sourcePath, CancellationToken ct = default) => Task.FromResult(sourcePath);

        public Task<string> DownloadAsync(Guid gameId, ArtworkKind kind, string url, int slot = 0, CancellationToken ct = default)
        {
            Downloads.Add(kind);
            return Task.FromResult($"/art/{kind}{slot}.jpg");
        }
    }

    private async Task<Game> AddAsync(string name)
    {
        var game = new Game { Name = name };
        await _repo.AddAsync(game);
        return game;
    }

    [Fact]
    public async Task Auto_match_fills_fields_and_saves_the_cover()
    {
        var game = await AddAsync("celeste");
        var art = new FakeArtwork();
        var service = new MetadataService(new FakeProvider(new MetadataMatch(MetadataSourceKind.Igdb, "9", "Celeste")), art, _repo);

        Assert.True(await service.AutoMatchAsync(game));

        var saved = await _repo.GetAsync(game.Id);
        Assert.Equal("Maddy Makes Games", saved!.Developer);
        Assert.Equal(MetadataSourceKind.Igdb, saved.MetadataSource);
        Assert.Equal("9", saved.MetadataExternalId);
        Assert.Equal("/art/Cover0.jpg", saved.CoverPath);
        Assert.Equal(["/art/Screenshot0.jpg", "/art/Screenshot1.jpg"], saved.ScreenshotPaths);
    }

    [Fact]
    public async Task Fields_the_user_edited_are_not_replaced()
    {
        var game = await AddAsync("Celeste");
        game.ApplyEdit(new GameEdit("My Celeste", null, null, "Mine", null, [], [], null, null));
        game.ApplyArtwork("/mine.png", null, null, []);
        await _repo.UpdateAsync(game);
        var art = new FakeArtwork();
        var service = new MetadataService(new FakeProvider(new MetadataMatch(MetadataSourceKind.Igdb, "9", "Celeste")), art, _repo);

        await service.ApplyAsync(game, "9");

        var saved = await _repo.GetAsync(game.Id);
        Assert.Equal("My Celeste", saved!.Name);
        Assert.Equal("Mine", saved.Description);
        Assert.Equal("/mine.png", saved.CoverPath);
        Assert.Equal("Maddy Makes Games", saved.Developer);
        Assert.DoesNotContain(ArtworkKind.Cover, art.Downloads);
    }

    [Fact]
    public async Task A_match_picked_by_hand_can_replace_edits_but_only_where_it_has_a_value()
    {
        var game = await AddAsync("Celeste");
        game.ApplyEdit(new GameEdit("My Celeste", null, "My Publisher", "Mine", null, [], [], null, null));
        await _repo.UpdateAsync(game);
        var service = new MetadataService(new FakeProvider(), new FakeArtwork(), _repo);

        await service.ApplyAsync(game, "9", replaceEdits: true);

        var saved = await _repo.GetAsync(game.Id);
        Assert.Equal("Celeste", saved!.Name);
        Assert.Equal("Climb.", saved.Description);
        Assert.Equal("My Publisher", saved.Publisher);
        Assert.DoesNotContain(Game.Fields.Name, saved.OverriddenFields);
        Assert.Contains(Game.Fields.Publisher, saved.OverriddenFields);
    }

    [Fact]
    public async Task An_unclear_match_changes_nothing()
    {
        var game = await AddAsync("Celeste");
        var service = new MetadataService(new FakeProvider(new MetadataMatch(MetadataSourceKind.Igdb, "9", "Totally Different")), new FakeArtwork(), _repo);

        Assert.False(await service.AutoMatchAsync(game));
        Assert.Equal(MetadataSourceKind.None, (await _repo.GetAsync(game.Id))!.MetadataSource);
    }

    [Fact]
    public async Task Library_refresh_skips_games_that_already_have_information()
    {
        var done = await AddAsync("Celeste");
        done.MetadataSource = MetadataSourceKind.Igdb;
        await _repo.UpdateAsync(done);
        var fresh = await AddAsync("Celeste");
        var service = new MetadataService(new FakeProvider(new MetadataMatch(MetadataSourceKind.Igdb, "9", "Celeste")), new FakeArtwork(), _repo);

        var result = await service.RefreshLibraryAsync(onlyUnmatched: true);

        Assert.Equal(1, result.Matched);
        Assert.Null(result.Error);
        Assert.Equal(MetadataSourceKind.Igdb, (await _repo.GetAsync(fresh.Id))!.MetadataSource);
    }

    [Fact]
    public async Task Unrecognised_games_are_listed_with_their_ids_and_can_be_matched_afterwards()
    {
        var game = await AddAsync("Zzz Unknown");
        var service = new MetadataService(new FakeProvider(), new FakeArtwork(), _repo);

        var run = await service.RefreshLibraryAsync(onlyUnmatched: true);
        var found = await service.FindUnmatchedAsync();

        Assert.Equal(1, run.Unmatched);
        Assert.Equal(game.Id, run.UnmatchedGames![0].Id);
        Assert.Equal(game.Id, Assert.Single(found).Id);

        await service.ApplyToGameAsync(game.Id, "9");

        Assert.Empty(await service.FindUnmatchedAsync());
        Assert.Equal("Maddy Makes Games", (await _repo.GetAsync(game.Id))!.Developer);
    }

    [Fact]
    public async Task Library_refresh_stops_with_a_message_when_the_source_fails()
    {
        await AddAsync("A");
        await AddAsync("B");
        var provider = new FakeProvider { Fail = true };
        var service = new MetadataService(provider, new FakeArtwork(), _repo);

        var result = await service.RefreshLibraryAsync(onlyUnmatched: true);

        Assert.Equal("offline", result.Error);
        Assert.Equal(0, result.Matched);
    }
}

public sealed class ArtworkDownloadTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "urar-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private sealed class BytesHandler(byte[] bytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    }

    [Fact]
    public async Task Download_saves_the_file_and_replaces_only_the_previous_download()
    {
        var store = new ArtworkStore(_root, new HttpClient(new BytesHandler([7, 7])));
        var id = Guid.NewGuid();
        var folder = Path.Combine(_root, id.ToString("N"));
        Directory.CreateDirectory(folder);
        var mine = Path.Combine(folder, "cover-mine.png");
        await File.WriteAllBytesAsync(mine, [1]);

        var first = await store.DownloadAsync(id, ArtworkKind.Cover, "https://example.test/a/c.jpg");
        var second = await store.DownloadAsync(id, ArtworkKind.Cover, "https://example.test/a/c.jpg");

        Assert.EndsWith(".jpg", first);
        Assert.NotEqual(first, second);

        // A new download keeps the old one, so a failed save or an undo never finds its picture gone.
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.Equal(new byte[] { 7, 7 }, await File.ReadAllBytesAsync(second));

        // Pruning removes only the downloaded picture no game uses; the one in use and the user's own stay.
        var game = new Game { Id = id, Name = "G", CoverPath = second };
        Assert.Equal(1, ArtworkStore.PruneUnused(_root, [game], TimeSpan.Zero));
        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.True(File.Exists(mine));
    }

    [Fact]
    public async Task Pruning_leaves_recent_downloads_and_does_nothing_without_games()
    {
        var store = new ArtworkStore(_root, new HttpClient(new BytesHandler([7])));
        var id = Guid.NewGuid();
        var recent = await store.DownloadAsync(id, ArtworkKind.Cover, "https://example.test/a/c.jpg");

        Assert.Equal(0, ArtworkStore.PruneUnused(_root, [new Game { Name = "Other" }], TimeSpan.FromDays(1)));
        Assert.Equal(0, ArtworkStore.PruneUnused(_root, [], TimeSpan.Zero));
        Assert.True(File.Exists(recent));
    }
}
