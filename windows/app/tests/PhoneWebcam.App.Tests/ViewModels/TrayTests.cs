using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class TrayTests
{
    private readonly TestApp _app = new(DemoStates.FirstStart);

    private TrayViewModel Tray => _app.Model.Tray;

    [Fact]
    public void Shows_whether_the_camera_is_on()
    {
        _app.Model.SetPreviewVisible(false);

        AssertShows(DemoStates.FirstStart, TrayState.Off, "Phone Webcam: No phone, Not connected");
        AssertShows(DemoStates.Reconnecting, TrayState.Off, "Phone Webcam: Pixel 8, Reconnecting…");
        AssertShows(DemoStates.Live, TrayState.Live, "Phone Webcam: Pixel 8, Live");
        AssertShows(
            DemoStates.Live with { Connection = DemoStates.Live.Connection with { Phase = ConnectionPhase.Connected } },
            TrayState.Ready,
            "Phone Webcam: Pixel 8, Ready");
    }

    [Fact]
    public void Connects_and_disconnects()
    {
        _app.Client.Show(DemoStates.WithRoute(RouteState.Ready));
        Assert.Equal("Connect Pixel 8", Tray.ConnectionText);

        Tray.ToggleConnection.Execute(null);
        _app.Time.Advance(FakeWebcamClient.ConnectTime);

        Assert.Equal(ConnectionPhase.Streaming, _app.Phase);
        Assert.Equal("Disconnect Pixel 8", Tray.ConnectionText);

        Tray.ToggleConnection.Execute(null);

        Assert.Equal(ConnectionPhase.Disconnected, _app.Phase);
    }

    [Fact]
    public void Offers_no_connection_without_a_known_phone()
    {
        Assert.Null(Tray.ConnectionText);

        _app.Client.Show(DemoStates.WithRoute(RouteState.Ready, isPaired: false));

        Assert.Null(Tray.ConnectionText);
    }

    [Fact]
    public void Opens_the_window_and_ends_the_program()
    {
        _app.Desktop.HideWindow();

        Tray.Open.Execute(null);
        Assert.True(_app.Desktop.IsWindowVisible);

        Tray.Exit.Execute(null);
        Assert.True(_app.Desktop.HasExited);
    }

    [Fact]
    public void A_phone_that_wants_to_be_paired_brings_the_window_back()
    {
        _app.Desktop.HideWindow();

        _app.Client.Show(DemoStates.PairingByCable);

        Assert.True(_app.Desktop.IsWindowVisible);
    }

    private void AssertShows(ClientState client, TrayState state, string tip)
    {
        _app.Client.Show(client);
        Assert.Equal((state, tip), (Tray.State, Tray.Tip));
    }
}
