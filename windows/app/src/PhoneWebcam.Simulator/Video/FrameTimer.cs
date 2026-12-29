using Microsoft.Win32.SafeHandles;
using Windows.Win32;

namespace PhoneWebcam.Simulator.Video;

/// <summary>Waits as exactly as a camera delivers its pictures. The usual timers of Windows are off by up to 16 milliseconds.</summary>
internal sealed unsafe class FrameTimer : IDisposable
{
    private const uint AllAccess = 0x1F0003;

    private readonly SafeFileHandle _timer = SimulatorNative.CreateWaitableTimerEx(
        null, null, SimulatorNative.CREATE_WAITABLE_TIMER_HIGH_RESOLUTION, AllAccess);

    public void Wait(TimeSpan time)
    {
        // A negative time counts from now on.
        if (time > TimeSpan.Zero && SimulatorNative.SetWaitableTimer(_timer, -time.Ticks, 0, null, null, false))
        {
            SimulatorNative.WaitForSingleObject(_timer, SimulatorNative.INFINITE);
        }
    }

    public void Dispose() => _timer.Dispose();
}
