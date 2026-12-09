using Urar.Domain.Games;

namespace Urar.Application.Library;

/// <summary>A game a store's launcher says is installed. Only a hint: the name and ID help identify the game.</summary>
public sealed record StoreGame(
    SourceStore Store,
    string StoreId,
    string Name,
    string InstallPath,
    string? Executable = null,
    bool ExecutableIsSure = false,
    string? Arguments = null);

/// <summary>Reads one store's launcher files on this computer. No logins, no network.</summary>
public interface IStoreSource
{
    SourceStore Store { get; }
    IReadOnlyList<StoreGame> Discover();
}

public sealed record StoreImportResult(int Added, int Linked, int Updated);

public interface IStoreImporter
{
    /// <summary>Adds installed Steam, Epic and GOG games and links ones the folder scan already found. Never deletes.</summary>
    Task<StoreImportResult> ImportAsync(CancellationToken ct = default);
}
