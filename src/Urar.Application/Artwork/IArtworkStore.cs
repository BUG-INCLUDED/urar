namespace Urar.Application.Artwork;

public enum ArtworkKind { Cover, Hero, Logo, Screenshot }

/// <summary>Keeps a private copy of every image the user picks, so moving or deleting the original is harmless.</summary>
public interface IArtworkStore
{
    /// <summary>Copies the file into the library's artwork folder and returns the path of the copy.</summary>
    Task<string> ImportAsync(Guid gameId, ArtworkKind kind, string sourcePath, CancellationToken ct = default);
}
