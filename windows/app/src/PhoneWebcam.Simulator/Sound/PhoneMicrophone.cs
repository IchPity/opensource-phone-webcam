using System.Runtime.InteropServices;
using PhoneWebcam.Core;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Simulator.Sound;

/// <summary>The open microphone. Sends its sound to one PC on a thread of its own until it is stopped.</summary>
/// <param name="isSilenced">Whether Android only delivers silence, for example during a phone call.</param>
/// <param name="hasCamera">Whether the camera runs. It works the clapper then.</param>
internal sealed class PhoneMicrophone(PcConnection pc, double? tone, Clapper clapper, Func<bool> isSilenced, Func<bool> hasCamera)
{
    private const int BlockLength = SoundBlock.Rate / 50;
    private const long BlockTime = 20_000;

    // Half a second. More would only arrive late.
    private const int MaxWaiting = 25;

    private readonly Lock _gate = new();
    private bool _isStopped;

    public void Start() => new Thread(Run) { Name = "Microphone", IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();

    /// <summary>When this returns, no further sound leaves the phone.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            _isStopped = true;
        }
    }

    private void Run()
    {
        using var timer = new FrameTimer();
        var voice = new Voice(tone);
        var samples = new short[BlockLength];
        var time = PhoneClock.Now;
        for (long position = 0; ; position += BlockLength, time += BlockTime)
        {
            // A block is complete when its last sample has been recorded.
            timer.Wait(TimeSpan.FromMicroseconds(time + BlockTime - PhoneClock.Now));
            if (!hasCamera())
            {
                clapper.IsLit(time);
            }

            voice.Speak(samples, time, clapper.Last);
            if (isSilenced())
            {
                samples.AsSpan().Clear();
            }

            lock (_gate)
            {
                if (_isStopped)
                {
                    return;
                }

                if (pc.Waiting < MaxWaiting)
                {
                    pc.Send(new SoundBlock(position, time + SimulatedPhone.ClockOffset, MemoryMarshal.AsBytes(samples.AsSpan()).ToArray()));
                }
            }
        }
    }
}
