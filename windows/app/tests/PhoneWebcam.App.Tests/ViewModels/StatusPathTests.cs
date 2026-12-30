using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class StatusPathTests
{
    private readonly TestApp _app = new(DemoStates.LiveInProgram);

    private StatusPath Path => _app.Model.Path;

    [Fact]
    public void Tells_phone_link_picture_and_program_at_a_glance()
    {
        _app.Model.OnPictureShown();

        Assert.Equal("Phone: Pixel 8, By cable, battery 81%", Path.Phone.Description);
        Assert.Equal("Picture: Live, HD, 30 fps", Path.Picture.Description);
        Assert.Equal("Programs: 1 program, uses the camera", Path.Programs.Description);
        Assert.Equal(Link.Usb, Path.Link);
        Assert.True(Path.IsInUse);

        _app.Client.Show(DemoStates.LiveOverWiFi with { VirtualCamera = new(VirtualCameraState.Running, 2) });

        Assert.Equal("Phone: Pixel 8, Over Wi-Fi, battery 64%", Path.Phone.Description);
        Assert.Equal("Programs: 2 programs, use the camera", Path.Programs.Description);
        Assert.Equal(Link.WiFi, Path.Link);
    }

    [Fact]
    public void Without_a_phone_nothing_looks_connected()
    {
        _app.Client.Show(DemoStates.FirstStart);

        Assert.Equal("No phone", Path.Phone.Title);
        Assert.Equal("No picture", Path.Picture.Title);
        Assert.Null(Path.Link);
        Assert.All([Path.Phone, Path.Picture, Path.Programs], station => Assert.Equal(StationState.Off, station.State));
    }

    [Fact]
    public void Camera_that_is_off_because_nobody_looks_is_no_problem()
    {
        _app.Model.SetPreviewVisible(false);
        _app.Client.Show(DemoStates.Live with { Connection = DemoStates.Live.Connection with { Phase = ConnectionPhase.Connected } });

        Assert.Equal("Picture: Ready, Camera is off", Path.Picture.Description);
        Assert.False(_app.Client.IsPreviewVisible);
    }

    [Fact]
    public void Details_are_shown_in_everyday_units()
    {
        _app.Client.Show(DemoStates.LiveOverWiFi);

        Assert.Equal(new PictureDetails("1280 × 720", "29.4", "5.9 Mbit/s", "112 ms", "9 ms", "14"), _app.Model.Details);
    }
}
