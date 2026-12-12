using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Urar.Application.Discover;

namespace Urar.Data.Discover;

/// <summary>
/// Wikidata's public query service. No key, no account. It knows which games share a series, developer or
/// publisher, how well known each is, and the store ids that lead to Steam and GOG.
/// </summary>
public sealed class WikidataClient(HttpClient http) : IWikidataClient
{
    private const string Endpoint = "https://query.wikidata.org/sparql";
    private const int BatchSize = 40;
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(700);

    public async Task<IReadOnlyList<WikidataHit>> RelativesAsync(IReadOnlyList<DiscoverSeed> seeds, CancellationToken ct = default)
    {
        var hits = new List<WikidataHit>();
        var ids = seeds.Where(s => s.SteamAppId is not null).Select(s => s.SteamAppId!).Distinct().ToList();
        var names = seeds.Where(s => s.SteamAppId is null).Select(s => s.Name).Distinct().ToList();

        foreach (var batch in ids.Chunk(BatchSize))
        {
            hits.AddRange(ParseHits(await QueryAsync(BuildRelativesQuery(batch, byName: false), ct), "genre"));
            await Task.Delay(Pause, ct);
        }

        foreach (var batch in names.Chunk(BatchSize))
        {
            hits.AddRange(ParseHits(await QueryAsync(BuildRelativesQuery(batch, byName: true), ct), "genre"));
            await Task.Delay(Pause, ct);
        }

        return hits;
    }

    public async Task<IReadOnlyList<WikidataHit>> PopularInGenresAsync(IReadOnlyList<string> genres, CancellationToken ct = default)
    {
        var hits = new List<WikidataHit>();
        foreach (var genre in genres)
        {
            var labels = DiscoverGenres.WikidataLabels(genre);
            if (labels.Count == 0)
            {
                continue;
            }

            hits.AddRange(ParseHits(await QueryAsync(BuildGenreQuery(labels), ct), "genre", genre));
            await Task.Delay(Pause, ct);
        }

        return hits;
    }

    public async Task<IReadOnlyList<WikidataFacts>> FactsAsync(IReadOnlyList<string> qids, CancellationToken ct = default)
    {
        var facts = new List<WikidataFacts>();
        foreach (var batch in qids.Chunk(100))
        {
            facts.AddRange(ParseFacts(await QueryAsync(BuildFactsQuery(batch), ct)));
            await Task.Delay(Pause, ct);
        }

        return facts;
    }

    // ---- queries (public so the exact text can be tested) ----

    public static string BuildRelativesQuery(IEnumerable<string> seeds, bool byName)
    {
        var find = byName
            ? $"VALUES ?sname {{ {string.Join(" ", seeds.Select(n => Literal(n) + "@en"))} }} ?seed rdfs:label ?sname . ?seed wdt:P31 wd:Q7889 ."
            : $"VALUES ?sid {{ {string.Join(" ", seeds.Select(Literal))} }} ?seed wdt:P1733 ?sid .";

        return $$"""
            SELECT ?game ?gameLabel ?steam ?gog ?epic ?links ?rel ?seed ?seedLabel WHERE {
              {{find}}
              { ?seed wdt:P179 ?x . ?game wdt:P179 ?x . BIND("series" AS ?rel) }
              UNION { ?seed wdt:P178 ?x . ?game wdt:P178 ?x . BIND("developer" AS ?rel) }
              UNION { ?seed wdt:P123 ?x . ?game wdt:P123 ?x . BIND("publisher" AS ?rel) }
              FILTER(?game != ?seed)
              ?game wdt:P31 wd:Q7889 ; wikibase:sitelinks ?links .
              FILTER(?links >= 8)
              OPTIONAL { ?game wdt:P1733 ?steam }
              OPTIONAL { ?game wdt:P2725 ?gog }
              OPTIONAL { ?game wdt:P6278 ?epic }
              FILTER(BOUND(?steam) || BOUND(?gog) || BOUND(?epic))
              SERVICE wikibase:label { bd:serviceParam wikibase:language "en". }
            } LIMIT 2000
            """;
    }

    public static string BuildGenreQuery(IEnumerable<string> labels) => $$"""
        SELECT ?game ?gameLabel ?steam ?gog ?epic ?links WHERE {
          VALUES ?gl { {{string.Join(" ", labels.Select(l => Literal(l) + "@en"))}} }
          ?g rdfs:label ?gl .
          ?game wdt:P136 ?g ; wdt:P31 wd:Q7889 ; wikibase:sitelinks ?links .
          OPTIONAL { ?game wdt:P1733 ?steam }
          OPTIONAL { ?game wdt:P2725 ?gog }
              OPTIONAL { ?game wdt:P6278 ?epic }
          FILTER(BOUND(?steam) || BOUND(?gog) || BOUND(?epic))
          SERVICE wikibase:label { bd:serviceParam wikibase:language "en". }
        } ORDER BY DESC(?links) LIMIT 60
        """;

