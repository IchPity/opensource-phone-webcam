using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Simulator.Sound;

/// <summary>Makes up the sound of the simulated phone. Nothing here ever listens to a real microphone.</summary>
/// <param name="tone">Frequency of a steady tone in hertz. Null for something like a voice, with a beep once per second.</param>
internal sealed class Voice(double? tone)
{
    public const double ToneLoudness = 0.25;
    public const double BeepFrequency = 1000;

    private const double BeepLoudness = 0.5;
    private const double VoiceLoudness = 0.12;
    private const double Pitch = 120;
    private const double SyllablesPerSecond = 3.7;
    private const int Harmonics = 12;

    private double _phase;

    /// <param name="time">Of the first sample, in microseconds.</param>
    /// <param name="clap">When the last beep started, on the same clock.</param>
    public void Speak(Span<short> samples, long time, long clap)
    {
        for (var i = 0; i < samples.Length; i++)
        {
            var now = time + (i * 1e6 / SoundBlock.Rate);
            var value = tone is { } frequency ? Sine(frequency) * ToneLoudness : Talk(now, (now - clap) / Clapper.Duration);
            samples[i] = (short)Math.Round(value * short.MaxValue);
        }
    }

    /// <param name="clapAge">In lengths of a beep.</param>
    private double Talk(double now, double clapAge)
    {
        if (clapAge is >= 0 and < 1)
        {
            return Math.Sin(clapAge * Clapper.Duration / 1e6 * 2 * Math.PI * BeepFrequency) * BeepLoudness;
        }

        var seconds = now / 1e6;
        var fundamental = Sine(Pitch * (1 + (0.1 * Math.Sin(seconds * 2.1))));
        var value = fundamental;
        for (var harmonic = 2; harmonic <= Harmonics; harmonic++)
        {
            value += Math.Sin(_phase * harmonic) / harmonic;
        }

        // Syllables, with a pause for breath now and then.
        var syllable = Math.Max(0, Math.Sin(seconds * SyllablesPerSecond * 2 * Math.PI));
        return value * syllable * (seconds % 4 < 3 ? VoiceLoudness : 0);
    }

    private double Sine(double frequency)
    {
        _phase = (_phase + (2 * Math.PI * frequency / SoundBlock.Rate)) % (2 * Math.PI);
        return Math.Sin(_phase);
    }
}
