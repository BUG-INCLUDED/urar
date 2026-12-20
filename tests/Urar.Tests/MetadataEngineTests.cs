using Urar.Application.Artwork;
using Urar.Application.Metadata;
using Urar.Data;
using Urar.Domain.Games;

namespace Urar.Tests;

public sealed class GenreVocabularyTests
{
    [Fact]
    public void Source_names_are_translated_and_unknown_ones_dropped()
    {
        var mapped = GenreVocabulary.MapAll(["Role-playing (RPG)", "Free To Play", "Indie", "Real Time Strategy (RTS)", "RPG"]);

        Assert.Equal(["RPG", "Indie", "Strategy"], mapped);
    }

    [Fact]
    public void The_vocabulary_stays_short()
    {
        Assert.InRange(GenreVocabulary.Terms.Count, 30, 70);
    }
}

public sealed class MetadataMergerTests
{
    private static SourceAnswer Answer(string source, Action<GameMetadataBuilder> build)
    {
        var b = new GameMetadataBuilder();
        build(b);
        return new SourceAnswer(source, "id-" + source, b.ToMetadata(source), DateTime.UtcNow);
    }

    private sealed class GameMetadataBuilder
    {
        public string? Name, Description, Developer, Cover, Hero;
        public DateOnly? Date;
        public List<string>? Genres;
        public List<string>? Shots;

        public GameMetadata ToMetadata(string source) => new()
        {
            Source = MetadataSourceKind.None,
            ExternalId = "id-" + source,
            Name = Name,
            Description = Description,
            Developer = Developer,
            ReleaseDate = Date,
            Genres = Genres,
            CoverUrl = Cover,
            HeroUrl = Hero,
            ScreenshotUrls = Shots,
        };
    }

    private static readonly SourceAnswer Steam = Answer("steam", b =>
    {
        b.Name = "Hades"; b.Description = "Steam text"; b.Developer = "Supergiant"; b.Cover = "steam-cover"; b.Hero = "steam-hero";
        b.Genres = ["Action", "Indie"]; b.Shots = ["s1"];
    });

    private static readonly SourceAnswer Igdb = Answer("igdb", b =>
    {
        b.Name = "Hades"; b.Description = "IGDB text"; b.Date = new DateOnly(2020, 9, 17); b.Cover = "igdb-cover";
        b.Genres = ["Role-playing (RPG)", "Hack and slash/Beat 'em up"]; b.Shots = ["i1", "i2"];
    });

    [Fact]
    public void Best_quality_takes_each_field_from_the_source_that_is_best_at_it()
    {
        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences())!;

        Assert.Equal("IGDB text", merged.Meta.Description);
        Assert.Equal("steam-cover", merged.Meta.CoverUrl);
        Assert.Equal(new DateOnly(2020, 9, 17), merged.Meta.ReleaseDate);
        Assert.Equal(["RPG", "Hack and slash"], merged.Meta.Genres);
        Assert.Equal("igdb", merged.Sources[Game.Fields.Description]);
        Assert.Equal("steam", merged.Sources[Game.Fields.Cover]);
    }

    [Fact]
    public void A_missing_value_falls_through_to_the_next_source()
    {
        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences())!;

        Assert.Equal("Supergiant", merged.Meta.Developer);
        Assert.Equal("steam-hero", merged.Meta.HeroUrl);
    }

    [Fact]
    public void Prefer_igdb_moves_igdb_first_everywhere_it_has_an_answer()
    {
        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences { Preset = MetadataPreferences.PreferIgdb })!;

        Assert.Equal("igdb-cover", merged.Meta.CoverUrl);
        Assert.Equal(["i1", "i2"], merged.Meta.ScreenshotUrls);
        Assert.Equal("steam-hero", merged.Meta.HeroUrl);
    }

    [Fact]
    public void Custom_choices_apply_per_field()
    {
        var prefs = new MetadataPreferences
        {
            Preset = MetadataPreferences.Custom,
            Preferred = new() { [Game.Fields.Description] = "steam" },
        };

        var merged = MetadataMerger.Merge([Steam, Igdb], prefs)!;

        Assert.Equal("Steam text", merged.Meta.Description);
        Assert.Equal("steam-cover", merged.Meta.CoverUrl);
    }

    [Fact]
    public void A_pin_on_one_game_beats_the_preset()
    {
        var pins = new Dictionary<string, string> { [Game.Fields.Cover] = "igdb" };

        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences(), pins)!;

        Assert.Equal("igdb-cover", merged.Meta.CoverUrl);
        Assert.Equal("igdb", merged.Sources[Game.Fields.Cover]);
    }

    [Fact]
    public void A_pin_to_a_source_with_no_answer_is_ignored()
    {
        var pins = new Dictionary<string, string> { [Game.Fields.Developer] = "igdb" };

        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences(), pins)!;

        Assert.Equal("Supergiant", merged.Meta.Developer);
    }

    [Fact]
    public void Nobody_answering_gives_nothing()
    {
        Assert.Null(MetadataMerger.Merge([], new MetadataPreferences()));
    }

    [Fact]
    public void The_cover_has_a_fallback_from_another_source()
    {
        var merged = MetadataMerger.Merge([Steam, Igdb], new MetadataPreferences())!;

        Assert.Equal("igdb-cover", merged.Meta.CoverFallbackUrl);
    }
}

