namespace Urar.Domain.Games;

/// <summary>What one source last said about one game, kept so sources can be merged without asking again.</summary>
public class MetadataSnapshot
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GameId { get; set; }
    public string SourceId { get; set; } = string.Empty;
    public string ExternalId { get; set; } = string.Empty;

    /// <summary>The source's answer as JSON.</summary>
    public string Json { get; set; } = "{}";
    public DateTime FetchedAtUtc { get; set; } = DateTime.UtcNow;
}
