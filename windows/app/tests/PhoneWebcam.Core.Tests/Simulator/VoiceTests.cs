using PhoneWebcam.Simulator.Sound;

namespace PhoneWebcam.Core.Tests.Simulator;

public class VoiceTests
{
    [Fact]
    public void The_beep_starts_exactly_with_the_light()
    {
        var clapper = new Clapper();
        const long Picture = 5_010_000;
        Assert.True(clapper.IsLit(Picture));
        Assert.True(clapper.IsLit(Picture + Clapper.Duration - 1));
        Assert.False(clapper.IsLit(Picture + Clapper.Duration));
        Assert.True(clapper.IsLit(6_000_000));
        Assert.Equal(6_000_000, clapper.Last);

        // 20 ms of sound that start 10 ms before the light.
        var samples = new short[960];
        new Voice(null).Speak(samples, Picture - 10_000, Picture);

        // A quarter of a wave of 1000 Hz after the start, the beep is at its loudest.
        Assert.Equal(short.MaxValue / 2, samples[480 + 12], tolerance: 1);
        Assert.Equal(-short.MaxValue / 2, samples[480 + 36], tolerance: 1);
        Assert.InRange(samples[..480].Max(), 0, short.MaxValue / 4);
    }

    [Fact]
    public void A_steady_tone_has_no_seams()
    {
        var samples = new short[4800];
        var voice = new Voice(100);
        for (var i = 0; i < 10; i++)
        {
            voice.Speak(samples.AsSpan(i * 480, 480), i * 10_000, 0);
        }

        // 100 Hz rise by at most 1.3 percent of their loudness from sample to sample.
        var steps = samples.Zip(samples.Skip(1), (first, second) => Math.Abs(second - first));
        Assert.InRange(steps.Max(), 0, short.MaxValue * Voice.ToneLoudness * 0.0135);
    }
}