public sealed class MultiSourceServiceTests : IDisposable
{
    private readonly TestDbFactory _db = new();
    private readonly GameRepository _repo;

    public MultiSourceServiceTests() => _repo = new GameRepository(_db);

    public void Dispose() => _db.Dispose();

    private sealed class NoSettings : IMetadataSettings
    {
        public string? DefaultProviderId { get; set; }
    }

    private sealed class Source(string id, string name, string description, string cover, bool fail = false, bool empty = false, Func<Task>? whileFetching = null) : IMetadataProvider
    {
        public int Gets { get; private set; }
        public string Name => id.ToUpperInvariant();
        public string Id => id;
        public bool IsConfigured => true;
        public Task<string?> CheckConnectionAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

        public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
            fail
                ? throw new MetadataException("blocked")
                : Task.FromResult<IReadOnlyList<MetadataMatch>>(empty ? [] : [new MetadataMatch(MetadataSourceKind.None, id + "-1", name)]);

        public async Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default)
        {
            Gets++;
            if (whileFetching is not null)
            {
                await whileFetching();
            }

            return new GameMetadata
            {
                Source = MetadataSourceKind.None,
                ExternalId = externalId,
                Name = name,
                Description = description,
                CoverUrl = cover,
            };
        }
    }

    private sealed class Art : IArtworkStore
    {
        public List<string> Urls { get; } = [];
        public Task<string> ImportAsync(Guid gameId, ArtworkKind kind, string sourcePath, CancellationToken ct = default) => Task.FromResult(sourcePath);

        public Task<string> DownloadAsync(Guid gameId, ArtworkKind kind, string url, int slot = 0, CancellationToken ct = default)
        {
            Urls.Add(url);
            return Task.FromResult("/art/" + url);
        }
    }

    private (MetadataService Service, MetadataProviderCatalog Catalog, Art Art) Build(params IMetadataProvider[] sources)
    {
        var catalog = new MetadataProviderCatalog(sources, new NoSettings(), new InMemoryMetadataPreferences());
        var art = new Art();
        return (new MetadataService(catalog, art, _repo, new InMemoryMetadataSnapshotStore()), catalog, art);
    }

    private async Task<Game> AddAsync(string name = "Hades")
    {
        var game = new Game { Name = name };
        await _repo.AddAsync(game);
        return game;
    }

    [Fact]
    public async Task With_one_source_on_only_that_source_is_asked()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam"] });
        var game = await AddAsync();

        await service.AutoMatchAsync(game);

        Assert.Equal(1, steam.Gets);
        Assert.Equal(0, igdb.Gets);
        Assert.Equal("Steam text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task With_several_on_each_one_is_asked_and_fields_are_merged()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync();

        Assert.True(await service.AutoMatchAsync(game));

        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("IGDB text", saved.Description);
        Assert.Equal("/art/steam-cover", saved.CoverPath);
        Assert.Equal("igdb", saved.SourceOf(Game.Fields.Description));
        Assert.Equal("steam", saved.SourceOf(Game.Fields.Cover));
    }

    [Fact]
    public async Task One_blocked_source_does_not_stop_the_others()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover", fail: true);
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync();

        Assert.True(await service.AutoMatchAsync(game));

        Assert.Equal("IGDB text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task A_single_blocked_source_reports_its_error()
    {
        var (service, _, _) = Build(new Source("steam", "Hades", "x", "y", fail: true));
        var game = await AddAsync();

        await Assert.ThrowsAsync<MetadataException>(() => service.AutoMatchAsync(game));
    }

    [Fact]
    public async Task Pinning_a_field_switches_it_to_that_source_without_asking_again()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, art) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync();
        await service.AutoMatchAsync(game);
        var gets = steam.Gets + igdb.Gets;

        await service.PinAsync(game.Id, Game.Fields.Description, "steam");
        await service.PinAsync(game.Id, Game.Fields.Cover, "igdb");

        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("Steam text", saved.Description);
        Assert.Equal("/art/igdb-cover", saved.CoverPath);
        Assert.Equal(gets, steam.Gets + igdb.Gets);
        Assert.Contains("igdb-cover", art.Urls);
    }

    [Fact]
    public async Task Pinning_replaces_a_hand_edit_and_reset_goes_back_to_automatic()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync();
        await service.AutoMatchAsync(game);
        game = (await _repo.GetAsync(game.Id))!;
        game.Description = "mine";
        game.MarkOverridden(Game.Fields.Description);
        await _repo.UpdateAsync(game);

        await service.PinAsync(game.Id, Game.Fields.Description, "steam");
        Assert.Equal("Steam text", (await _repo.GetAsync(game.Id))!.Description);

        await service.ResetFieldAsync(game.Id, Game.Fields.Description);
        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("IGDB text", saved.Description);
        Assert.Null(saved.PinnedSource(Game.Fields.Description));
    }

    [Fact]
    public async Task Information_lists_each_sources_answer()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync();
        await service.AutoMatchAsync(game);

        var info = (await service.GetInformationAsync(game.Id))!;

        var description = info.Fields.Single(f => f.Field == Game.Fields.Description);
        Assert.Equal(2, description.Values.Count);
        Assert.Equal("igdb", description.CurrentSourceId);
        Assert.Equal(2, info.Artwork.Single(a => a.Field == Game.Fields.Cover).Options.Count);
    }

    [Fact]
    public async Task A_match_can_be_chosen_from_any_switched_on_source()
    {
        var steam = new Source("steam", "Hades II", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades II", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });
        var game = await AddAsync("Hades");

        await service.ApplyAsync(game, "igdb-9", providerId: "igdb");

        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("igdb-9", saved.MetadataExternalId);
        Assert.Equal(["igdb", "steam"], service.ActiveSources.Select(s => s.Id).Order());
    }

    [Fact]
    public async Task A_match_from_a_switched_off_source_applies_without_switching_it_on()
    {
        var steam = new Source("steam", "Hades II", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades II", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam"] });
        var game = await AddAsync("Hades");

        Assert.Contains(service.MatchSources, s => s.Id == "igdb" && s.Name.Contains("not switched on"));

        await service.ApplyAsync(game, "igdb-9", providerId: "igdb");

        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("IGDB text", saved.Description);
        Assert.Equal(["steam"], catalog.Preferences.EnabledSources);

        // A later fetch from the switched-on sources keeps the details chosen from the other source.
        await service.AutoMatchAsync(saved);
        Assert.Equal("IGDB text", (await _repo.GetAsync(game.Id))!.Description);

        await service.ResetFieldAsync(game.Id, Game.Fields.Description);
        Assert.Equal("Steam text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task Undoing_a_fetch_keeps_playtime_favourite_and_status_changed_meanwhile()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var (service, _, _) = Build(steam);
        var game = await AddAsync("Hades");
        game.Description = "my old text";
        await _repo.UpdateAsync(game);

        await service.RefreshLibraryAsync(onlyUnmatched: false);

        var during = (await _repo.GetAsync(game.Id))!;
        during.TotalPlaytime = TimeSpan.FromHours(5);
        during.LaunchCount = 3;
        during.IsFavorite = true;
        during.Status = PlayStatus.Completed;
        await _repo.UpdateAsync(during);

        await service.UndoLastRunAsync();

        var back = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("my old text", back.Description);
        Assert.Equal(TimeSpan.FromHours(5), back.TotalPlaytime);
        Assert.Equal(3, back.LaunchCount);
        Assert.True(back.IsFavorite);
        Assert.Equal(PlayStatus.Completed, back.Status);
    }

    [Fact]
    public async Task A_fetch_does_not_overwrite_play_time_saved_while_it_was_running()
    {
        var game = await AddAsync("Hades");
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover", whileFetching: async () =>
        {
            // A session ends and the player marks a favourite while the sources are being asked.
            var current = (await _repo.GetAsync(game.Id))!;
            current.TotalPlaytime = TimeSpan.FromHours(2);
            current.LaunchCount = 4;
            current.IsFavorite = true;
            current.Status = PlayStatus.Completed;
            await _repo.UpdateAsync(current);
        });
        var (service, _, _) = Build(steam);

        await service.RefreshLibraryAsync(onlyUnmatched: false);

        var saved = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("Steam text", saved.Description);
        Assert.Equal(TimeSpan.FromHours(2), saved.TotalPlaytime);
        Assert.Equal(4, saved.LaunchCount);
        Assert.True(saved.IsFavorite);
        Assert.Equal(PlayStatus.Completed, saved.Status);
    }

    [Fact]
    public async Task A_run_that_changes_nothing_keeps_the_earlier_undo()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var (service, _, _) = Build(steam);
        var game = await AddAsync("Hades");
        game.Description = "my old text";
        await _repo.UpdateAsync(game);

        await service.RefreshLibraryAsync(onlyUnmatched: false);

        // The player takes over this game by hand, so the next run has nothing to look up.
        var edited = (await _repo.GetAsync(game.Id))!;
        edited.MetadataSource = MetadataSourceKind.Manual;
        await _repo.UpdateAsync(edited);

        var second = await service.RefreshLibraryAsync(onlyUnmatched: false);

        Assert.Equal(0, second.Matched);
        Assert.True(service.CanUndo);
        Assert.Equal(1, await service.UndoLastRunAsync());
    }

    [Fact]
    public void Reverting_keeps_a_detail_edited_after_the_fetch_and_missing_artwork()
    {
        var game = new Game { Name = "Hades", Description = "old", CoverPath = "old-cover.jpg", HeroPath = "old-hero.jpg" };
        var before = game.CaptureMetadata();
        game.Description = "fetched";
        game.CoverPath = "new-cover.jpg";
        game.HeroPath = "new-hero.jpg";
        var after = game.CaptureMetadata();

        game.Description = "edited by me";
        game.RevertMetadata(before, after, path => path == "old-cover.jpg");

        Assert.Equal("edited by me", game.Description);
        Assert.Equal("old-cover.jpg", game.CoverPath);
        Assert.Equal("new-hero.jpg", game.HeroPath);
    }

    [Fact]
    public async Task The_last_bulk_fetch_can_be_undone()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var (service, _, _) = Build(steam);
        var game = await AddAsync("Hades");
        game.Description = "my old text";
        await _repo.UpdateAsync(game);

        var result = await service.RefreshLibraryAsync(onlyUnmatched: false);

        Assert.Equal(1, result.Matched);
        Assert.True(service.CanUndo);
        Assert.Equal("Steam text", (await _repo.GetAsync(game.Id))!.Description);

        Assert.Equal(1, await service.UndoLastRunAsync());

        var back = (await _repo.GetAsync(game.Id))!;
        Assert.Equal("my old text", back.Description);
        Assert.Equal(MetadataSourceKind.None, back.MetadataSource);
        Assert.False(service.CanUndo);
    }

    [Fact]
    public async Task Cancelling_a_bulk_fetch_keeps_what_was_done_and_reports_it()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var (service, _, _) = Build(steam);
        await AddAsync("Hades");
        using var cancel = new CancellationTokenSource();
        await cancel.CancelAsync();

        var result = await service.RefreshLibraryAsync(onlyUnmatched: false, ct: cancel.Token);

        Assert.True(result.Cancelled);
        Assert.Equal(0, result.Matched);
    }

    [Fact]
    public async Task Automatic_mode_falls_back_to_the_next_source_when_the_first_cannot_be_reached()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover", fail: true);
        var gog = new Source("gog", "Hades", "GOG text", "gog-cover");
        var (service, catalog, _) = Build(steam, gog);
        var game = await AddAsync();

        Assert.True(catalog.IsAutomatic);
        Assert.True(await service.AutoMatchAsync(game));

        Assert.Equal("GOG text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task Automatic_mode_falls_back_when_the_first_source_does_not_know_the_game()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover", empty: true);
        var gog = new Source("gog", "Hades", "GOG text", "gog-cover");
        var (service, _, _) = Build(steam, gog);
        var game = await AddAsync();

        Assert.True(await service.AutoMatchAsync(game));

        Assert.Equal("GOG text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task Automatic_mode_does_not_ask_the_fallback_when_the_first_source_answers()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover");
        var gog = new Source("gog", "Hades", "GOG text", "gog-cover");
        var (service, _, _) = Build(steam, gog);
        var game = await AddAsync();

        await service.AutoMatchAsync(game);

        Assert.Equal(0, gog.Gets);
        Assert.Equal("Steam text", (await _repo.GetAsync(game.Id))!.Description);
    }

    [Fact]
    public async Task Chosen_sources_do_not_fall_back()
    {
        var steam = new Source("steam", "Hades", "Steam text", "steam-cover", empty: true);
        var gog = new Source("gog", "Hades", "GOG text", "gog-cover");
        var (service, catalog, _) = Build(steam, gog);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam"] });
        var game = await AddAsync();

        Assert.False(await service.AutoMatchAsync(game));
        Assert.Equal(0, gog.Gets);
    }

    [Fact]
    public async Task A_manual_match_asks_the_other_sources_about_the_chosen_game()
    {
        var steam = new Source("steam", "Hades II", "Steam text", "steam-cover");
        var igdb = new Source("igdb", "Hades II", "IGDB text", "igdb-cover");
        var (service, catalog, _) = Build(steam, igdb);
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["igdb", "steam"] });
        var game = await AddAsync("Hades");

        await service.ApplyAsync(game, "igdb-9");

        var info = (await service.GetInformationAsync(game.Id))!;
        Assert.All(info.Sources, s => Assert.True(s.Answered));
    }
}

