using System.Text.Json;
using System.Text.RegularExpressions;
using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Application.Metadata;

public sealed record UnmatchedGame(Guid Id, string Name, string? Folder);

public sealed record MetadataRunResult(
    int Matched,
    int Unmatched,
    string? Error,
    IReadOnlyList<string>? UnmatchedNames = null,
    IReadOnlyList<UnmatchedGame>? UnmatchedGames = null,
    bool Cancelled = false);

public sealed record SourceValue(string SourceId, string SourceName, string Text);

public sealed record FieldInformation(
    string Field,
    string Label,
    string? CurrentSourceId,
    string? PinnedSourceId,
    bool Locked,
    IReadOnlyList<SourceValue> Values);

public sealed record ArtworkOption(string SourceId, string SourceName, IReadOnlyList<string> Urls);

public sealed record ArtworkGroup(string Field, string Label, string? CurrentSourceId, string? PinnedSourceId, bool Locked, IReadOnlyList<ArtworkOption> Options);

public sealed record SourceStatus(string Id, string Name, bool Enabled, bool Answered);

public sealed record GameInformation(
    Guid GameId,
    string GameName,
    IReadOnlyList<SourceStatus> Sources,
    IReadOnlyList<FieldInformation> Fields,
    IReadOnlyList<ArtworkGroup> Artwork);

