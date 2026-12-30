using System.Runtime.InteropServices;
using PhoneWebcam.Core;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Simulator;

/// <summary>What the encoder has to produce.</summary>
internal readonly record struct VideoFormat(int Width, int Height, int Fps, int Bitrate);

/// <summary>The open camera with its encoder. Sends its pictures to one PC on a thread of its own until it is stopped.</summary>
internal sealed class PhoneCamera
{
    // More pictures than this in the queue would only arrive late.
    private const int MaxWaiting = 3;

    private readonly SimulatedPhone _phone;
    private readonly PcConnection _pc;
    private readonly Queue<long> _recent = new();
    private volatile bool _isStopped;
    private volatile bool _isKeyFrameWanted = true;
    private long _dropped;

    public PhoneCamera(SimulatedPhone phone, PcConnection pc)
    {
        _phone = phone;
        _pc = pc;
        new Thread(Run) { Name = "Camera", IsBackground = true }.Start();
    }

    public long Dropped => Interlocked.Read(ref _dropped);

    /// <summary>Pictures in the last second.</summary>
    public int MeasuredFps
    {
        get
        {
            lock (_recent)
            {
                return _recent.Count(time => time > PhoneClock.Now - 1_000_000);
            }
        }
    }

    public void RequestKeyFrame() => _isKeyFrameWanted = true;

    public void Stop() => _isStopped = true;

    private void Run()
    {
        try
        {
            using var timer = new FrameTimer();
            var picture = new TestPicture();
            var start = PhoneClock.Now;
            uint sequence = 0;
            while (!_isStopped)
            {
                sequence = Record(picture, timer, start, sequence);
            }
        }
        catch (COMException exception)
        {
            _phone.OnCameraFailed(this, exception);
        }
    }

    /// <summary>Records until the format changes.</summary>
    /// <returns>The number of the next picture.</returns>
    private uint Record(TestPicture picture, FrameTimer timer, long start, uint sequence)
    {
        var (format, view) = _phone.Look();
        using var encoder = new H264Encoder(format.Width, format.Height, format.Fps, format.Bitrate);
        var pixels = new byte[PictureBuffer.SizeOf(format.Width, format.Height)];
        _isKeyFrameWanted = true;

        var next = PhoneClock.Now;
        while (!_isStopped)
        {
            timer.Wait(TimeSpan.FromMicroseconds(next - PhoneClock.Now));
            var now = PhoneClock.Now;
            next = Math.Max(next + (1_000_000 / format.Fps), now);

            var (currentFormat, currentView) = _phone.Look();
            if (currentFormat != format)
            {
                break;
            }

            view = currentView;
            var number = sequence++;
            if (_pc.Waiting >= MaxWaiting)
            {
                Interlocked.Increment(ref _dropped);
                _isKeyFrameWanted = true;
                continue;
            }

            picture.Draw(pixels, number, TimeSpan.FromMicroseconds(now - start), view, _phone.IsLit(now));
            _phone.OnPicture(number, pixels);
            var force = _isKeyFrameWanted;
            _isKeyFrameWanted = false;
            var data = encoder.Encode(pixels, force, out var isKeyFrame);
            if (!_isStopped)
            {
                _pc.Send(new VideoFrame(isKeyFrame, number, now + SimulatedPhone.ClockOffset, format.Width, format.Height, data));
                CountPicture(now);
            }
        }

        return sequence;
    }

    private void CountPicture(long time)
    {
        lock (_recent)
        {
            _recent.Enqueue(time);
            while (_recent.Peek() < time - 1_000_000)
            {
                _recent.Dequeue();
            }
        }
    }
}
