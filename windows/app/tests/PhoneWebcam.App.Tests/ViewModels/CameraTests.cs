using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class CameraTests
{
    private readonly TestApp _app = new(DemoStates.Live);

    private CameraViewModel Camera => _app.Model.Camera;

    private StreamSettings Settings => _app.Client.State.Settings!;

    [Fact]
    public void Offers_nothing_a_simple_camera_cannot_do()
    {
        _app.Client.Show(DemoStates.SimpleCamera);

        Assert.False(Camera.Cameras.HasAlternatives);
        Assert.False(Camera.CanChangeQuality);
        Assert.False(Camera.CanZoom);
        Assert.False(Camera.CanChangeExposure);
        Assert.False(Camera.HasTorch);
    }

    [Fact]
    public void Switches_between_all_cameras_of_the_phone()
    {
        Assert.Equal(["Normal", "Wide", "Tele", "Selfie"], Camera.Cameras.Items.Select(item => item.Name));
        Assert.True(Camera.Cameras.Items[0].IsSelected);

        Camera.Cameras.Items[1].IsSelected = true;
        Answer();

        Assert.Equal("2", Settings.Camera);
        Assert.False(Camera.HasTorch);
        Assert.Equal([false, true, false, false], Camera.Cameras.Items.Select(item => item.IsSelected));
    }

    [Fact]
    public void Cameras_of_the_same_kind_are_numbered()
    {
        var cameras = DemoStates.Cameras.Append(DemoStates.Cameras[2] with { Id = "4" }).ToList();
        _app.Client.Show(DemoStates.Live with { Cameras = cameras });

        Assert.Equal(["Normal", "Wide", "Tele 1", "Selfie", "Tele 2"], Camera.Cameras.Items.Select(item => item.Name));
    }

    [Fact]
    public void Keeps_the_frame_rate_as_close_as_the_new_size_allows()
    {
        Camera.Cameras.Items[1].IsSelected = true;
        Camera.FrameRates.Items[^1].IsSelected = true;
        Answer();
        Assert.Equal((720, 60), (Settings.Height, Settings.Fps));

        Camera.Sizes.Items[1].IsSelected = true;
        Answer();

        Assert.Equal((1080, 30), (Settings.Height, Settings.Fps));
        Assert.Equal("Full HD, 30 fps", Camera.QualityText);
        Assert.Equal(["24", "30"], Camera.FrameRates.Items.Select(item => item.Name));
    }

    [Fact]
    public void Same_way_on_the_slider_zooms_by_the_same_factor()
    {
        Assert.Equal(Math.Log2(0.6), Camera.ZoomMinimum);
        Assert.Equal(3, Camera.ZoomMaximum);

        Camera.ZoomPosition = 1;
        Answer();
        Assert.Equal(2, Settings.Zoom);
        Assert.Equal("2.0x", Camera.ZoomText);

        Camera.ResetZoom.Execute(null);
        Answer();
        Assert.Equal(1, Settings.Zoom);
        Assert.False(Camera.IsZoomed);
    }

    [Fact]
    public void Brightness_moves_in_the_steps_of_the_camera()
    {
        Camera.ExposurePosition = 0.7;
        Answer();

        Assert.Equal(4.0 / 6, Settings.Exposure, 6);
        Assert.Equal("+0.7", Camera.ExposureText);

        Camera.ResetExposure.Execute(null);
        Assert.Equal("0", Camera.ExposureText);
    }

    [Fact]
    public void Switches_reach_the_phone()
    {
        Camera.Torch.Value = true;
        Camera.Mirror.Value = true;
        Camera.IsFocusLocked = true;
        Answer();

        Assert.True(Settings.Torch);
        Assert.True(Settings.Mirror);
        Assert.Equal(Focus.Locked, Settings.Focus);
    }

    private void Answer() => _app.Time.Advance(FakeWebcamClient.AnswerTime + RemoteValue<int>.SendInterval);
}
