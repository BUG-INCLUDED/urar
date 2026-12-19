using System.ComponentModel;
using System.Diagnostics;
using Urar.Application.Games;
using Urar.Application.Statistics;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Data;

/// <summary>
/// Starts games and times them. Time is always measured here, never taken from a store: while any program from the
/// game's own folder is running the game counts as running, so launcher stubs and Steam-started games are timed too.
/// </summary>
public sealed class GameLauncher(IGameRepository games, ISessionStore? sessions = null) : IGameLauncher
{
    private static readonly TimeSpan Poll = TimeSpan.FromSeconds(4);

    /// <summary>After the last program of the game ends, wait this long for another to start (a launcher handing over to the game).</summary>
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(20);

    /// <summary>While a game runs, the session is saved this often, so closing URAR or a crash loses at most this much.</summary>
    private static readonly TimeSpan Checkpoint = TimeSpan.FromMinutes(1);

    /// <summary>A game started by Steam has this long to show up before it counts as never having started.</summary>
    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(120);

    public Task<LaunchResult> LaunchAsync(Game game, CancellationToken ct = default)
    {
        if ((string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            && game.SourceStore == SourceStore.Steam && !string.IsNullOrWhiteSpace(game.SourceId))
        {
            // No program of its own was found, so hand the game to Steam and watch for it in its folder.
            try
            {
                Process.Start(new ProcessStartInfo { FileName = $"steam://rungameid/{game.SourceId}", UseShellExecute = true });
                var folder = WatchFolder(game);
                return Task.FromResult(new LaunchResult(true, null, folder is null ? null : TrackAsync(game.Id, null, folder, DateTime.UtcNow)));
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                return Task.FromResult(new LaunchResult(false, $"Steam could not start the game: {ex.Message}", null));
            }
        }

        if (string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
        {
            return Task.FromResult(new LaunchResult(false, "The game's executable was not found.", null));
        }

        var info = new ProcessStartInfo
        {
            FileName = game.ExecutablePath,
            Arguments = game.LaunchArguments ?? string.Empty,
            WorkingDirectory = Path.GetDirectoryName(game.ExecutablePath) ?? string.Empty,
            UseShellExecute = true,
        };

        Process? process;
        try
        {
            process = Process.Start(info);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            return Task.FromResult(new LaunchResult(false, $"The game could not be started: {ex.Message}", null));
        }

        if (process is null)
        {
            return Task.FromResult(new LaunchResult(false, "The game could not be started.", null));
        }

        return Task.FromResult(new LaunchResult(true, null, TrackAsync(game.Id, process, WatchFolder(game), DateTime.UtcNow)));
    }

    public event EventHandler<Guid>? SessionSaved;

    /// <summary>Saves one finished play session. Used for sessions that are already over.</summary>
    public async Task RecordSessionAsync(Guid gameId, DateTime startedUtc, DateTime endedUtc) =>
        await SaveSessionAsync(gameId, null, startedUtc, endedUtc);

    /// <summary>
    /// Saves a session exactly as it happened, short or long. Only a session of at least
    /// <see cref="PlaySession.MinimumShown"/> adds play time, a launch and "last played" to the game. Passing the session
    /// saved earlier extends it (a game that restarted a moment later) instead of making a second one.
    /// </summary>
    public async Task<PlaySession?> SaveSessionAsync(Guid gameId, PlaySession? existing, DateTime startedUtc, DateTime endedUtc)
    {
        var game = await games.GetAsync(gameId);
        if (game is null)
        {
            return existing;
        }

        var minimum = PlaySession.MinimumShown;
        var wasCounted = existing is not null && existing.Duration >= minimum;
        var before = wasCounted ? existing!.Duration : TimeSpan.Zero;

        var session = existing ?? PlaySession.Start(gameId, startedUtc);
        session.End(endedUtc);
        var counted = session.Duration >= minimum;

        var change = (counted ? session.Duration : TimeSpan.Zero) - before;
        var newLaunch = counted && !wasCounted;

        if (sessions is IPlaytimeWriter writer)
        {
            // The session and the game's totals are saved together, and only the play time columns are touched.
            await writer.SaveSessionAsync(session, existing is null, change, newLaunch, counted ? endedUtc : null);
            return session;
        }

        game.TotalPlaytime += change;
        if (newLaunch)
        {
            game.LaunchCount++;
        }

        if (counted && (game.LastPlayedAtUtc is null || endedUtc > game.LastPlayedAtUtc))
        {
            game.LastPlayedAtUtc = endedUtc;
        }

        await games.UpdateAsync(game);
        if (sessions is not null)
        {
            if (existing is null)
            {
                await sessions.AddAsync([session]);
            }
            else
            {
                await sessions.UpdateAsync(session);
            }
        }

        return session;
    }

    /// <summary>Saves the session as it stands. A failure is logged and timing carries on, so one bad write loses nothing more.</summary>
    private async Task<PlaySession?> CheckpointAsync(Guid gameId, PlaySession? saved, DateTime startedUtc, DateTime activeUtc)
    {
        try
        {
            return await SaveSessionAsync(gameId, saved, startedUtc, activeUtc);
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not save a checkpoint of the session for {gameId}", ex);
            return saved;
        }
    }

    private async Task<PlaySession?> SaveAndAnnounceAsync(Guid gameId, PlaySession? existing, DateTime startedUtc, DateTime endedUtc)
    {
        try
        {
            var saved = await SaveSessionAsync(gameId, existing, startedUtc, endedUtc);
            AppLog.Info($"Saved the session for {gameId} ({(endedUtc - startedUtc).TotalSeconds:0} s)");
            SessionSaved?.Invoke(this, gameId);
            return saved;
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not save the session for {gameId}", ex);
            throw;
        }
    }

    /// <summary>The folder whose programs count as the game running. Null when it is unknown or too wide to mean anything.</summary>
    public static string? WatchFolder(Game game)
    {
        var folder = !string.IsNullOrWhiteSpace(game.InstallPath) && Directory.Exists(game.InstallPath)
            ? game.InstallPath
            : (string.IsNullOrWhiteSpace(game.ExecutablePath) ? null : Path.GetDirectoryName(game.ExecutablePath));
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            var full = Path.GetFullPath(folder);
            var root = Path.GetPathRoot(full);
            return string.Equals(full.TrimEnd('\\', '/'), root?.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase) ? null : full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    public static bool IsUnder(string path, string folder)
    {
        var root = Path.GetFullPath(folder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    private async Task TrackAsync(Guid gameId, Process? started, string? folder, DateTime startedUtc)
    {
        var launched = started is not null;
        var seenInFolder = false;
        var ranLong = false;
        var lastActive = startedUtc;
        var notUnder = new HashSet<int>();
        PlaySession? saved = null;
        var savedSinceLastActive = false;
        var lastCheckpoint = startedUtc;
        AppLog.Info($"Timing game {gameId}: own program {(launched ? "started" : "none (Steam starts it)")}, watching {folder ?? "nothing"}");

        try
        {
            while (true)
            {
                var active = false;
                if (started is not null && IsAlive(started, ref lastActive))
                {
                    active = true;
                    if (DateTime.UtcNow - startedUtc > Grace)
                    {
                        ranLong = true;
                    }
                }

                if (!active && folder is not null && AnyRunningUnder(folder, notUnder))
                {
                    active = true;
                    seenInFolder = true;
                }

                var now = DateTime.UtcNow;
                if (active)
                {
                    lastActive = now;
                    savedSinceLastActive = false;
                    if (now - lastCheckpoint >= Checkpoint)
                    {
                        lastCheckpoint = now;
                        saved = await CheckpointAsync(gameId, saved, startedUtc, lastActive);
                    }
                }
                else
                {
                    // Until the game itself has shown up, a program that started and quickly ended may be a launcher
                    // handing over, so we keep waiting for it, up to StartWait.
                    var settled = seenInFolder || ranLong;
                    if (settled && !savedSinceLastActive)
                    {
                        // The game has closed: save now so the numbers update at once. If it comes back within the
                        // grace time (a restart), the same session is extended.
                        saved = await SaveAndAnnounceAsync(gameId, saved, startedUtc, lastActive);
                        savedSinceLastActive = true;
                    }

                    if (settled ? now - lastActive > Grace : now - startedUtc > StartWait)
                    {
                        break;
                    }
                }

                await Task.Delay(Poll);
            }
        }
        finally
        {
            started?.Dispose();
        }

        AppLog.Info($"Timing ended for {gameId}: game seen in its folder {seenInFolder}, own program ran long {ranLong}, lasted {(lastActive - startedUtc).TotalSeconds:0} s");

        // A program that started but never turned into a running game still leaves a (short) session.
        if ((launched || seenInFolder) && !savedSinceLastActive)
        {
            await SaveAndAnnounceAsync(gameId, saved, startedUtc, lastActive);
        }
    }

    private static bool IsAlive(Process process, ref DateTime lastActive)
    {
        try
        {
            if (!process.HasExited)
            {
                return true;
            }

            var exit = process.ExitTime.ToUniversalTime();
            if (exit > lastActive)
            {
                lastActive = exit;
            }

            return false;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }

    private static bool AnyRunningUnder(string folder, HashSet<int> notUnder)
    {
        var found = false;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (found || notUnder.Contains(p.Id))
                {
                    continue;
                }

                var path = ProcessPaths.TryGet(p);
                if (path is null)
                {
                    // Could not be read this time; try again on the next look instead of ruling it out for good.
                    continue;
                }

                if (IsUnder(path, folder))
                {
                    found = true;
                }
                else
                {
                    notUnder.Add(p.Id);
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or ArgumentException)
            {
                // A process that ended while we looked is simply skipped.
            }
            finally
            {
                p.Dispose();
            }
        }

        return found;
    }
}
