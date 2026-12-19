using Urar.Domain.Sessions;

namespace Urar.Application.Statistics;

/// <summary>
/// Saves play time so that a session and the game's totals always change together: either both are saved or neither.
/// Only the play time columns of the game are written, so a favourite, a status or a path changed a moment earlier
/// is never put back.
/// </summary>
public interface IPlaytimeWriter
{
    /// <summary>
    /// Saves the session (new, or the new end of an earlier one) and adds <paramref name="playtimeChange"/> to the game's
    /// total. <paramref name="countsAsLaunch"/> adds one launch, and the game's last played date moves forward to
    /// <paramref name="lastPlayedUtc"/> when that is later than what is saved.
    /// </summary>
    Task SaveSessionAsync(PlaySession session, bool isNew, TimeSpan playtimeChange, bool countsAsLaunch, DateTime? lastPlayedUtc, CancellationToken ct = default);

    /// <summary>Clears the play time, launches and last played date of a game and deletes its sessions, as one step.</summary>
    Task ResetAsync(Guid gameId, CancellationToken ct = default);

    /// <summary>
    /// Clears play time, launches and last played date of every game, hidden and removed ones too, and deletes all
    /// sessions, as one step. The games themselves, their details and their artwork stay.
    /// </summary>
    Task ResetAllAsync(CancellationToken ct = default);
}
