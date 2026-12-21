using Microsoft.EntityFrameworkCore;
using Urar.Application.Games;
using Urar.Domain.Games;

namespace Urar.Data;

public sealed class GameRepository(IDbContextFactory<UrarDbContext> factory) : IGameRepository
{
    public async Task<Game?> GetAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.AsNoTracking().FirstOrDefaultAsync(g => g.Id == id, ct);
    }

    public async Task<IReadOnlyList<Game>> ListAsync(GameQuery query, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        IQueryable<Game> q = db.Games.AsNoTracking();

        if (query.Filter is LibraryFilter.Removed or LibraryFilter.RemovedNotInstalled)
        {
            // The removed list shows every removed game, hidden or not.
            q = q.Where(g => g.IsRemoved);
        }
        else if (!query.IncludeAll)
        {
            q = q.Where(g => !g.IsRemoved);
            q = query.Filter == LibraryFilter.Hidden ? q.Where(g => g.IsHidden) : q.Where(g => !g.IsHidden);
        }

        var now = DateTime.UtcNow;
        var playingSince = now - StatusRules.PlayingWithin;
        var abandonedBefore = now - StatusRules.AbandonedAfter;
        q = query.Filter switch
        {
            LibraryFilter.Installed => q.Where(g => g.IsInstalled && !g.IsMissing),
            LibraryFilter.Favorites => q.Where(g => g.IsFavorite),
            LibraryFilter.NotInstalled => q.Where(g => !g.IsInstalled || g.IsMissing),
            LibraryFilter.RemovedNotInstalled => q.Where(g => !g.IsInstalled || g.IsMissing),
            LibraryFilter.Playing => q.Where(g => g.Status != PlayStatus.Completed && g.LastPlayedAtUtc >= playingSince),
            LibraryFilter.Abandoned => q.Where(g => g.Status != PlayStatus.Completed && g.LastPlayedAtUtc < abandonedBefore),
            LibraryFilter.Completed => q.Where(g => g.Status == PlayStatus.Completed),
            LibraryFilter.Backlog => q.Where(g => g.Status != PlayStatus.Completed && g.LaunchCount == 0 && g.LastPlayedAtUtc == null),
            LibraryFilter.Missing => q.Where(g => g.IsMissing),
            _ => q,
        };

        q = query.Sort switch
        {
            LibrarySort.RecentlyPlayed => q.OrderByDescending(g => g.LastPlayedAtUtc).ThenBy(g => g.Name),
            LibrarySort.RecentlyAdded => q.OrderByDescending(g => g.CreatedAtUtc).ThenBy(g => g.Name),
            LibrarySort.Playtime => q.OrderByDescending(g => g.TotalPlaytime).ThenBy(g => g.Name),
            _ => q.OrderBy(g => g.Name),
        };

        var games = await q.ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            // Tags are counted without regard to case, so the filter must match the same way.
            var tag = query.Tag;
            games = games.Where(g => g.Tags.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        if (!string.IsNullOrWhiteSpace(query.Genre))
        {
            var genre = query.Genre;
            games = games.Where(g => HasGenre(g, genre)).ToList();
        }

        if (!string.IsNullOrWhiteSpace(query.Developer))
        {
            var developer = query.Developer;
            games = games.Where(g => IsDeveloper(g, developer)).ToList();
        }

        if (string.IsNullOrWhiteSpace(query.Text))
        {
            return games;
        }

        // Search looks at names, people, series and tags. Done here so list columns need no special SQL.
        var text = query.Text.Trim();
        return games.Where(g => Matches(g, text)).ToList();
    }

    /// <summary>The label "No genre" (used by Statistics) matches games that have no genre at all.</summary>
    private static bool HasGenre(Game g, string genre) =>
        string.Equals(genre, Urar.Application.Statistics.StatisticsCalculator.NoGenre, StringComparison.Ordinal)
            ? g.Genres.All(string.IsNullOrWhiteSpace)
            : g.Genres.Any(x => string.Equals(x, genre, StringComparison.OrdinalIgnoreCase));

    private static bool IsDeveloper(Game g, string developer) =>
        string.Equals(developer, Urar.Application.Statistics.StatisticsCalculator.UnknownDeveloper, StringComparison.Ordinal)
            ? string.IsNullOrWhiteSpace(g.Developer)
            : string.Equals(g.Developer, developer, StringComparison.OrdinalIgnoreCase);

    private static bool Matches(Game g, string text)
    {
        bool Has(string? value) => value is not null && value.Contains(text, StringComparison.OrdinalIgnoreCase);
        return Has(g.Name) || Has(g.Developer) || Has(g.Publisher) || Has(g.Series) || Has(g.Franchise)
            || g.Tags.Any(Has) || g.Genres.Any(Has);
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.CountAsync(g => !g.IsRemoved, ct);
    }

    public async Task<LibraryCounts> GetCountsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var all = db.Games.AsNoTracking().Where(g => !g.IsRemoved);
        var games = all.Where(g => !g.IsHidden);
        var removed = db.Games.AsNoTracking().Where(g => g.IsRemoved);
        var now = DateTime.UtcNow;
        var playingSince = now - StatusRules.PlayingWithin;
        var abandonedBefore = now - StatusRules.AbandonedAfter;
        return new LibraryCounts(
            All: await games.CountAsync(ct),
            Installed: await games.CountAsync(g => g.IsInstalled && !g.IsMissing, ct),
            Favorites: await games.CountAsync(g => g.IsFavorite, ct),
            Playing: await games.CountAsync(g => g.Status != PlayStatus.Completed && g.LastPlayedAtUtc >= playingSince, ct),
            Completed: await games.CountAsync(g => g.Status == PlayStatus.Completed, ct),
            Backlog: await games.CountAsync(g => g.Status != PlayStatus.Completed && g.LaunchCount == 0 && g.LastPlayedAtUtc == null, ct),
            Missing: await games.CountAsync(g => g.IsMissing, ct),
            Hidden: await all.CountAsync(g => g.IsHidden, ct),
            Abandoned: await games.CountAsync(g => g.Status != PlayStatus.Completed && g.LastPlayedAtUtc < abandonedBefore, ct),
            NotInstalled: await games.CountAsync(g => !g.IsInstalled || g.IsMissing, ct),
            Removed: await removed.CountAsync(ct),
            RemovedNotInstalled: await removed.CountAsync(g => !g.IsInstalled || g.IsMissing, ct));
    }

    public async Task<IReadOnlyList<TagCount>> GetTagCountsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var games = await db.Games.AsNoTracking().Where(g => !g.IsRemoved && !g.IsHidden).ToListAsync(ct);
        return games
            .SelectMany(g => g.Tags.Distinct(StringComparer.OrdinalIgnoreCase))
            .GroupBy(t => t, StringComparer.OrdinalIgnoreCase)
            .Select(g => new TagCount(g.First(), g.Count()))
            .OrderBy(t => t.Tag, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task AddAsync(Game game, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Games.Add(game);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateAsync(Game game, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        db.Games.Update(game);
        await db.SaveChangesAsync(ct);
    }

    public async Task UpdateDetailsAsync(Game game, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var entry = db.Games.Attach(game);
        entry.State = EntityState.Modified;

        // What happens while a copy of the game is open must not be overwritten by that copy.
        entry.Property(g => g.TotalPlaytime).IsModified = false;
        entry.Property(g => g.LaunchCount).IsModified = false;
        entry.Property(g => g.LastPlayedAtUtc).IsModified = false;
        entry.Property(g => g.Status).IsModified = false;
        entry.Property(g => g.IsFavorite).IsModified = false;
        entry.Property(g => g.IsHidden).IsModified = false;
        entry.Property(g => g.IsRemoved).IsModified = false;
        entry.Property(g => g.CreatedAtUtc).IsModified = false;
        await db.SaveChangesAsync(ct);
    }

    public async Task RemoveAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Games.Where(g => g.Id == id).ExecuteDeleteAsync(ct);
    }

    public async Task<int> RemoveAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.Where(g => !g.IsRemoved).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsRemoved, true), ct);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Games.ExecuteDeleteAsync(ct);
    }

    public async Task<int> RestoreRemovedAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.Where(g => g.IsRemoved).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsRemoved, false), ct);
    }

    public async Task<bool> RestoreAsync(Guid id, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Games.Where(g => g.Id == id && g.IsRemoved).ExecuteUpdateAsync(s => s.SetProperty(g => g.IsRemoved, false), ct) > 0;
    }
}
