using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace PhoneWebcam.App.Tests;

/// <summary>
/// The user interface thread of all tests. It runs on a desktop of its own, like the lock screen does,
/// so that no window shows up on the screen or takes away the keyboard while the tests run.
/// </summary>
internal static partial class Wpf
{
    private const uint AllAccess = 0x1FF;
    private const uint ApartmentThreaded = 2;

    private static readonly Lazy<Dispatcher> Thread = new(Start);

    public static async Task Run(Func<Task> test) => await await Thread.Value.InvokeAsync(test);

    public static Task Run(Action test) => Thread.Value.InvokeAsync(test).Task;

    /// <summary>Lets everything happen that is already on its way: bindings, layout, drawing.</summary>
    public static async Task Settle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);

    private static Dispatcher Start()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                MoveToOwnDesktop();
                new App().InitializeComponent();
                started.SetResult(Dispatcher.CurrentDispatcher);
                Dispatcher.Run();
            }
            catch (Exception exception)
            {
                started.TrySetException(exception);
            }
        })
        {
            IsBackground = true,
            Name = "User interface",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.GetAwaiter().GetResult();
    }

    private static void MoveToOwnDesktop()
    {
        // COM keeps an invisible window on every STA thread, and a thread with a window cannot move.
        CoUninitialize();
        var desktop = CreateDesktop("PhoneWebcamTests", 0, 0, 0, AllAccess, 0);
        if (desktop == 0 || !SetThreadDesktop(desktop))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        Marshal.ThrowExceptionForHR(CoInitializeEx(0, ApartmentThreaded));
    }

    [LibraryImport("user32.dll", EntryPoint = "CreateDesktopW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateDesktop(string name, nint device, nint mode, uint flags, uint access, nint security);

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadDesktop(nint desktop);

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint kind);

    [LibraryImport("ole32.dll")]
    private static partial void CoUninitialize();
}
