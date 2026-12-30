using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Video;

namespace PhoneWebcam.Core.Client;

/// <summary>Counts what arrives and sums it up once per second.</summary>
internal sealed class VideoStatistics
{
    private readonly List<long> _latencies = [];
    private long _start = PhoneClock.Now;
    private int _pictures;
    private long _bytes;
    private (int Width, int Height) _size;
    private long _lost;

    public void Add(VideoFrame frame, PictureBuffer? picture, long lost)
    {
        _bytes += frame.Data.Length;
        _lost = lost;
        if (picture is not null)
        {
            _pictures++;
            _size = (picture.Width, picture.Height);
            if (picture.CaptureTime != 0)
            {
                _latencies.Add(PhoneClock.Now - picture.CaptureTime);
            }
        }
    }

    /// <summary>Returns the numbers since the last call. Null if there was no picture.</summary>
    public Statistics? Summarize(double? roundTripMs)
    {
        var now = PhoneClock.Now;
        var seconds = (now - _start) / 1_000_000.0;
        _latencies.Sort();
        var statistics = _pictures == 0 ? null : new Statistics(
            _size.Width,
            _size.Height,
            _pictures / seconds,
            _bytes * 8 / 1000.0 / seconds,

            // The estimate of the clock can be off by half a round trip, but no picture arrives before it was taken.
            _latencies.Count > 0 ? Math.Max(0, _latencies[_latencies.Count / 2] / 1000.0) : null,
            roundTripMs,
            _lost);
        (_start, _pictures, _bytes) = (now, 0, 0);
        _latencies.Clear();
        return statistics;
    }
}
