using System.Diagnostics;

namespace PhoneWebcam.Core.Protocol;

/// <summary>Estimates the clock of the phone from the answers to pings.</summary>
internal sealed class PhoneClock
{
    // Long enough to contain a sample without waiting time, short enough that the clocks do not drift apart.
    private const int Window = 16;

    private static readonly long LongestRoundTrip = (long)TimeSpan.FromSeconds(10).TotalMicroseconds;

    private readonly Queue<(long RoundTrip, long Offset)> _samples = new();

    /// <summary>Monotonic time of this PC in microseconds.</summary>
    public static long Now => Stopwatch.GetElapsedTime(0).Ticks / TimeSpan.TicksPerMicrosecond;

    public double? RoundTripMs { get; private set; }

    /// <summary>Clock of the phone minus clock of this PC in microseconds. Null until the first answer.</summary>
    public long? Offset { get; private set; }

    public void Add(Pong pong, long now)
    {
        var roundTrip = now - pong.Time;
        if (roundTrip < 0 || roundTrip > LongestRoundTrip)
        {
            return;
        }

        if (_samples.Count == Window)
        {
            _samples.Dequeue();
        }

        _samples.Enqueue((roundTrip, pong.Received + roundTrip / 2 - now));
        Offset = _samples.MinBy(sample => sample.RoundTrip).Offset;
        RoundTripMs = roundTrip / 1000.0;
    }
}
