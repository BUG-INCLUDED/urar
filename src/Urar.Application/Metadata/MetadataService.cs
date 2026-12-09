using Urar.Application.Artwork;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Application.Metadata;

public sealed record MetadataRunResult(int Matched, int Unmatched, string? Error);

/// <summary>Finds a game at the metadata source, fills in what the user has not edited, and keeps the artwork.</summary>
public sealed class MetadataService(IMetadataProvider provider, IArtworkStore artwork, IGameRepository games)
{
    public bool IsConfigured => provider.IsConfigured;

    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
        provider.SearchAsync(query, ct);

    /// <summary>Looks the game up by name and applies the result when it is clearly the same game.</summary>
    public async Task<bool> AutoMatchAsync(Game game, CancellationToken ct = default)
    {
        var results = await provider.SearchAsync(game.Name, ct);
        var best = MetadataMatcher.Best(game.Name, results);
        if (best is null)
        {
            return false;
        }

        await ApplyAsync(game, best.ExternalId, replaceEdits: false, ct);
        return true;
    }

    /// <summary>
    /// Applies one specific match. Fields the user edited are kept, unless replaceEdits is true, which is
    /// for when the user picked this match by hand and agreed to replace what they typed.
    /// </summary>
    public async Task ApplyAsync(Game game, string externalId, bool replaceEdits = false, CancellationToken ct = default)
    {
        var meta = await provider.GetAsync(externalId, ct)
            ?? throw new MetadataException($"{provider.Name} has no game with that id.");

        if (replaceEdits)
        {
            ReleaseEditedFields(game, meta);
        }

        game.ApplyMetadata(meta);

        var cover = game.IsOverridden(Game.Fields.Cover) ? null : await TryDownloadAsync(game, ArtworkKind.Cover, meta.CoverUrl, ct);
        var hero = game.IsOverridden(Game.Fields.Hero) ? null : await TryDownloadAsync(game, ArtworkKind.Hero, meta.HeroUrl, ct);
        game.ApplyFetchedArtwork(cover, hero);

        await games.UpdateAsync(game, ct);
    }

    /// <summary>Matches every game that has no information yet, or every game when onlyUnmatched is false.</summary>
    public async Task<MetadataRunResult> RefreshLibraryAsync(bool onlyUnmatched, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var all = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        var todo = all
            .Where(g => !g.IsRemoved && g.MetadataSource != MetadataSourceKind.Manual)
            .Where(g => !onlyUnmatched || g.MetadataSource == MetadataSourceKind.None)
            .ToList();

        int matched = 0, unmatched = 0, index = 0;
        foreach (var listed in todo)
        {
            ct.ThrowIfCancellationRequested();
            index++;
            progress?.Report($"Looking up {listed.Name} ({index} of {todo.Count})…");
            try
            {
                var game = await games.GetAsync(listed.Id, ct);
                if (game is not null && await AutoMatchAsync(game, ct))
                {
                    matched++;
                }
                else
                {
                    unmatched++;
                }
            }
            catch (MetadataException ex)
            {
                return new MetadataRunResult(matched, unmatched + (todo.Count - index), ex.Message);
            }
        }

        return new MetadataRunResult(matched, unmatched, null);
    }

    private async Task<string?> TryDownloadAsync(Game game, ArtworkKind kind, string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        try
        {
            return await artwork.DownloadAsync(game.Id, kind, url, ct);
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
        game.ReleaseOverrides([.. fields]);
    }
}
