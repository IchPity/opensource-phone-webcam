using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class AdbTests
{
    private readonly TestApp _app = new(DemoStates.AdbMissing);

    private AdbViewModel Adb => _app.Model.Adb;

    [Fact]
    public void Says_what_it_is_and_downloads_nothing_unasked()
    {
        Pass(TimeSpan.FromMinutes(1));

        Assert.True(Adb.IsNeeded);
        Assert.False(Adb.IsInstalling);
        Assert.Contains("dl.google.com", Adb.Text);
        Assert.Contains("Google’s terms", Adb.Text);
        _app.Model.ReadAdbTerms.Execute(null);
        Assert.StartsWith("https://developer.android.com/", Assert.Single(_app.Desktop.Opened));
    }

    [Fact]
    public void Is_gone_after_the_download()
    {
        Adb.Install.Execute(null);
        Assert.True(Adb.IsInstalling);

        Pass(TimeSpan.FromSeconds(1));
        Assert.InRange(Adb.Progress, 0.3, 0.7);

        Pass(TimeSpan.FromSeconds(2));
        Assert.Equal(AdbState.Ready, _app.Client.State.Adb);
        Assert.False(Adb.IsNeeded);
    }

    [Fact]
    public void Broken_adb_can_be_downloaded_again()
    {
        _app.Client.Show(DemoStates.Waiting with { Adb = AdbState.Failed });

        Assert.True(Adb.IsNeeded);
        Assert.Equal("The cable connection does not start", Adb.Title);
    }

    private void Pass(TimeSpan time)
    {
        for (var passed = TimeSpan.Zero; passed < time; passed += TimeSpan.FromMilliseconds(100))
        {
            _app.Time.Advance(TimeSpan.FromMilliseconds(100));
        }
    }
}