public sealed class MetadataStorageTests : IDisposable
{
    private readonly TestDbFactory _db = new();

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task Snapshots_round_trip_and_are_replaced_per_source()
    {
        var game = new Game { Name = "Hades" };
        await new GameRepository(_db).AddAsync(game);
        var store = new MetadataSnapshotStore(_db);

        await store.SaveAsync(game.Id, "steam", "1145360", new GameMetadata
        {
            Source = MetadataSourceKind.SteamStore,
            ExternalId = "1145360",
            Name = "Hades",
            ReleaseDate = new DateOnly(2020, 9, 17),
            Genres = ["Action"],
            ScreenshotUrls = ["a", "b"],
        });
        await store.SaveAsync(game.Id, "steam", "1145360", new GameMetadata { Source = MetadataSourceKind.SteamStore, ExternalId = "1145360", Name = "Hades v2" });

        var answers = await store.ListAsync(game.Id);

        var one = Assert.Single(answers);
        Assert.Equal("Hades v2", one.Meta.Name);
        Assert.Equal("1145360", one.ExternalId);

        await store.DeleteAsync(game.Id, "steam");
        Assert.Empty(await store.ListAsync(game.Id));
    }

    [Fact]
    public void Preferences_are_saved_and_read_back()
    {
        var path = Path.Combine(Path.GetTempPath(), $"urar-prefs-{Guid.NewGuid():N}.json");
        try
        {
            new MetadataPreferencesStore(path).Save(new MetadataPreferences
            {
                EnabledSources = ["steam", "igdb"],
                Preset = MetadataPreferences.Custom,
                Preferred = new() { [Game.Fields.Cover] = "gog" },
            });

            var loaded = new MetadataPreferencesStore(path).Current;

            Assert.Equal(["steam", "igdb"], loaded.EnabledSources);
            Assert.Equal("gog", loaded.Preferred[Game.Fields.Cover]);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Pins_and_field_sources_are_saved_with_the_game()
    {
        var repo = new GameRepository(_db);
        var game = new Game { Name = "Hades" };
        game.PinField(Game.Fields.Cover, "igdb");
        game.SetFieldSources(new Dictionary<string, string> { [Game.Fields.Description] = "steam" });
        await repo.AddAsync(game);

        var loaded = (await repo.GetAsync(game.Id))!;

        Assert.Equal("igdb", loaded.PinnedSource(Game.Fields.Cover));
        Assert.Equal("steam", loaded.SourceOf(Game.Fields.Description));
    }
}

public sealed class EnabledSourcesTests
{
    private sealed class NoSettings : IMetadataSettings
    {
        public string? DefaultProviderId { get; set; }
    }

    private sealed class Fake(string id, bool needsKey, bool configured) : IMetadataProvider
    {
        public string Name => id;
        public string Id => id;
        public bool NeedsKey => needsKey;
        public bool IsConfigured => configured;
        public Task<string?> CheckConnectionAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
        public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<MetadataMatch>>([]);
        public Task<GameMetadata?> GetAsync(string externalId, CancellationToken ct = default) => Task.FromResult<GameMetadata?>(null);
    }

    [Fact]
    public void Automatic_order_is_steam_then_gog()
    {
        var catalog = new MetadataProviderCatalog([new Fake("gog", false, true), new Fake("steam", false, true)], new NoSettings());

        Assert.Equal(["steam", "gog"], catalog.AutomaticChain.Select(p => p.Id));
        Assert.Equal(["gog"], catalog.Fallbacks.Select(p => p.Id));
    }

    [Fact]
    public void A_saved_key_puts_that_source_first_then_steam_then_gog()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("gog", false, true), new Fake("igdb", true, true)], new NoSettings());

