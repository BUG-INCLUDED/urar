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

    /// <summary>Sessions shorter than this are not recorded.</summary>
    public static readonly TimeSpan MinimumSession = TimeSpan.FromMinutes(1);

    /// <summary>Adds one finished play session to the game's totals and keeps the session itself, for statistics.</summary>
    public async Task RecordSessionAsync(Guid gameId, DateTime startedUtc, DateTime endedUtc)
    {
        // A game that closes within a minute was a misclick or a crash, not play.
        if (endedUtc - startedUtc < MinimumSession)
        {
            return;
        }

        var game = await games.GetAsync(gameId);
        if (game is null)
        {
            return;
        }

        var session = PlaySession.Start(gameId, startedUtc);
        session.End(endedUtc);
        game.RecordSession(session);
        await games.UpdateAsync(game);
        if (sessions is not null)
        {
            await sessions.AddAsync([session]);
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
        var seen = started is not null;
        var lastActive = startedUtc;
        var notUnder = new HashSet<int>();

        try
        {
            while (true)
            {
                var active = false;
                if (started is not null && IsAlive(started, ref lastActive))
                {
                    active = true;
                }

                if (!active && folder is not null && AnyRunningUnder(folder, notUnder))
                {
                    active = true;
                    seen = true;
                }

                var now = DateTime.UtcNow;
                if (active)
                {
                    lastActive = now;
                }
                else if (seen ? now - lastActive > Grace : now - startedUtc > StartWait)
                {
                    break;
                }

                await Task.Delay(Poll);
            }
        }
        finally
        {
            started?.Dispose();
        }

        // A game that never showed up leaves no session. One that did ends when its last program ended.
        if (seen)
        {
            await RecordSessionAsync(gameId, startedUtc, lastActive);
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

                var path = p.MainModule?.FileName;
                if (path is not null && IsUnder(path, folder))
                {
                    found = true;
                }
                else
                {
                    notUnder.Add(p.Id);
                }
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                // A protected process cannot be inspected; it is not the game.
                notUnder.Add(p.Id);
            }
            finally
            {
                p.Dispose();
            }
        }

        return found;
    }
}
