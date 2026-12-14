using Urar.Application.Games;
using Urar.Application.Metadata;
using Urar.Application.Steam;
using Urar.Domain.Games;

namespace Urar.Application.Discover;

/// <summary>
/// Finds games the user does not own that fit what they play. Runs in the background and is remembered, because
/// it asks several public sources. Steam adds the owned list (so owned games are left out) and your Steam playtime.
/// </summary>
public sealed class DiscoverService(
    IGameRepository games,
    ISteamWebApi steam,
    ISteamAccountStore account,
    IWikidataClient wikidata,
    ISteamStoreCards cards,
    IStoreLinks links,
    IDiscoverStore store,
    IDiscoverImages images,
    ISteamCatalog? catalog = null)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private const int SeedsWithId = 40;
    private const int SeedsByName = 20;
    private const int RelativesKept = 400;
    private const int Recommendations = 80;
    private const int Pool = 120;
    private const int Enriched = Pool;

    private readonly HashSet<string> _dismissed = store.LoadDismissed();

    public DiscoverResult? Cached => store.Load();

    public bool IsStale(DiscoverResult? result) => result is null || DateTime.UtcNow - result.GeneratedAtUtc > MaxAge;

    public IReadOnlyList<DiscoverItem> Visible(DiscoverResult result) => result.Items.Where(i => !_dismissed.Contains(i.Key)).ToList();

    public void Dismiss(string key)
    {
        if (_dismissed.Add(key))
        {
            store.SaveDismissed(_dismissed);
        }
    }

    /// <param name="early">Called once the list is ranked, before pictures and prices arrive, so the page can show it at once.</param>
    public async Task<DiscoverResult> BuildAsync(IProgress<string>? progress = null, CancellationToken ct = default, Action<DiscoverResult>? early = null)
    {
        progress?.Report("Reading your library…");
        var library = await games.ListAsync(new GameQuery(IncludeAll: true), ct);

        var ownedSteam = new Dictionary<string, SteamOwnedGame>();
        var data = account.Load();
        if (data.IsConnected)
        {
            progress?.Report("Reading what you own on Steam…");
            try
            {
                foreach (var o in await steam.GetOwnedGamesAsync(data.ApiKey!, data.SteamId!, ct))
                {
                    ownedSteam.TryAdd(o.AppId, o);
                }
            }
            catch (SteamApiException)
            {
                // Without the owned list the library alone decides what is left out.
            }
        }

        var seeds = BuildSeeds(library);
        var weights = LibraryGenreWeights(library);
        var notes = new List<string>();

        progress?.Report($"Looking for games like your {seeds.Count} most played…");
        var hits = new List<WikidataHit>();
        try
        {
            var relatives = await wikidata.RelativesAsync(seeds, ct);
            hits.AddRange(relatives.OrderByDescending(h => h.Links).Take(RelativesKept));

            var seedQs = relatives.Select(h => h.SeedQId).Where(q => q is not null).Select(q => q!).Distinct().Take(100).ToList();
            if (seedQs.Count > 0)
            {
                foreach (var f in await wikidata.FactsAsync(seedQs, ct))
                {
                    foreach (var g in DiscoverGenres.Map(f.Genres))
                    {
                        weights[g] = weights.GetValueOrDefault(g) + 1;
                    }
                }
            }
        }
        catch (DiscoverException ex)
        {
            notes.Add(ex.Message);
        }

        progress?.Report("Looking at the best-known games in your genres…");
        try
        {
            var topGenres = weights.OrderByDescending(w => w.Value).Take(4).Select(w => w.Key).ToList();
            if (topGenres.Count > 0)
            {
                hits.AddRange(await wikidata.PopularInGenresAsync(topGenres, ct));
            }
        }
        catch (DiscoverException ex)
        {
            notes.Add(ex.Message);
        }

        var ownedKeys = library.Select(g => g.Name).Concat(ownedSteam.Values.Select(o => o.Name))
            .Select(Metadata.MetadataMatcher.BaseKey).Where(k => k.Length > 0).ToHashSet();
        var (kept, leftOut) = LeaveOutOwned(hits, library, ownedSteam.Values);
        if (kept.Count == 0)
        {
            return Finish(new DiscoverResult
            {
                GeneratedAtUtc = DateTime.UtcNow,
                SeedCount = seeds.Count,
                LeftOutOwned = leftOut,
                Note = notes.Count > 0 ? string.Join(" ", notes) : "Nothing found yet. Play a few games, or try again later.",
            });
        }

        progress?.Report("Learning about the candidates…");
        var facts = new Dictionary<string, WikidataFacts>();
        try
        {
            foreach (var f in await wikidata.FactsAsync(kept.Select(h => h.QId).Distinct().ToList(), ct))
            {
                facts[f.QId] = f;
            }
        }
        catch (DiscoverException ex)
        {
            notes.Add(ex.Message);
        }

        var ranked = DiscoverRanker.Rank(kept, facts, weights, Pool);
        early?.Invoke(new DiscoverResult { GeneratedAtUtc = DateTime.UtcNow, SeedCount = seeds.Count, LeftOutOwned = leftOut, Items = ranked.ToList() });

        // Six at a time: several times faster than one by one, and still gentle on the stores.
        var count = Math.Min(Enriched, ranked.Count);
        var done = 0;
        using var gate = new SemaphoreSlim(6);
        await Task.WhenAll(Enumerable.Range(0, count).Select(async i =>
        {
            await gate.WaitAsync(ct);
            try
            {
                ranked[i] = await EnrichAsync(ranked[i], ownedKeys, ct);
            }
            finally
            {
                gate.Release();
                progress?.Report($"Getting pictures and prices… {Interlocked.Increment(ref done)} of {count}");
            }
        }));

        // Steam's own genres are known now, so the final list can be mixed: your best matches and some that branch out.
        var topGenre = weights.Count > 0 ? weights.OrderByDescending(w => w.Value).First().Key : null;
        var mixed = StoreRules.Mix(ranked, topGenre, Recommendations);

        return Finish(new DiscoverResult
        {
            GeneratedAtUtc = DateTime.UtcNow,
            SeedCount = seeds.Count,
            LeftOutOwned = leftOut,
            Note = notes.Count > 0 ? string.Join(" ", notes) : null,
            Stats = LinkStats(mixed),
            Items = mixed,
        });
    }

    /// <summary>"Steam links 61 of 80 · GOG 22 · Epic 9", so a store that stops answering is easy to see.</summary>
    public static string LinkStats(IReadOnlyList<DiscoverItem> items) =>
        $"Links: Steam {items.Count(i => i.SteamAppId is not null)} of {items.Count} · GOG {items.Count(i => DiscoverLinks.GogSlug(i.GogSlug) is not null)} · Epic {items.Count(i => i.EpicSlug is { Length: > 0 })}";

    private DiscoverResult Finish(DiscoverResult result)
    {
        store.Save(result);
        return result;
    }

    private async Task<DiscoverItem> EnrichAsync(DiscoverItem item, ISet<string> ownedKeys, CancellationToken ct)
    {
        try
        {
            // A link exists only for a store that really has the game, found by its exact name.
            // The shared Steam list is asked first and picks the latest edition; the store search is the fallback.
            // What worked before stays first: the id Wikidata gave, then the exact name on Steam's store search.
            // The shared list only adds to that: a missing id, or a later edition of the same game.
            string? edition = null;
            var steamId = item.SteamAppId ?? await links.FindSteamAppIdAsync(item.Name, ct);
            if (catalog is not null)
            {
                try
                {
                    var pick = StoreRules.PickLatest(item.Name, await catalog.FindAsync(item.Name, ct));
                    if (pick is not null && (steamId is null || (pick.Id != steamId && StoreRules.EditionRank(pick.Name) > 0)))
                    {
                        steamId = pick.Id;
                        edition = string.Equals(pick.Name, item.Name, StringComparison.OrdinalIgnoreCase) ? null : pick.Name;
                    }
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or HttpRequestException)
                {
                    // The list is an extra. Without it the store search above already answered.
                }
            }
            var gogSlug = DiscoverLinks.GogSlug(item.GogSlug) ?? await links.FindGogSlugAsync(item.Name, ct);
            var epicSlug = item.EpicSlug ?? await links.FindEpicSlugAsync(item.Name, ct);
            item = item with { SteamAppId = steamId, GogSlug = gogSlug, EpicSlug = epicSlug, EditionName = edition };
            var (kind, baseGame) = StoreRules.Classify(item.Name, null, null, ownedKeys);
            item = item with { Kind = kind, BaseGame = baseGame };

            if (steamId is null)
            {
                return item;
            }

            // The wide store image fills the card; the tall cover is the fallback when there is no store page.
            if (await cards.GetAsync(steamId, ct) is not { } card)
            {
                var tall = await images.DownloadAsync(item.Key + "p", DiscoverLinks.SteamCover(steamId), ct);
                return item with { ImageFile = tall, Portrait = tall is not null, SteamAvailability = StoreAvailability.Unknown };
            }

            (kind, baseGame) = StoreRules.Classify(item.Name, card.Type, card.FullGameName, ownedKeys);
            if (edition is null && card.Name is { Length: > 0 } cardName && StoreRules.Confidence(item.Name, cardName) >= StoreRules.Accepted
                && !string.Equals(cardName, item.Name, StringComparison.OrdinalIgnoreCase))
            {
                edition = cardName;
            }

            string? file = null;
            var portrait = false;
            if (card.ImageUrl is { Length: > 0 } url)
            {
                file = await images.DownloadAsync(item.Key, url, ct);
            }

            if (file is null)
            {
                file = await images.DownloadAsync(item.Key + "p", DiscoverLinks.SteamCover(steamId), ct);
                portrait = file is not null;
            }

            // For a game Steam sells, Steam's page is the truth about who made it, when it came out on PC and what it is.
            var steamGenres = card.Genres is { Count: > 0 } g ? DiscoverGenres.Map(g).ToList() : null;
            return item with
            {
                Kind = kind,
                BaseGame = baseGame,
                EditionName = edition,
                SteamAvailability = StoreRules.Availability(card),
                Description = card.Description,
                Price = card.Price,
                PriceCents = card.PriceCents,
                Developer = card.Developers?.FirstOrDefault() ?? item.Developer,
                Publisher = card.Publishers?.FirstOrDefault() ?? item.Publisher,
                Genres = steamGenres is { Count: > 0 } ? steamGenres : item.Genres,
                ReleaseDate = card.Released ?? item.ReleaseDate,
                Year = card.Released?.Year ?? item.Year,
                ImageFile = file,
                Portrait = portrait,
            };
        }
        catch (DiscoverException)
        {
            return item;
        }
    }

    /// <summary>
    /// Games the user plays, most played first, from time URAR itself recorded. Steam is not asked for hours.
    /// With nothing played yet, the library itself stands in so a new user still gets suggestions.
    /// </summary>
    public static List<DiscoverSeed> BuildSeeds(IReadOnlyList<Game> library)
    {
        var all = library
            .Select(g => new DiscoverSeed(g.Name, SteamSync.AppIdOf(g), g.TotalPlaytime.TotalHours))
            .GroupBy(s => s.SteamAppId is not null ? "steam:" + s.SteamAppId : "name:" + MetadataMatcher.Normalize(s.Name))
            .Select(g => g.OrderByDescending(s => s.Hours).First())
            .ToList();

        var played = all.Where(s => s.Hours > 0).OrderByDescending(s => s.Hours).ToList();
        if (played.Count == 0)
        {
            return all.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Take(SeedsWithId).Select(s => s with { Hours = 1 }).ToList();
        }

        var withId = played.Where(s => s.SteamAppId is not null).Take(SeedsWithId);
        var byName = played.Where(s => s.SteamAppId is null).Take(SeedsByName);
        return withId.Concat(byName).ToList();
    }

    /// <summary>How much of what the user plays is each of our genres. Played hours count, but a lot less than linearly.</summary>
    public static Dictionary<string, double> LibraryGenreWeights(IReadOnlyList<Game> library)
    {
        var weights = new Dictionary<string, double>();
        foreach (var g in library)
        {
            var w = Math.Sqrt(g.TotalPlaytime.TotalHours) + 0.5;
            foreach (var genre in DiscoverGenres.Map(g.Genres))
            {
                weights[genre] = weights.GetValueOrDefault(genre) + w;
            }
        }

        return weights;
    }

    /// <summary>Drops what the user already has: by Steam id, or by name with edition words ignored ("Redux" is the same game).</summary>
    public (List<WikidataHit> Kept, int LeftOut) LeaveOutOwned(IEnumerable<WikidataHit> hits, IReadOnlyList<Game> library, IEnumerable<SteamOwnedGame> ownedSteam)
    {
        var owned = ownedSteam.ToList();
        var names = library.Select(g => g.Name).Concat(owned.Select(o => o.Name))
            .Select(MetadataMatcher.BaseKey).Where(n => n.Length > 0).ToHashSet();
        var steamIds = library.Select(SteamSync.AppIdOf).Where(i => i is not null).Select(i => i!).Concat(owned.Select(o => o.AppId)).ToHashSet();

        var kept = new List<WikidataHit>();
        var gone = new HashSet<string>();
        foreach (var h in hits)
        {
            var has = (h.SteamAppId is not null && steamIds.Contains(h.SteamAppId)) || names.Contains(MetadataMatcher.BaseKey(h.Name));
            if (has)
            {
                gone.Add(h.QId);
            }
            else if (!_dismissed.Contains(h.QId))
            {
                kept.Add(h);
            }
        }

        return (kept, gone.Count);
    }
}