        Assert.Equal(["igdb", "steam", "gog"], catalog.AutomaticChain.Select(p => p.Id));
    }

    [Fact]
    public void A_default_chosen_in_settings_goes_first_even_with_a_key()
    {
        var catalog = new MetadataProviderCatalog(
            [new Fake("steam", false, true), new Fake("gog", false, true), new Fake("igdb", true, true)],
            new NoSettings { DefaultProviderId = "gog" });

        Assert.Equal(["gog", "steam", "igdb"], catalog.AutomaticChain.Select(p => p.Id));
    }

    [Fact]
    public void Chosen_sources_turn_the_fallback_off()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("gog", false, true)], new NoSettings());
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam"] });

        Assert.False(catalog.IsAutomatic);
        Assert.Empty(catalog.Fallbacks);
    }

    [Fact]
    public void With_no_choice_only_the_default_source_is_asked()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("igdb", true, true)], new NoSettings());

        Assert.Equal(["igdb"], catalog.Enabled.Select(p => p.Id));
    }

    [Fact]
    public void Switched_on_sources_are_asked_but_a_key_source_without_a_key_is_skipped()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true), new Fake("igdb", true, false)], new NoSettings());
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = ["steam", "igdb"] });

        Assert.Equal(["steam"], catalog.Enabled.Select(p => p.Id));
    }

    [Fact]
    public void Switching_everything_off_still_leaves_one_source()
    {
        var catalog = new MetadataProviderCatalog([new Fake("steam", false, true)], new NoSettings());
        catalog.SavePreferences(new MetadataPreferences { EnabledSources = [] });

        Assert.Single(catalog.Enabled);
    }
}
