using System.ComponentModel;
using System.Diagnostics;
using Urar.Application.Games;
using Urar.Domain.Games;
using Urar.Domain.Sessions;

namespace Urar.Data;

public sealed class GameLauncher(IGameRepository games) : IGameLauncher
{
    public Task<LaunchResult> LaunchAsync(Game game, CancellationToken ct = default)
    {
        if ((string.IsNullOrWhiteSpace(game.ExecutablePath) || !File.Exists(game.ExecutablePath))
            && game.SourceStore == SourceStore.Steam && !string.IsNullOrWhiteSpace(game.SourceId))
        {
            // No program of its own was found, so hand the game to Steam. Playtime is not tracked this way.
            try
            {
                Process.Start(new ProcessStartInfo { FileName = $"steam://rungameid/{game.SourceId}", UseShellExecute = true });
                return Task.FromResult(new LaunchResult(true, null, null));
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

        return Task.FromResult(new LaunchResult(true, null, TrackAsync(game.Id, process, DateTime.UtcNow)));
    }

    /// <summary>Adds one finished play session to the game's playtime, launch count and last played date.</summary>
    public async Task RecordSessionAsync(Guid gameId, DateTime startedUtc, DateTime endedUtc)
    {
        var game = await games.GetAsync(gameId);
        if (game is null)
        {
            return;
        }

        var session = PlaySession.Start(gameId, startedUtc);
        session.End(endedUtc);
        game.RecordSession(session);
        await games.UpdateAsync(game);
    }

    private async Task TrackAsync(Guid gameId, Process process, DateTime startedUtc)
    {
        try
        {
            await process.WaitForExitAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // The process vanished; the time up to now still counts.
        }
        finally
        {
            process.Dispose();
        }

        await RecordSessionAsync(gameId, startedUtc, DateTime.UtcNow);
    }
}
