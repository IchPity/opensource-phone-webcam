using System.Windows.Threading;

namespace PhoneWebcam.App.ViewModels;

/// <summary>The thread and the clock of the user interface. Tests replace both.</summary>
public sealed class UiThread(Action<Action> post, TimeProvider time)
{
    public static UiThread For(Dispatcher dispatcher) =>
        new(action => dispatcher.BeginInvoke(action), TimeProvider.System);

    public DateTimeOffset Now => time.GetUtcNow();

    public void Post(Action action) => post(action);

    /// <summary>A timer that is not running yet. Start it with <see cref="ITimer.Change"/>.</summary>
    public ITimer CreateTimer(Action elapsed) =>
        time.CreateTimer(_ => post(elapsed), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
}
