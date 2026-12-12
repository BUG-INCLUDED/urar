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
    IDiscoverImages images)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private const int SeedsWithId = 40;
    private const int SeedsByName = 20;
    private const int RelativesKept = 400;
    private const int Recommendations = 80;
    private const int Enriched = Recommendations;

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

    public async Task<DiscoverResult> BuildAsync(IProgress<string>? progress = null, CancellationToken ct = default)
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

        var seeds = BuildSeeds(library, ownedSteam.Values);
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

        var (kept, leftOut) = LeaveOutOwned(hits, library, ownedSteam.Keys);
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

        var ranked = DiscoverRanker.Rank(kept, facts, weights, Recommendations);
        for (var i = 0; i < Math.Min(Enriched, ranked.Count); i++)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report($"Getting pictures and prices… {i + 1} of {Math.Min(Enriched, ranked.Count)}");
            ranked[i] = await EnrichAsync(ranked[i], ct);
        }

        return Finish(new DiscoverResult
        {
            GeneratedAtUtc = DateTime.UtcNow,
            SeedCount = seeds.Count,
            LeftOutOwned = leftOut,
            Note = notes.Count > 0 ? string.Join(" ", notes) : null,
            Items = ranked,
        });
    }

    private DiscoverResult Finish(DiscoverResult result)
    {
        store.Save(result);
        return result;
    }

    private async Task<DiscoverItem> EnrichAsync(DiscoverItem item, CancellationToken ct)
    {
        try
        {
            // A link exists only for a store that really has the game, found by its exact name.
            var steamId = item.SteamAppId ?? await links.FindSteamAppIdAsync(item.Name, ct);
            var gogSlug = item.GogSlug ?? await links.FindGogSlugAsync(item.Name, ct);
            item = item with { SteamAppId = steamId, GogSlug = gogSlug };

            if (steamId is null || await cards.GetAsync(steamId, ct) is not { } card)
            {
                return item;
            }

            var file = card.ImageUrl is { Length: > 0 } url ? await images.DownloadAsync(item.Key, url, ct) : null;
            return item with { Description = card.Description, Price = card.Price, ImageFile = file };
        }
        catch (DiscoverException)
        {
            return item;
        }
    }

    /// <summary>Played games, most played first. Steam's playtime counts for games the library has no hours for.</summary>
    public static List<DiscoverSeed> BuildSeeds(IReadOnlyList<Game> library, IEnumerable<SteamOwnedGame> owned)
    {
        var byKey = new Dictionary<string, DiscoverSeed>();
        void Add(string key, DiscoverSeed seed)
        {
            if (!byKey.TryGetValue(key, out var existing) || seed.Hours > existing.Hours)
            {
                byKey[key] = seed with { SteamAppId = seed.SteamAppId ?? existing?.SteamAppId };
            }
        }

        foreach (var g in library)
        {
            var id = SteamSync.AppIdOf(g);
            Add(id is not null ? "steam:" + id : "name:" + MetadataMatcher.Normalize(g.Name), new DiscoverSeed(g.Name, id, g.TotalPlaytime.TotalHours));
        }

        foreach (var o in owned)
        {
            Add("steam:" + o.AppId, new DiscoverSeed(o.Name, o.AppId, o.Playtime.TotalHours));
        }

        var played = byKey.Values.Where(s => s.Hours > 0).OrderByDescending(s => s.Hours).ToList();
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

    /// <summary>Drops what the user already has: by Steam id, by GOG name, or by name.</summary>
    public (List<WikidataHit> Kept, int LeftOut) LeaveOutOwned(IEnumerable<WikidataHit> hits, IReadOnlyList<Game> library, IEnumerable<string> ownedSteamIds)
    {
        var names = library.Select(g => MetadataMatcher.Normalize(g.Name)).Where(n => n.Length > 0).ToHashSet();
        var steamIds = library.Select(SteamSync.AppIdOf).Where(i => i is not null).Select(i => i!).Concat(ownedSteamIds).ToHashSet();

        var kept = new List<WikidataHit>();
        var gone = new HashSet<string>();
        foreach (var h in hits)
        {
            var owned = (h.SteamAppId is not null && steamIds.Contains(h.SteamAppId)) || names.Contains(MetadataMatcher.Normalize(h.Name));
            if (owned)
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
