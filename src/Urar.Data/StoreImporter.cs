using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Domain.Games;

namespace Urar.Data;

/// <summary>
/// Adds installed Steam, Epic and GOG games. A game the folder scan already found (same install
/// folder) is linked to its store entry instead of being added twice.
/// </summary>
public sealed class StoreImporter(IGameRepository games, IEnumerable<IStoreSource> sources) : IStoreImporter
{
    public async Task<StoreImportResult> ImportAsync(CancellationToken ct = default)
    {
        var all = await games.ListAsync(new GameQuery(IncludeAll: true), ct);
        var byStoreId = new Dictionary<string, Game>(StringComparer.Ordinal);
        var byPath = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in all)
        {
            if (g.SourceId is not null && g.SourceStore is SourceStore.Steam or SourceStore.Epic or SourceStore.Gog)
            {
                byStoreId.TryAdd(StoreKey(g.SourceStore, g.SourceId), g);
            }

            if (!string.IsNullOrWhiteSpace(g.InstallPath))
            {
                byPath.TryAdd(NormalizePath(g.InstallPath), g);
            }
        }

        int added = 0, linked = 0, updated = 0;
        foreach (var source in sources)
        {
            IReadOnlyList<StoreGame> found;
            try
            {
                found = source.Discover();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var store in found)
            {
                ct.ThrowIfCancellationRequested();
                var path = NormalizePath(store.InstallPath);

                if (byStoreId.TryGetValue(StoreKey(store.Store, store.StoreId), out var game))
                {
                    if (!game.IsRemoved && Refresh(game, store))
                    {
                        await games.UpdateAsync(game, ct);
                        updated++;
                    }
                }
                else if (byPath.TryGetValue(path, out game))
                {
                    if (game.IsRemoved)
                    {
                        continue;
                    }

                    if (game.SourceStore is SourceStore.Folder or SourceStore.Manual)
                    {
                        game.SourceStore = store.Store;
                        game.SourceId = store.StoreId;
                        Refresh(game, store);
                        await games.UpdateAsync(game, ct);
                        byStoreId[StoreKey(store.Store, store.StoreId)] = game;
                        linked++;
                    }
                    else if (Refresh(game, store))
                    {
                        await games.UpdateAsync(game, ct);
                        updated++;
                    }
                }
                else
                {
                    var created = new Game
                    {
                        Name = store.Name,
                        Developer = store.Executable is null ? null : GameFolderDetector.DeveloperOf(store.Executable),
                        SourceStore = store.Store,
                        SourceId = store.StoreId,
                        InstallPath = store.InstallPath,
                        ExecutablePath = store.Executable,
                        LaunchArguments = store.Arguments,
                        IsInstalled = true,
                        NeedsExecutableCheck = store.Executable is null || !store.ExecutableIsSure,
                    };
                    await games.AddAsync(created, ct);
                    byStoreId[StoreKey(store.Store, store.StoreId)] = created;
                    byPath[path] = created;
                    added++;
                }
            }
        }

        return new StoreImportResult(added, linked, updated);
    }

    /// <summary>Brings a known game up to date with the store. Returns true when something changed.</summary>
    private static bool Refresh(Game game, StoreGame store)
    {
        var changed = false;

        // The store's own name beats a folder name, but never your edit, and it does not fight an online match.
        if (!game.IsOverridden(Game.Fields.Name) && game.MetadataSource == MetadataSourceKind.None && game.Name != store.Name)
        {
            game.Name = store.Name;
            changed = true;
        }

        if (!string.Equals(game.InstallPath, store.InstallPath, StringComparison.OrdinalIgnoreCase))
        {
            game.InstallPath = store.InstallPath;
            changed = true;
        }

        if (!game.IsInstalled || game.IsMissing)
        {
            game.IsInstalled = true;
            game.IsMissing = false;
            changed = true;
        }

        var hasWorkingProgram = !string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath);
        if (!hasWorkingProgram && store.Executable is not null)
        {
            game.ExecutablePath = store.Executable;
            game.NeedsExecutableCheck = !store.ExecutableIsSure;
            changed = true;
        }

        if (game.LaunchArguments is null && store.Arguments is not null)
        {
            game.LaunchArguments = store.Arguments;
            changed = true;
        }

        return changed;
    }

    private static string StoreKey(SourceStore store, string id) => $"{store}:{id}";

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/');
        }
        catch (ArgumentException)
        {
            return path.TrimEnd('\\', '/');
        }
    }
}
