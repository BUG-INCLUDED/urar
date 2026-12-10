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
    IReadOnlyList<UnmatchedGame>? UnmatchedGames = null);

/// <summary>Finds a game at the metadata source, fills in what the user has not edited, and keeps the artwork.</summary>
public sealed partial class MetadataService(IMetadataProvider provider, IArtworkStore artwork, IGameRepository games)
{
    private const int MaxScreenshots = 5;

    public bool IsConfigured => provider.IsConfigured;

    public Task<IReadOnlyList<MetadataMatch>> SearchAsync(string query, CancellationToken ct = default) =>
        provider.SearchAsync(query, ct);

    /// <summary>Looks the game up by name and applies the result when it is clearly the same game.</summary>
    public async Task<bool> AutoMatchAsync(Game game, CancellationToken ct = default)
    {
        foreach (var query in QueryVariants(game.Name))
        {
            var results = await provider.SearchAsync(query, ct);
            if (MetadataMatcher.Best(query, results) is { } best)
            {
                await ApplyAsync(game, best.ExternalId, replaceEdits: false, ct);
                return true;
            }
        }

        return false;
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

        var cover = game.IsOverridden(Game.Fields.Cover)
            ? null
            : await TryDownloadAsync(game, ArtworkKind.Cover, meta.CoverUrl, 0, ct)
                ?? await TryDownloadAsync(game, ArtworkKind.Cover, meta.CoverFallbackUrl, 0, ct);
        var hero = game.IsOverridden(Game.Fields.Hero) ? null : await TryDownloadAsync(game, ArtworkKind.Hero, meta.HeroUrl, 0, ct);
        var logo = game.IsOverridden(Game.Fields.Logo) ? null : await TryDownloadAsync(game, ArtworkKind.Logo, meta.LogoUrl, 0, ct);
        game.ApplyFetchedArtwork(cover, hero, logo);

        if (!game.IsOverridden(Game.Fields.Screenshots) && meta.ScreenshotUrls is { Count: > 0 } urls)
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
    }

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
        await ApplyAsync(game, externalId, replaceEdits: false, ct);
    }

    /// <summary>Matches every game that has no information yet, or every game when onlyUnmatched is false.</summary>
    public async Task<MetadataRunResult> RefreshLibraryAsync(bool onlyUnmatched, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var all = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        var todo = all
            .Where(g => !g.IsRemoved && g.MetadataSource != MetadataSourceKind.Manual)
            .Where(g => !onlyUnmatched || g.MetadataSource == MetadataSourceKind.None)
            .ToList();

        var unmatched = new List<UnmatchedGame>();
        var matched = 0;
        var index = 0;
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
                    unmatched.Add(new UnmatchedGame(listed.Id, listed.Name, listed.InstallPath));
                }
            }
            catch (MetadataException ex)
            {
                unmatched.AddRange(todo.Skip(index - 1).Select(g => new UnmatchedGame(g.Id, g.Name, g.InstallPath)));
                return new MetadataRunResult(matched, unmatched.Count, ex.Message, unmatched.Select(u => u.Name).ToList(), unmatched);
            }
        }

        return new MetadataRunResult(matched, unmatched.Count, null, unmatched.Select(u => u.Name).ToList(), unmatched);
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
