namespace PhoneWebcam.Simulator.Sound;

/// <summary>
/// Like the clapper of a film crew: once per second the picture turns white and a beep starts at exactly the same time.
/// Whoever records both can measure how well sound and picture fit together.
/// </summary>
internal sealed class Clapper
{
    /// <summary>How long the light and the beep last, in microseconds.</summary>
    public const long Duration = 100_000;

    private const long Second = 1_000_000;

    private readonly Lock _gate = new();
    private long _last = long.MinValue / 2;

    /// <summary>When the light went on the last time.</summary>
    public long Last
    {
        get
        {
            lock (_gate)
            {
                return _last;
            }
        }
    }

    /// <summary>Has to be called for each picture. The first one of a second switches the light on.</summary>
    /// <param name="time">When the picture is taken, in microseconds on any clock.</param>
    public bool IsLit(long time)
    {
        lock (_gate)
        {
            if (time / Second != _last / Second)
            {
                _last = time;
            }

            return time - _last < Duration;
        }
    }
}