/// <summary>
/// Finds a game at every source the user switched on, keeps what each one said, and merges the answers
/// field by field. A game is identified first; where its information comes from is decided after.
/// </summary>
public sealed partial class MetadataService(
    MetadataProviderCatalog catalog,
    IArtworkStore artwork,
    IGameRepository games,
    IMetadataSnapshotStore snapshots)
{
    private const int MaxScreenshots = 5;

    /// <summary>One source only, with nothing remembered between calls. For tests and simple uses.</summary>
    public MetadataService(IMetadataProvider provider, IArtworkStore artwork, IGameRepository games)
        : this(new MetadataProviderCatalog([provider], new NoMetadataSettings()), artwork, games, new InMemoryMetadataSnapshotStore())
    {
    }

    private sealed class NoMetadataSettings : IMetadataSettings
    {
        public string? DefaultProviderId { get; set; }
    }

    public bool IsConfigured => catalog.Enabled.Any(p => p.IsConfigured);

    /// <summary>Searches the main source by name, for matching a game by hand.</summary>
    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
        catalog.Primary.SearchAsync(query, ct);

    /// <summary>The sources that are switched on and ready, as (id, name), the main one first.</summary>
    public IReadOnlyList<(string Id, string Name)> ActiveSources =>
        catalog.Enabled.OrderByDescending(p => p.Id == catalog.Primary.Id).Select(p => (p.Id, p.Name)).ToList();

    /// <summary>
    /// Every source that is ready to use, for matching a game by hand: the switched-on ones first, then the others,
    /// marked as off. Offering a source here does not switch it on.
    /// </summary>
    public IReadOnlyList<(string Id, string Name)> MatchSources
    {
        get
        {
            var on = ActiveSources;
            var off = catalog.All
                .Where(p => (!p.NeedsKey || p.IsConfigured) && !catalog.IsEnabled(p.Id))
                .Select(p => (p.Id, $"{p.Name} (not switched on)"));
            return [.. on, .. off];
        }
    }

    /// <summary>Searches one chosen source by name.</summary>
    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, string providerId, CancellationToken ct = default) =>
        (catalog.Find(providerId) ?? catalog.Primary).SearchAsync(query, ct);

    /// <summary>
    /// Asks every switched-on source about the game and merges the answers. Returns false when no source knew it.
    /// With one source, its error is passed on; with several, one source failing does not stop the others.
    /// </summary>
    public async Task<bool> AutoMatchAsync(Game game, CancellationToken ct = default)
    {
        var sources = catalog.Enabled;
        var fallbacks = catalog.Fallbacks;
        MetadataException? firstError = null;
        var any = false;
        foreach (var provider in sources)
        {
            try
            {
                if (await FetchFromAsync(game, provider, nameHint: null, reuseSaved: true, ct))
                {
                    any = true;
                }
            }
            catch (MetadataException ex) when (sources.Count > 1 || fallbacks.Count > 0)
            {
                firstError ??= ex;
            }
        }

        // Automatic mode: if the first source did not know the game or was blocked, try the next ones in order.
        if (!any)
        {
            foreach (var next in fallbacks)
            {
                try
                {
                    if (await FetchFromAsync(game, next, nameHint: null, reuseSaved: true, ct))
                    {
                        any = true;
                        break;
                    }
                }
                catch (MetadataException ex)
                {
                    firstError ??= ex;
                }
            }
        }

        if (!any)
        {
            if (firstError is not null)
            {
                throw firstError;
            }

            return false;
        }

        await MergeAsync(game, replaceEdits: false, fresh: true, forceFields: null, ct);
        return true;
    }

    /// <summary>
    /// The name as it is, then the name without things folders pick up: "(GOG)", "[x64]", "v1.2.3", "Build 4411".
    /// </summary>
    public static IReadOnlyList<string> QueryVariants(string name)
    {
        var variants = new List<string> { name.Trim() };
        var cleaned = Brackets().Replace(name, " ");
        cleaned = Versions().Replace(cleaned, " ");
        cleaned = Spaces().Replace(cleaned, " ").Trim(' ', '-', '_', '.');
        if (cleaned.Length >= 2 && !variants.Contains(cleaned, StringComparer.OrdinalIgnoreCase))
        {
            variants.Add(cleaned);
        }

        return variants;
    }

    /// <summary>
    /// Applies one specific match from the main source. The other switched-on sources are asked again for the
    /// game that was chosen. Fields the user edited are kept, unless replaceEdits is true, which is for when
    /// the user picked this match by hand and agreed to replace what they typed.
    /// </summary>
    public async Task ApplyAsync(Game game, string externalId, bool replaceEdits = false, string? providerId = null, CancellationToken ct = default)
    {
        var provider = (providerId is null ? null : catalog.Find(providerId)) ?? catalog.Primary;
        var switchedOff = !catalog.IsEnabled(provider.Id);
        var meta = await provider.GetAsync(externalId, ct)
            ?? throw new MetadataException($"{provider.Name} has no game with that id.");
        await snapshots.SaveAsync(game.Id, provider.Id, externalId, meta, ct);

        foreach (var other in catalog.Enabled.Where(p => p.Id != provider.Id))
        {
            await snapshots.DeleteAsync(game.Id, other.Id, ct);
            try
            {
                await FetchFromAsync(game, other, meta.Name, reuseSaved: false, ct);
            }
            catch (MetadataException)
            {
                // The others are a bonus; the match the user chose is what counts.
            }
        }

        if (switchedOff)
        {
            // A match from a source that is not switched on applies to this game only: its details are
            // chosen for the fields it has, and Reset to automatic undoes that. The setting stays as it was.
            foreach (var (field, _) in MetadataMerger.Fields)
            {
                if (MetadataMerger.HasValue(field, meta))
                {
                    game.PinField(field, provider.Id);
                }
            }
        }

        await MergeAsync(game, replaceEdits, fresh: true, forceFields: null, ct);
    }

    /// <summary>The sources whose saved answers count for this game: the switched-on ones, and any the user chose a detail from.</summary>
    private HashSet<string> AllowedSources(Game game)
    {
        var ids = catalog.Participating.Select(p => p.Id).ToHashSet();
        foreach (var pin in game.FieldPins)
        {
            var parts = pin.Split('=', 2);
            if (parts.Length == 2)
            {
                ids.Add(parts[1]);
            }
        }

        return ids;
    }

    /// <summary>Re-merges what the sources already said, using the current preferences. No network, except for new pictures.</summary>
    public async Task<bool> RemergeAsync(Game game, CancellationToken ct = default) =>
        await MergeAsync(game, replaceEdits: false, fresh: false, forceFields: null, ct);

    /// <summary>Every game that still has no information from any source.</summary>
    public async Task<IReadOnlyList<UnmatchedGame>> FindUnmatchedAsync(CancellationToken ct = default)
    {
        var all = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        return all
            .Where(g => !g.IsRemoved && g.MetadataSource == MetadataSourceKind.None)
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(g => new UnmatchedGame(g.Id, g.Name, g.InstallPath))
            .ToList();
    }

    /// <summary>Applies a match the user chose to a game, looking the game up by id. Edits are kept.</summary>
    public async Task ApplyToGameAsync(Guid gameId, string externalId, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new MetadataException("That game is no longer in your library.");
        await ApplyAsync(game, externalId, replaceEdits: false, ct: ct);
    }

    private Dictionary<Guid, string>? _lastRun;

    /// <summary>True when the last bulk fetch changed games and can be undone.</summary>
    public bool CanUndo => _lastRun is { Count: > 0 };

    /// <summary>
    /// Puts the games the last bulk fetch changed back as they were before it. Details of those games only:
    /// what the sources answered stays saved, so a later merge can use it again.
    /// </summary>
    public async Task<int> UndoLastRunAsync(CancellationToken ct = default)
    {
        var run = _lastRun;
        _lastRun = null;
        if (run is null)
        {
            return 0;
        }

        var restored = 0;
        foreach (var (id, json) in run)
        {
            var current = await games.GetAsync(id, ct);
            var before = JsonSerializer.Deserialize<Game>(json);
            if (current is null || before is null)
            {
                continue;
            }

            foreach (var property in typeof(Game).GetProperties().Where(p => p.CanWrite && p.Name != nameof(Game.Id)))
            {
                property.SetValue(current, property.GetValue(before));
            }

            await games.UpdateAsync(current, ct);
            restored++;
        }

        return restored;
    }

    /// <summary>
    /// Matches every game that has no information yet, or every game when onlyUnmatched is false.
    /// Cancelling keeps what was done so far. The games a run changed can be put back with UndoLastRunAsync.
    /// </summary>
    public async Task<MetadataRunResult> RefreshLibraryAsync(bool onlyUnmatched, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var backup = new Dictionary<Guid, string>();
        try
        {
            return await RunRefreshAsync(onlyUnmatched, progress, backup, ct);
        }
        finally
        {
            _lastRun = backup.Count > 0 ? backup : _lastRun;
        }
    }

    private async Task<MetadataRunResult> RunRefreshAsync(bool onlyUnmatched, IProgress<string>? progress, Dictionary<Guid, string> backup, CancellationToken ct)
    {
        IReadOnlyList<Game> all;
        try
        {
            all = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        }
        catch (OperationCanceledException)
        {
            return new MetadataRunResult(0, 0, null, [], [], Cancelled: true);
        }

        var todo = all
            .Where(g => !g.IsRemoved && g.MetadataSource != MetadataSourceKind.Manual)
            .Where(g => !onlyUnmatched || g.MetadataSource == MetadataSourceKind.None)
            .ToList();

        var unmatched = new List<UnmatchedGame>();
        var matched = 0;
        var index = 0;
        foreach (var listed in todo)
        {
            if (ct.IsCancellationRequested)
            {
                return new MetadataRunResult(matched, unmatched.Count, null, unmatched.Select(u => u.Name).ToList(), unmatched, Cancelled: true);
            }

            index++;
            progress?.Report($"Looking up {listed.Name} ({index} of {todo.Count})…");
            try
            {
                var game = await games.GetAsync(listed.Id, ct);
                var before = game is null ? null : JsonSerializer.Serialize(game);
                if (game is not null && await AutoMatchAsync(game, ct))
                {
                    backup[game.Id] = before!;
                    matched++;
                }
                else
                {
                    unmatched.Add(new UnmatchedGame(listed.Id, listed.Name, listed.InstallPath));
                }
            }
            catch (OperationCanceledException)
            {
                return new MetadataRunResult(matched, unmatched.Count, null, unmatched.Select(u => u.Name).ToList(), unmatched, Cancelled: true);
            }
            catch (MetadataException ex)
            {
                unmatched.AddRange(todo.Skip(index - 1).Select(g => new UnmatchedGame(g.Id, g.Name, g.InstallPath)));
                return new MetadataRunResult(matched, unmatched.Count, ex.Message, unmatched.Select(u => u.Name).ToList(), unmatched);
            }
        }

        return new MetadataRunResult(matched, unmatched.Count, null, unmatched.Select(u => u.Name).ToList(), unmatched);
    }

    /// <summary>Asks every switched-on source about one game again.</summary>
    public async Task<bool> RefreshGameAsync(Guid gameId, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new MetadataException("That game is no longer in your library.");
        return await AutoMatchAsync(game, ct);
    }

    /// <summary>What each switched-on source said about a game, field by field, and which one is in use.</summary>
    public async Task<GameInformation?> GetInformationAsync(Guid gameId, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct);
        if (game is null)
        {
            return null;
        }

        var enabled = catalog.Participating;
        var allowed = AllowedSources(game);
        var ids = enabled.Select(p => p.Id).Concat(allowed.Except(enabled.Select(p => p.Id))).ToList();
        var answers = (await snapshots.ListAsync(gameId, ct))
            .Where(a => allowed.Contains(a.SourceId))
            .OrderBy(a => ids.IndexOf(a.SourceId))
            .ToList();
        string NameOf(string id) => catalog.Find(id)?.Name ?? id;

        var sources = ids
            .Select(id => new SourceStatus(id, NameOf(id), catalog.IsEnabled(id), answers.Any(a => a.SourceId == id)))
            .ToList();

        var pictureFields = new[] { Game.Fields.Cover, Game.Fields.Hero, Game.Fields.Logo, Game.Fields.Screenshots };
        var fields = new List<FieldInformation>();
        var pictures = new List<ArtworkGroup>();
        foreach (var (field, label) in MetadataMerger.Fields)
        {
            if (pictureFields.Contains(field))
            {
                var options = answers
                    .Select(a => new ArtworkOption(a.SourceId, NameOf(a.SourceId), UrlsFor(field, a.Meta)))
                    .Where(o => o.Urls.Count > 0)
                    .ToList();
                pictures.Add(new ArtworkGroup(field, label, game.SourceOf(field), game.PinnedSource(field), game.IsOverridden(field), options));
                continue;
            }

            var values = answers
                .Select(a => (Answer: a, Text: MetadataMerger.Describe(field, a.Meta)))
                .Where(x => x.Text is not null)
                .Select(x => new SourceValue(x.Answer.SourceId, NameOf(x.Answer.SourceId), x.Text!))
                .ToList();
            fields.Add(new FieldInformation(field, label, game.SourceOf(field), game.PinnedSource(field), game.IsOverridden(field), values));
        }

        return new GameInformation(gameId, game.Name, sources, fields, pictures);
    }

    /// <summary>
    /// Makes a field (text or pictures) come from one source. This replaces a hand edit of that field.
    /// A null source goes back to the automatic choice.
    /// </summary>
    public async Task PinAsync(Guid gameId, string field, string? sourceId, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new MetadataException("That game is no longer in your library.");
        game.PinField(field, sourceId);
        if (sourceId is not null)
        {
            game.ReleaseOverrides(field);
        }

        if (!await MergeAsync(game, replaceEdits: false, fresh: false, forceFields: [field], ct))
        {
            await games.UpdateAsync(game, ct);
        }
    }

    /// <summary>Drops the user's hand edit and any chosen source for one field, so the automatic choice applies again.</summary>
    public async Task ResetFieldAsync(Guid gameId, string field, CancellationToken ct = default)
    {
        var game = await games.GetAsync(gameId, ct) ?? throw new MetadataException("That game is no longer in your library.");
        game.PinField(field, null);
        game.ReleaseOverrides(field);
        if (!await MergeAsync(game, replaceEdits: false, fresh: false, forceFields: [field], ct))
        {
            await games.UpdateAsync(game, ct);
        }
    }

    private static IReadOnlyList<string> UrlsFor(string field, GameMetadata m) => field switch
    {
        Game.Fields.Cover => new[] { m.CoverUrl ?? m.CoverFallbackUrl }.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).ToList(),
        Game.Fields.Hero => new[] { m.HeroUrl }.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).ToList(),
        Game.Fields.Logo => new[] { m.LogoUrl }.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u!).ToList(),
        Game.Fields.Screenshots => (m.ScreenshotUrls ?? []).Take(MaxScreenshots).ToList(),
        _ => [],
    };

    private static string? StoreId(Game game, string providerId) =>
        (providerId, game.SourceStore) switch
        {
            ("steam", SourceStore.Steam) => game.SourceId,
            ("gog", SourceStore.Gog) => game.SourceId,
            _ => null,
        };

    /// <summary>Identifies the game at one source and keeps that source's answer. False when the source does not know it.</summary>
    private async Task<bool> FetchFromAsync(Game game, IMetadataProvider provider, string? nameHint, bool reuseSaved, CancellationToken ct)
    {
        string? id = null;
        if (reuseSaved)
        {
            id = (await snapshots.ListAsync(game.Id, ct)).FirstOrDefault(a => a.SourceId == provider.Id)?.ExternalId;
        }

        if (id is null && nameHint is null && !string.IsNullOrWhiteSpace(StoreId(game, provider.Id)))
        {
            id = StoreId(game, provider.Id);
        }

        if (id is null)
        {
            foreach (var query in QueryVariants(nameHint ?? game.Name))
            {
                var results = await provider.SearchAsync(query, ct);
                if (MetadataMatcher.Best(query, results) is { } best)
                {
                    id = best.ExternalId;
                    break;
                }
            }
        }

        if (id is null)
        {
            return false;
        }

        var meta = await provider.GetAsync(id, ct);
        if (meta is null)
        {
            return false;
        }

        await snapshots.SaveAsync(game.Id, provider.Id, id, meta, ct);
        return true;
    }

    /// <summary>
    /// Merges the saved answers of the switched-on sources into the game. With fresh, every picture is downloaded again;
    /// otherwise only pictures whose source changed (or that are missing, or are named in forceFields).
    /// </summary>
    private async Task<bool> MergeAsync(Game game, bool replaceEdits, bool fresh, IReadOnlyCollection<string>? forceFields, CancellationToken ct)
    {
        var ids = AllowedSources(game);
        var answers = (await snapshots.ListAsync(game.Id, ct)).Where(a => ids.Contains(a.SourceId)).ToList();
        var pins = game.FieldPins
            .Select(e => e.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => parts[1]);

        var switchedOff = ids.Except(catalog.Participating.Select(p => p.Id)).ToHashSet();
        if (MetadataMerger.Merge(answers, catalog.Preferences, pins, switchedOff) is not { } merged)
        {
            return false;
        }

        var meta = merged.Meta;
        var before = game.FieldSources
            .Select(e => e.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0], parts => parts[1]);

        if (replaceEdits)
        {
            ReleaseEditedFields(game, meta);
        }

        game.ApplyMetadata(meta);
        game.SetFieldSources(merged.Sources);

        bool Need(string field, string? existingPath) =>
            fresh
            || existingPath is null
            || (forceFields?.Contains(field) ?? false)
            || before.GetValueOrDefault(field) != merged.Sources.GetValueOrDefault(field);

        var cover = game.IsOverridden(Game.Fields.Cover) || !Need(Game.Fields.Cover, game.CoverPath)
            ? null
            : await TryDownloadAsync(game, ArtworkKind.Cover, meta.CoverUrl, 0, ct)
                ?? await TryDownloadAsync(game, ArtworkKind.Cover, meta.CoverFallbackUrl, 0, ct);
        var hero = game.IsOverridden(Game.Fields.Hero) || !Need(Game.Fields.Hero, game.HeroPath)
            ? null
            : await TryDownloadAsync(game, ArtworkKind.Hero, meta.HeroUrl, 0, ct);
        var logo = game.IsOverridden(Game.Fields.Logo) || !Need(Game.Fields.Logo, game.LogoPath)
            ? null
            : await TryDownloadAsync(game, ArtworkKind.Logo, meta.LogoUrl, 0, ct);
        game.ApplyFetchedArtwork(cover, hero, logo);

        if (!game.IsOverridden(Game.Fields.Screenshots)
            && meta.ScreenshotUrls is { Count: > 0 } urls
            && Need(Game.Fields.Screenshots, game.ScreenshotPaths.Count > 0 ? "set" : null))
        {
            var shots = new List<string>();
            for (var i = 0; i < Math.Min(urls.Count, MaxScreenshots); i++)
            {
                if (await TryDownloadAsync(game, ArtworkKind.Screenshot, urls[i], i, ct) is { } path)
                {
                    shots.Add(path);
                }
            }

            game.ApplyFetchedScreenshots(shots);
        }

        await games.UpdateAsync(game, ct);
        return true;
    }

    private async Task<string?> TryDownloadAsync(Game game, ArtworkKind kind, string? url, int slot, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return await artwork.DownloadAsync(game.Id, kind, url, slot, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // A missing picture should not stop the text from being saved.
            return null;
        }
    }

    /// <summary>Frees only the fields the match actually has a value for, so nothing is blanked.</summary>
    private static void ReleaseEditedFields(Game game, GameMetadata meta)
    {
        var fields = new List<string>();
        if (!string.IsNullOrWhiteSpace(meta.Name)) fields.Add(Game.Fields.Name);
        if (meta.Developer is not null) fields.Add(Game.Fields.Developer);
        if (meta.Publisher is not null) fields.Add(Game.Fields.Publisher);
        if (meta.Description is not null) fields.Add(Game.Fields.Description);
        if (meta.ReleaseDate is not null) fields.Add(Game.Fields.ReleaseDate);
        if (meta.Genres is not null) fields.Add(Game.Fields.Genres);
        if (meta.Series is not null) fields.Add(Game.Fields.Series);
        if (meta.Franchise is not null) fields.Add(Game.Fields.Franchise);
        if (meta.CoverUrl is not null) fields.Add(Game.Fields.Cover);
        if (meta.HeroUrl is not null) fields.Add(Game.Fields.Hero);
        if (meta.LogoUrl is not null) fields.Add(Game.Fields.Logo);
        if (meta.ScreenshotUrls is { Count: > 0 }) fields.Add(Game.Fields.Screenshots);
        game.ReleaseOverrides([.. fields]);
    }

    [GeneratedRegex(@"[\(\[][^\)\]]*[\)\]]")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"\b(?:v\s?\d+(?:\.\d+)*|\d+(?:\.\d+){2,}|build\s*\d+)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Versions();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
