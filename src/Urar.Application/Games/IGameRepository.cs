using Urar.Domain.Games;

namespace Urar.Application.Games;

public interface IGameRepository
{
    Task<Game?> GetAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Game>> ListAsync(GameQuery query, CancellationToken ct = default);
    Task<int> CountAsync(CancellationToken ct = default);
    Task<LibraryCounts> GetCountsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<TagCount>> GetTagCountsAsync(CancellationToken ct = default);
    Task AddAsync(Game game, CancellationToken ct = default);
    Task UpdateAsync(Game game, CancellationToken ct = default);

    /// <summary>
    /// Permanently deletes one game and, with it, its play sessions. Taking a game out of the library
    /// is IsRemoved on the game instead, which keeps its history.
    /// </summary>
    Task RemoveAsync(Guid id, CancellationToken ct = default);

    /// <summary>Permanently deletes every game that was removed from the library, with its play history. Returns how many.</summary>
    Task<int> DeleteRemovedAsync(CancellationToken ct = default);

    /// <summary>Permanently deletes every game, including hidden and removed ones, with all play history.</summary>
    Task ClearAsync(CancellationToken ct = default);

    /// <summary>Brings back games the user removed, with their play history. Returns how many.</summary>
    Task<int> RestoreRemovedAsync(CancellationToken ct = default);
}
