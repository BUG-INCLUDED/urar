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
    /// Saves a game's details, artwork and the choices about them, and nothing about how it was played or organised:
    /// play time, launches, last played, status, favourite, hidden and removed are left as they are in the library.
    /// For saves made from a copy of the game that may be seconds old (the editor, a metadata fetch).
    /// </summary>
    Task UpdateDetailsAsync(Game game, CancellationToken ct = default);

    /// <summary>
    /// Permanently deletes one game and, with it, its play sessions. Taking a game out of the library
    /// is IsRemoved on the game instead, which keeps its history.
    /// </summary>
    Task RemoveAsync(Guid id, CancellationToken ct = default);

    /// <summary>Takes every game out of the library the way Remove does, hidden ones too. History is kept. Returns how many.</summary>
    Task<int> RemoveAllAsync(CancellationToken ct = default);

    /// <summary>
    /// Permanently deletes every game row, including hidden and removed ones, with all play history.
    /// Low level: the app's Clear library uses <see cref="RemoveAllAsync"/> instead, which keeps history.
    /// </summary>
    Task ClearAsync(CancellationToken ct = default);

    /// <summary>Brings back games the user removed, with their play history. Returns how many.</summary>
    Task<int> RestoreRemovedAsync(CancellationToken ct = default);

    /// <summary>Brings back one removed game, with its play history, and changes nothing else about it. False when there is no such removed game.</summary>
    Task<bool> RestoreAsync(Guid id, CancellationToken ct = default);
}
