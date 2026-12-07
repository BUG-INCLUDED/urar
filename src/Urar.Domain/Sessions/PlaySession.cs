namespace Urar.Domain.Sessions;

public class PlaySession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime LastHeartbeatUtc { get; set; }
    public DateTime? EndedAtUtc { get; set; }

    /// <summary>
    /// Time played. For a session that never ended (crash, power loss) the last heartbeat counts as the end.
    /// </summary>
    public TimeSpan Duration
    {
        get
        {
            var end = EndedAtUtc ?? LastHeartbeatUtc;
            var d = end - StartedAtUtc;
            return d < TimeSpan.Zero ? TimeSpan.Zero : d;
        }
    }

    public static PlaySession Start(Guid gameId, DateTime nowUtc) => new()
    {
        GameId = gameId,
        StartedAtUtc = nowUtc,
        LastHeartbeatUtc = nowUtc,
    };

    public void Heartbeat(DateTime nowUtc) => LastHeartbeatUtc = nowUtc;

    public void End(DateTime nowUtc)
    {
        EndedAtUtc = nowUtc;
        LastHeartbeatUtc = nowUtc;
    }
}
