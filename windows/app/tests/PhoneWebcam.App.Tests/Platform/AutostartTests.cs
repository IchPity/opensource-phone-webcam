using Microsoft.Win32;
using PhoneWebcam.App.Platform;

namespace PhoneWebcam.App.Tests.Platform;

public sealed class AutostartTests : RegistryFixture
{
    private const string Command = "\"C:\\Program Files\\Phone Webcam\\PhoneWebcam.exe\" --background";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private Autostart Autostart => new(User, Command);

    private object? Entry
    {
        get
        {
            using var run = User.OpenSubKey(RunKey);
            return run?.GetValue("OpenSourcePhoneWebcam");
        }
    }

    [Fact]
    public void Is_off_until_the_user_switches_it_on()
    {
        Assert.False(Autostart.IsOn);
        Assert.Null(Entry);

        Autostart.IsOn = true;

        Assert.True(Autostart.IsOn);
        Assert.Equal(Command, Entry);
    }

    [Fact]
    public void Leaves_nothing_behind_when_switched_off()
    {
        Autostart.IsOn = true;

        Autostart.IsOn = false;

        Assert.False(Autostart.IsOn);
        Assert.Null(Entry);
    }

    [Fact]
    public void Respects_what_the_user_has_switched_off_in_the_task_manager()
    {
        Autostart.IsOn = true;
        using var approved = User.CreateSubKey(ApprovedKey);
        approved.SetValue("OpenSourcePhoneWebcam", new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.False(Autostart.IsOn);

        Autostart.IsOn = true;

        Assert.True(Autostart.IsOn);
        Assert.Null(approved.GetValue("OpenSourcePhoneWebcam"));
    }
}
