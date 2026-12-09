using Urar.Application.Games;
using Urar.Application.Library;
using Urar.Domain.Games;

namespace Urar.Data;

public sealed class LibraryScanner(IGameRepository games, IScanLocationRepository locations) : ILibraryScanner
{
    public async Task<ScanResult> ScanAsync(CancellationToken ct = default)
    {
        var known = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in await games.ListAsync(new GameQuery(IncludeAll: true), ct))
        {
            if (!string.IsNullOrWhiteSpace(g.InstallPath))
            {
                known.TryAdd(NormalizePath(g.InstallPath), g);
            }
        }

        var added = 0;
        var restored = 0;

        foreach (var location in (await locations.ListAsync(ct)).Where(l => l.IsEnabled && Directory.Exists(l.Path)))
        {
            foreach (var found in GameFolderDetector.Detect(location.Path, location.IncludeSubfolders))
            {
                ct.ThrowIfCancellationRequested();

                if (known.TryGetValue(NormalizePath(found.Folder), out var game))
                {
                    if (game.IsRemoved)
                    {
                        continue;
                    }

                    var changed = false;
                    if (game.IsMissing)
                    {
                        game.IsMissing = false;
                        restored++;
                        changed = true;
                    }

                    if (!game.IsInstalled)
                    {
                        game.IsInstalled = true;
                        changed = true;
                    }

                    if (string.IsNullOrEmpty(game.ExecutablePath))
                    {
                        game.ExecutablePath = found.Executable;
                        game.NeedsExecutableCheck = !found.Confident;
                        changed = true;
                    }

                    if (changed)
                    {
                        await games.UpdateAsync(game, ct);
                    }
                }
                else
                {
                    var created = new Game
                    {
                        Name = found.Name,
                        Developer = found.Developer,
                        SourceStore = SourceStore.Folder,
                        SourceId = found.Folder,
                        InstallPath = found.Folder,
                        ExecutablePath = found.Executable,
                        IsInstalled = true,
                        NeedsExecutableCheck = !found.Confident,
                    };
                    await games.AddAsync(created, ct);
                    known[NormalizePath(found.Folder)] = created;
                    added++;
                }
            }
        }

        // A folder or whole drive that is gone only marks its games as missing. Nothing is deleted.
        var missing = 0;
        foreach (var game in known.Values.Where(g => !g.IsRemoved && !g.IsMissing && !Directory.Exists(g.InstallPath)))
        {
            game.IsMissing = true;
            await games.UpdateAsync(game, ct);
            missing++;
        }

        return new ScanResult(added, restored, missing);
    }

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