    public static string BuildFactsQuery(IEnumerable<string> qids) => $$"""
        SELECT ?game
          (GROUP_CONCAT(DISTINCT ?gl; separator="|") AS ?genres)
          (SAMPLE(?dl) AS ?dev) (SAMPLE(?pl) AS ?pub) (SAMPLE(?sl) AS ?series) (MIN(YEAR(?d)) AS ?year) WHERE {
          VALUES ?game { {{string.Join(" ", qids.Select(q => "wd:" + q))}} }
          OPTIONAL { ?game wdt:P136 ?g . ?g rdfs:label ?gl . FILTER(LANG(?gl) = "en") }
          OPTIONAL { ?game wdt:P178 ?dv . ?dv rdfs:label ?dl . FILTER(LANG(?dl) = "en") }
          OPTIONAL { ?game wdt:P123 ?pv . ?pv rdfs:label ?pl . FILTER(LANG(?pl) = "en") }
          OPTIONAL { ?game wdt:P179 ?sv . ?sv rdfs:label ?sl . FILTER(LANG(?sl) = "en") }
          OPTIONAL { ?game wdt:P577 ?d }
        } GROUP BY ?game
        """;

    private static string Literal(string text) => "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\"";

    // ---- answers ----

    /// <summary>
    /// Rows of games. When a row carries ?rel and ?seed it says which seed game it is related to; otherwise the
    /// default relation (and reason) given here is used.
    /// </summary>
    public static IReadOnlyList<WikidataHit> ParseHits(string json, string defaultRelation, string? defaultBecause = null)
    {
        var hits = new List<WikidataHit>();
        using var doc = JsonDocument.Parse(json);
        foreach (var row in Rows(doc))
        {
            var qid = QId(Value(row, "game"));
            var name = Value(row, "gameLabel");
            if (qid is null || string.IsNullOrWhiteSpace(name) || name == qid)
            {
                continue;
            }

            var links = int.TryParse(Value(row, "links"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) ? l : 0;
            var relation = Value(row, "rel") ?? defaultRelation;
            var because = Value(row, "seedLabel") ?? defaultBecause;
            hits.Add(new WikidataHit(qid, name, Value(row, "steam"), Value(row, "gog"), links, relation, because, QId(Value(row, "seed")), Value(row, "epic")));
        }

        return hits;
    }

    public static IReadOnlyList<WikidataFacts> ParseFacts(string json)
    {
        var facts = new List<WikidataFacts>();
        using var doc = JsonDocument.Parse(json);
        foreach (var row in Rows(doc))
        {
            var qid = QId(Value(row, "game"));
            if (qid is null)
            {
                continue;
            }

            var genres = (Value(row, "genres") ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            int? year = int.TryParse(Value(row, "year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) && y > 1950 ? y : null;
            facts.Add(new WikidataFacts(qid, genres, Value(row, "dev"), Value(row, "pub"), Value(row, "series"), year));
        }

        return facts;
    }

    private static IEnumerable<JsonElement> Rows(JsonDocument doc) =>
        doc.RootElement.TryGetProperty("results", out var results) && results.TryGetProperty("bindings", out var rows) && rows.ValueKind == JsonValueKind.Array
            ? rows.EnumerateArray().ToList()
            : [];

    private static string? Value(JsonElement row, string name) =>
        row.TryGetProperty(name, out var cell) && cell.TryGetProperty("value", out var v) ? v.GetString() : null;

    private static string? QId(string? uri)
    {
        if (uri is null)
        {
            return null;
        }

        var id = uri[(uri.LastIndexOf('/') + 1)..];
        return id.Length > 1 && id[0] == 'Q' && id[1..].All(char.IsAsciiDigit) ? id : null;
    }

    private async Task<string> QueryAsync(string sparql, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Endpoint}?format=json&query={Uri.EscapeDataString(sparql)}");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/sparql-results+json"));
            request.Headers.UserAgent.ParseAdd("URAR/0.1 (https://github.com/BUG-INCLUDED/urar; open-source game library)");
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                throw new DiscoverException("Wikidata asked us to slow down. Try again in a few minutes.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new DiscoverException($"Wikidata could not answer ({(int)response.StatusCode}). Try again later.");
            }

            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (HttpRequestException)
        {
            throw new DiscoverException("Could not reach Wikidata. Check your connection.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new DiscoverException("Wikidata took too long to answer.");
        }
    }
}
