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
    Task RemoveAsync(Guid id, CancellationToken ct = default);

    /// <summary>Deletes every game, including hidden and removed ones.</summary>
    Task ClearAsync(CancellationToken ct = default);

    /// <summary>Brings back scanned games the user removed. Returns how many.</summary>
    Task<int> RestoreRemovedAsync(CancellationToken ct = default);
}
