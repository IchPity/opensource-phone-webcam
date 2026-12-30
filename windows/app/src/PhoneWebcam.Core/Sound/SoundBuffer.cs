using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Sound;

/// <summary>
/// Holds the sound between the network, which delivers it in bursts, and the audio device, which wants it evenly.
/// Every sample is played a fixed time after its capture, the delay. It is long enough for the worst bursts of the last seconds,
/// and for the picture not to be left behind. The clocks of phone, PC and audio device all run at slightly different speeds.
/// The buffer makes up for that by playing a tiny bit faster or slower, which nobody can hear.
/// All times are in microseconds on the clock of this PC.
/// </summary>
internal sealed class SoundBuffer
{
    /// <summary>A power of two, more than a second.</summary>
    private const int Capacity = 65_536;

    /// <summary>In samples. After a longer pause, everything starts from the beginning.</summary>
    private const int LongestGap = SoundBlock.Rate / 2;

    /// <summary>Samples in which the sound gets silent and loud again around a gap, so that it does not click.</summary>
    private const int Fade = SoundBlock.Rate / 200;

    /// <summary>The interpolation needs this many samples after the current one.</summary>
    private const int LookAhead = 2;

    /// <summary>For small delays that nobody has seen coming.</summary>
    private const long Margin = 5_000;

    /// <summary>Whoever is so slow has worse problems.</summary>
    private const long LongestDelay = 400_000;

    /// <summary>A block cannot be older than this, or come from the future. Its time must be wrong then.</summary>
    private const long LongestJourney = 10_000_000;

    /// <summary>If the delay is wrong by more, the sound jumps to the right place.</summary>
    private const double LongestError = SoundBlock.Rate * 0.08;

    /// <summary>Seconds in which a smaller error disappears for the most part.</summary>
    private const double CorrectionTime = 4;

    /// <summary>One percent is a sixth of a semitone.</summary>
    private const double FastestCorrection = 0.004;

    private readonly Lock _gate = new();
    private readonly float[] _samples = new float[Capacity];
    private readonly DelayMeter _delays = new();

    /// <summary>Whether there is any sound. The fields below only make sense then.</summary>
    private bool _isOpen;

    /// <summary>The place after the newest sample. Places count on without holes, even if the microphone starts again.</summary>
    private long _end;

    /// <summary>What the phone should call the next sample.</summary>
    private long _nextPosition;

    /// <summary>When the sample at place 0 was captured, smoothed.</summary>
    private double _origin;

    /// <summary>Where to read next, between two samples.</summary>
    private double _place;
    private double _speed = 1;
    private double _loudness;

    /// <summary>From the moment of reading to the end of what is read, as it will come out of the device.</summary>
    private long _ahead;
    private long? _pictureDelay;

    /// <summary>From the capture to the audio device. Null while no sound is playing.</summary>
    public long? Delay { get; private set; }

    /// <summary>How old the pictures are when they are shown. The sound does not come earlier. Null without pictures.</summary>
    public long? PictureDelay
    {
        set
        {
            lock (_gate)
            {
                _pictureDelay = value;
            }
        }
    }

    /// <summary>How old the sound has to be when it is played.</summary>
    private long TargetDelay => Math.Min(Math.Max(_delays.Longest + _ahead + Margin, _pictureDelay ?? 0), LongestDelay);

    /// <param name="captureTime">Null if it is unknown.</param>
    public void Write(SoundBlock block, long? captureTime, long now)
    {
        lock (_gate)
        {
            var age = now - captureTime;
            var time = age is > -LongestJourney and < LongestJourney ? captureTime!.Value : now - DurationOf(block.Length);
            var gap = _isOpen ? GapBefore(block, time) : LongestGap + 1;
            if (gap > LongestGap)
            {
                Open(time);
                gap = 0;
            }

            if (gap > 0 || _end == 0)
            {
                Skip((int)gap);
                Append(block.Samples, fadesIn: true);
            }
            else
            {
                Append(block.Samples, fadesIn: false);
            }

            _nextPosition = block.Position + block.Length;

            // Single times are off by some milliseconds.
            var origin = time - DurationOf(_end - block.Length);
            _origin = Math.Abs(origin - _origin) > 50_000 ? origin : _origin + ((origin - _origin) / 64);
            _delays.Add(now - (long)_origin - DurationOf(_end - block.Length), now);
        }
    }

    /// <summary>Ends the sound within a few milliseconds and forgets the rest, because somebody has switched off the microphone.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _end = Math.Min(_end, (long)_place + Fade);
            _nextPosition = -1;
        }
    }

    /// <summary>Fetches the next piece for the audio device. Silence if there is nothing.</summary>
    /// <param name="playTime">When the first sample comes out of the device.</param>
    public void Read(Span<float> output, long playTime, long now)
    {
        lock (_gate)
        {
            _ahead = Math.Max(playTime + DurationOf(output.Length) - now, _ahead - 100);
            if (!_isOpen)
            {
                output.Clear();
                return;
            }

            var goal = (playTime - TargetDelay - _origin) * SoundBlock.Rate / 1e6;
            var error = _place - goal;
            var isLost = Math.Abs(error) > LongestError;
            var correction = Math.Clamp(-error / (SoundBlock.Rate * CorrectionTime), -FastestCorrection, FastestCorrection);
            _speed += (1 + correction - _speed) / 8;
            var step = 1f / Fade;
            for (var i = 0; i < output.Length; i++)
            {
                if (_loudness <= 0 && (isLost || _place + LookAhead >= _end))
                {
                    // Nobody hears a jump in the silence.
                    _place = Math.Max(goal + i, _end - Capacity + 1);
                    isLost = false;
                }

                var rest = isLost ? 0 : (_end - LookAhead - _place) / Fade;
                _loudness = Math.Clamp(Math.Min(rest, _loudness + step), Math.Max(0, _loudness - step), 1);
                if (_loudness <= 0)
                {
                    output[i] = 0;
                    continue;
                }

                output[i] = (float)(Interpolate() * _loudness);
                _place += _speed;
            }

            Delay = _loudness > 0 ? playTime + DurationOf(output.Length) - (long)(_origin + (_place * 1e6 / SoundBlock.Rate)) : null;
        }
    }

    private static long DurationOf(long samples) => samples * 1_000_000 / SoundBlock.Rate;
}
