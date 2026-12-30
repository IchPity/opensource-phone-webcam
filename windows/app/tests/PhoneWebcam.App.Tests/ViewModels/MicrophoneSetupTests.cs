using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class MicrophoneSetupTests
{
    private static readonly TimeSpan DownloadTime = TimeSpan.FromSeconds(2.5);

    private readonly TestApp _app = new(DemoStates.Live);

    private MicrophoneSetupViewModel Setup => _app.Model.MicrophoneSetup;

    [Fact]
    public void Opens_with_an_explanation_and_starts_nothing()
    {
        _app.Model.ShowMicrophone.Execute(null);
        Wait(DownloadTime);

        Assert.Equal(Page.Microphone, _app.Model.Page);
        Assert.Equal(MicrophoneSetupStep.Offer, Setup.Step);
    }

    [Fact]
    public void Leads_from_the_download_over_the_setup_to_the_microphone()
    {
        Setup.Install.Execute(null);
        Wait(DownloadTime / 2);
        Assert.Equal(MicrophoneSetupStep.Downloading, Setup.Step);
        Assert.InRange(Setup.Progress, 0.3, 0.9);

        Wait(DownloadTime / 2);
        Assert.Equal(MicrophoneSetupStep.Running, Setup.Step);

        Wait(FakeWebcamClient.SetupTime);
        Assert.Equal(MicrophoneSetupStep.Done, Setup.Step);
        Assert.Contains("CABLE Output (VB-Audio Virtual Cable)", Setup.PickText);
    }

    [Theory]
    [InlineData(VirtualMicrophoneState.NotInstalled, MicrophoneSetupStep.Cancelled)]
    [InlineData(VirtualMicrophoneState.RestartNeeded, MicrophoneSetupStep.RestartNeeded)]
    [InlineData(VirtualMicrophoneState.Failed, MicrophoneSetupStep.Broken)]
    public void Every_result_has_its_own_screen(VirtualMicrophoneState result, MicrophoneSetupStep step)
    {
        Install(new(result));

        Assert.Equal(step, Setup.Step);
        Assert.Equal(result != VirtualMicrophoneState.RestartNeeded, Setup.CanInstall);
    }

    [Fact]
    public void Setup_that_cannot_be_downloaded_offers_another_way()
    {
        Install(null);

        Assert.Equal(MicrophoneSetupStep.Failed, Setup.Step);
        Setup.OpenMakerPage.Execute(null);
        Assert.Equal([MicrophoneSetupViewModel.MakerPage], _app.Desktop.Opened);

        Install(DemoStates.VirtualMicrophone);
        Assert.Equal(MicrophoneSetupStep.Done, Setup.Step);
    }

    [Fact]
    public async Task Download_can_be_cancelled()
    {
        Setup.Install.Execute(null);
        Wait(DownloadTime / 2);
        var hasEnded = new TaskCompletionSource();
        Setup.PropertyChanged += (_, _) => _ = Setup.Step == MicrophoneSetupStep.Offer && hasEnded.TrySetResult();

        Setup.Cancel.Execute(null);

        await hasEnded.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Wait(DownloadTime + FakeWebcamClient.SetupTime);

        Assert.Equal(MicrophoneSetupStep.Offer, Setup.Step);
        Assert.Equal(VirtualMicrophoneState.NotInstalled, _app.Client.State.VirtualMicrophone.State);
    }

    [Fact]
    public void Driver_that_is_found_a_moment_later_still_counts()
    {
        Install(new(VirtualMicrophoneState.NotInstalled));

        _app.Client.Show(DemoStates.With(MicrophoneState.Off));

        Assert.Equal(MicrophoneSetupStep.Done, Setup.Step);
    }

    [Fact]
    public void Old_result_is_gone_when_the_page_is_opened_again()
    {
        Install(null);

        _app.Model.ShowMicrophone.Execute(null);

        Assert.Equal(MicrophoneSetupStep.Offer, Setup.Step);
    }

    private void Install(VirtualMicrophoneStatus? result)
    {
        _app.Client.MicrophoneSetupResult = result;
        Setup.Install.Execute(null);
        Wait(DownloadTime + FakeWebcamClient.SetupTime);
    }

    /// <summary>In small steps, because each one can start the wait for the next.</summary>
    private void Wait(TimeSpan time)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += TimeSpan.FromMilliseconds(100))
        {
            _app.Time.Advance(TimeSpan.FromMilliseconds(100));
        }
    }
}
