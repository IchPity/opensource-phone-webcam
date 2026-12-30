using System.Runtime.InteropServices;

namespace PhoneWebcam.App.Platform;

/// <summary>Lets the program run only once for each signed in user. Starting it again shows the window of the first one.</summary>
public sealed partial class SingleInstance : IDisposable
{
    private const uint AnyProcess = uint.MaxValue;

    /// <summary>A program that is just ending needs less time than this.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly Mutex _running;
    private readonly EventWaitHandle _asked;
    private readonly EventWaitHandle _answered;
    private RegisteredWaitHandle? _listening;

    private SingleInstance(string name)
    {
        _running = new Mutex(false, $@"Local\{name}.Running");
        _asked = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Asked");
        _answered = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Answered");
    }

    /// <param name="showOther">Show the window of the program that is already running.</param>
    /// <returns>Null if the program is already running. Has to be disposed on the same thread.</returns>
    public static SingleInstance? Start(string name, bool showOther)
    {
        var instance = new SingleInstance(name);
        if (instance.IsFirst(showOther))
        {
            return instance;
        }

        instance.Close();
        return null;
    }

    /// <summary>Calls back on another thread each time the program is started again.</summary>
    public void Listen(Action startedAgain) =>
        _listening = ThreadPool.RegisterWaitForSingleObject(_asked, (_, _) =>
        {
            startedAgain();
            _answered.Set();
        }, null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _listening?.Unregister(null);
        _running.ReleaseMutex();
        Close();
    }

    private bool IsFirst(bool showOther)
    {
        if (Wait([_running], TimeSpan.Zero) == 0)
        {
            return true;
        }

        if (!showOther)
        {
            return false;
        }

        // Only a program that the user has just started may bring a window to the front, and it can pass this on.
        AllowSetForegroundWindow(AnyProcess);
        _answered.Reset();
        _asked.Set();

        // If nobody answers because the other one is ending, this one takes its place.
        return Wait([_running, _answered], Patience) == 0;
    }

    private static int Wait(WaitHandle[] handles, TimeSpan patience)
    {
        try
        {
            return WaitHandle.WaitAny(handles, patience);
        }
        catch (AbandonedMutexException)
        {
            // The other one has crashed. The mutex belongs to this one now.
            return 0;
        }
    }

    private void Close()
    {
        _running.Dispose();
        _asked.Dispose();
        _answered.Dispose();
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint process);
}
