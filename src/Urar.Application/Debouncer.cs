namespace Urar.Application;

/// <summary>
/// Waits a short time after each call so quick bursts (typing) act once. Only the latest call gets true.
/// </summary>
public sealed class Debouncer(TimeSpan delay)
{
    private CancellationTokenSource? _latest;

    /// <summary>True when no newer call arrived during the delay.</summary>
    public async Task<bool> WaitAsync()
    {
        _latest?.Cancel();
        var mine = _latest = new CancellationTokenSource();
        try
        {
            await Task.Delay(delay, mine.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Drops a pending call, so it gets false.</summary>
    public void Cancel() => _latest?.Cancel();
}
