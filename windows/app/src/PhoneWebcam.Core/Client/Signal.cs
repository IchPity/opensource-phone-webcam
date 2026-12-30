namespace PhoneWebcam.Core.Client;

/// <summary>Wakes up a loop that waits for something to change.</summary>
internal sealed class Signal
{
    private volatile TaskCompletionSource _next = Create();

    /// <summary>Completes with the next change. Fetch it first and look at the data then, so that no change gets lost.</summary>
    public Task Next => _next.Task;

    public void Set() => Interlocked.Exchange(ref _next, Create()).TrySetResult();

    /// <summary>Waits for a change, but not longer than allowed.</summary>
    public static async Task WaitAsync(Task next, TimeSpan patience)
    {
        using var isOver = new CancellationTokenSource();
        await Task.WhenAny(next, Task.Delay(patience, isOver.Token)).ConfigureAwait(false);
        await isOver.CancelAsync().ConfigureAwait(false);
    }

    private static TaskCompletionSource Create() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
