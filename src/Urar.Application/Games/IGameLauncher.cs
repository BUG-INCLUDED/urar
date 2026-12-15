using Urar.Domain.Games;

namespace Urar.Application.Games;

/// <param name="Started">False when the game could not be started; <paramref name="Error"/> says why.</param>
/// <param name="Finished">Completes after the game has exited and its playtime has been saved.</param>
public sealed record LaunchResult(bool Started, string? Error, Task? Finished);

public interface IGameLauncher
{
    Task<LaunchResult> LaunchAsync(Game game, CancellationToken ct = default);

    /// <summary>Raised (on any thread) each time a game's play session is saved, with the game's id.</summary>
    event EventHandler<Guid>? SessionSaved;
}
