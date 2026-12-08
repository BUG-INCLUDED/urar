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
}
