using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class MicrophoneTests
{
    private readonly TestApp _app = new(DemoStates.Live);

    private MicrophoneViewModel Microphone => _app.Model.Microphone;

    public static TheoryData<ClientState, string> Sentences => new()
    {
        { DemoStates.With(VirtualMicrophoneState.NotInstalled), "The phone can be your microphone too." },
        { DemoStates.With(VirtualMicrophoneState.RestartNeeded), "Restart Windows once, then it is ready." },
        { DemoStates.With(VirtualMicrophoneState.Failed), "The driver for the microphone does not work." },
        { DemoStates.With(MicrophoneState.Off), "Now switch on the microphone on the phone." },
        { DemoStates.With(MicrophoneState.Ready), "Pick “CABLE Output” as the microphone in your program." },
        { DemoStates.With(MicrophoneState.On), "Pick “CABLE Output” as the microphone in your program." },
        { DemoStates.With(MicrophoneState.Silenced), "Silent: the phone needs its microphone itself right now." },
        { DemoStates.With(MicrophoneState.Failed), "Does not start. Switch it on again on the phone." },
        { DemoStates.LiveInProgram, "A program is listening" },
        { DemoStates.LiveInProgram with { VirtualMicrophone = DemoStates.VirtualMicrophone with { Listeners = 3 } }, "3 programs are listening" },
        { DemoStates.LiveInProgram with { PhoneStatus = null }, "Waiting for the phone" },
        { DemoStates.LiveInProgram with { Options = new() { Microphone = false } }, "Off. Programs hear nothing from the phone." },
    };

    [Theory]
    [MemberData(nameof(Sentences), DisableDiscoveryEnumeration = true)]
    public void Says_what_to_do_next(ClientState state, string sentence)
    {
        _app.Client.Show(state);

        Assert.Equal(sentence, Microphone.Text);
    }

    [Fact]
    public void Without_a_driver_there_is_only_the_setup()
    {
        Assert.True(Microphone.NeedsSetup);

        _app.Client.Show(DemoStates.With(MicrophoneState.Off));

        Assert.False(Microphone.NeedsSetup);
    }

    [Fact]
    public void Stays_away_as_long_as_nobody_knows_whether_there_is_a_driver()
    {
        _app.Client.Show(DemoStates.With(VirtualMicrophoneState.Unknown));

        Assert.False(Microphone.IsKnown);
    }

    [Fact]
    public void Switching_it_off_silences_it()
    {
        _app.Client.Show(DemoStates.LiveInProgram);
        Assert.True(Microphone.IsLive);

        Microphone.IsOn.Value = false;

        Assert.False(_app.Client.State.Options.Microphone);
        Assert.False(Microphone.IsLive);
        Assert.Equal(0, Microphone.ReadLevel());
    }

    [Theory]
    [InlineData(0, 0, "0%")]
    [InlineData(0.25, 0.25, "25%")]
    [InlineData(0.5, 1, "100%")]
    [InlineData(1, 4, "400%")]
    public void The_middle_of_the_slider_is_the_unchanged_loudness(double position, double volume, string text)
    {
        Microphone.VolumePosition = position;

        Assert.Equal(volume, _app.Client.State.Options.MicrophoneVolume);
        Assert.Equal(text, Microphone.VolumeText);
        Assert.Equal(position, Microphone.VolumePosition, 0.001);
    }

    [Fact]
    public void Options_that_belong_together_do_not_overwrite_each_other()
    {
        Microphone.VolumePosition = 1;
        Microphone.IsOn.Value = false;
        _app.Model.Settings.WorksOnDemand = false;

        Assert.Equal(new ClientOptions { Microphone = false, MicrophoneVolume = 4, OnDemand = false }, _app.Client.State.Options);
    }
}
