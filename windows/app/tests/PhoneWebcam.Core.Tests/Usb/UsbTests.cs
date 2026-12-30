using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Tests.Client;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Usb;

/// <summary>The whole way through the cable, with a played adb server between the simulated phone and the client.</summary>
public sealed class UsbTests : IDisposable
{
    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();

    public void Dispose()
    {
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
    }

    [Theory]
    [InlineData(false, 47653)]
    [InlineData(false, 47656)] // Another app on the phone has taken the first ports.
    [InlineData(true, 47653)]
    public async Task A_phone_on_the_cable_is_found_and_sends_pictures(bool isOldServer, int phonePort)
    {
        await using var phone = StartPhone();
        await using var adb = new FakeAdbServer { IsOld = isOldServer };
        adb.Plug(phone, phonePort: phonePort);
        await using var pc = StartPc(adb);
        await pc.Client.StartAsync();

        var found = await ReachesAsync(pc, RouteState.Ready);
        Assert.Equal((isOldServer ? "" : "Simulated Phone", false, Link.Usb), (found.Name, found.IsPaired, found.Routes[0].Link));
        Assert.Equal(AdbState.Ready, pc.State.Adb);
        Assert.Equal(ConnectionPhase.Disconnected, pc.State.Connection.Phase);

        pc.Client.SetPreviewVisible(true);
        pc.Client.Connect(found.Id);
        var state = await pc.ReachesAsync(ConnectionPhase.Streaming);
        Assert.Equal((found.Id, Link.Usb), (state.Connection.PhoneId, state.Connection.Link));
        await pc.ReachesAsync(_ => pc.LastPicture.Number > 0, "a picture");
        Assert.True(Assert.Single(pc.State.Phones).IsPaired);
    }

    [Fact]
    public async Task Pairing_through_the_cable_only_needs_the_phone()
    {
        await using var phone = StartPhone(PairingAnswer.Ask);
        await using var adb = new FakeAdbServer();
        adb.Plug(phone);
        await using var pc = StartPc(adb);
        await pc.Client.StartAsync();
        pc.Client.Connect((await ReachesAsync(pc, RouteState.Ready)).Id);

        var state = await pc.ReachesAsync(state => state.Pairing is not null && phone.PairingCode is not null, "a code on both sides");
        Assert.False(state.Pairing!.ConfirmHere);
        Assert.Equal(phone.PairingCode, state.Pairing.Code);

        phone.AnswerPairing(allow: true);
        await pc.ReachesAsync(ConnectionPhase.Connected);
    }

    [Fact]
    public async Task What_is_missing_on_the_phone_is_told()
    {
        await using var phone = StartPhone();
        phone.SwitchOff();
        await using var adb = new FakeAdbServer();
        var cable = adb.Plug(phone);
        cable.State = UsbCable.NotAllowed;
        await using var pc = StartPc(adb);
        await pc.Client.StartAsync();

        var id = (await ReachesAsync(pc, RouteState.Unauthorized)).Id;
        cable.State = "offline";
        await ReachesAsync(pc, RouteState.Offline);
        cable.State = UsbCable.Allowed;
        await ReachesAsync(pc, RouteState.AppNotOn);
        phone.SwitchOn();
        var found = await ReachesAsync(pc, RouteState.Ready);
        Assert.Equal(id, found.Id);

        phone.SwitchOff();
        Assert.Equal(id, (await ReachesAsync(pc, RouteState.AppNotOn)).Id);
        cable.State = null;
        await pc.ReachesAsync(state => state.Phones.Count == 0, "an empty list");
    }

    [Fact]
    public async Task A_paired_phone_connects_when_it_is_plugged_in()
    {
        await using var phone = StartPhone();
        await using var adb = new FakeAdbServer();
        var cable = adb.Plug(phone);
        await using var pc = StartPc(adb);
        await pc.Client.StartAsync();
        pc.Client.Connect((await ReachesAsync(pc, RouteState.Ready)).Id);
        await pc.ReachesAsync(ConnectionPhase.Connected);

        cable.State = null;
        await pc.ReachesAsync(state => state.Connection.Phase == ConnectionPhase.Reconnecting && state.Phones[0].Routes.Count == 0, "a phone without its cable");
        cable.State = UsbCable.Allowed;

        var state = await pc.ReachesAsync(ConnectionPhase.Connected);
        Assert.Equal(Link.Usb, state.Connection.Link);
    }

    [Fact]
    public async Task Without_the_cable_the_connection_goes_on_over_wifi()
    {
        await using var phone = StartPhone();
        await using var adb = new FakeAdbServer();
        var cable = adb.Plug(phone);
        cable.State = null;
        await using var pc = StartPc(adb);
        await pc.StartAndPairAsync(phone);
        Assert.Equal(Link.WiFi, pc.State.Connection.Link);

        cable.State = UsbCable.Allowed;
        var id = (await ReachesAsync(pc, RouteState.Ready)).Id;
        pc.Client.Disconnect();
        pc.Client.Connect(id);
        await pc.ReachesAsync(state => state.Connection is { Phase: ConnectionPhase.Connected, Link: Link.Usb }, "USB, because it comes first");

        cable.State = null;
        await pc.ReachesAsync(state => state.Connection is { Phase: ConnectionPhase.Connected, Link: Link.WiFi }, "Wi-Fi");
    }

    [Fact]
    public async Task The_adb_server_may_come_and_go()
    {
        await using var phone = StartPhone();
        int port;
        await using (var first = new FakeAdbServer())
        {
            port = first.Port;
        }

        await using var pc = new TestClient(_pcFolder.Path, setup => setup with { AdbPort = port });
        await pc.Client.StartAsync();
        await pc.ReachesAsync(state => state.Adb == AdbState.Missing, "no server and no program to start one");

        await using (var adb = new FakeAdbServer(port))
        {
            adb.Plug(phone);
            await ReachesAsync(pc, RouteState.Ready);
            Assert.Equal(AdbState.Ready, pc.State.Adb);
        }

        await pc.ReachesAsync(state => state.Phones.Count == 0 && state.Adb == AdbState.Missing, "no server again");
    }

    [Fact]
    public async Task A_missing_adb_server_is_not_asked_without_a_rest()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        await using var pc = new TestClient(
            _pcFolder.Path, setup => setup with { AdbPort = ((IPEndPoint)listener.LocalEndpoint).Port, SearchPause = TimeSpan.FromSeconds(1) });
        await pc.Client.StartAsync();

        // Nobody answers here, which is as good as no server.
        (await listener.AcceptSocketAsync(TestContext.Current.CancellationToken)).Dispose();
        var time = Stopwatch.StartNew();
        for (var i = 0; i < 3; i++)
        {
            (await listener.AcceptSocketAsync(TestContext.Current.CancellationToken)).Dispose();
        }

        // Half of the pause each time.
        Assert.InRange(time.Elapsed.TotalSeconds, 1.2, double.MaxValue);
    }

    [Fact]
    public void Tests_do_not_know_the_real_adb()
    {
        var setup = new ClientSetup();
        Assert.Equal((0, 0), (setup.AdbPort, setup.AdbFolders.Count));
    }

    private SimulatedPhone StartPhone(PairingAnswer pairing = PairingAnswer.Allow) =>
        new(new PhoneOptions(_phoneFolder.Path) { Port = 0, Pairing = pairing });

    private TestClient StartPc(FakeAdbServer adb) => new(_pcFolder.Path, setup => setup with { AdbPort = adb.Port });

    private static async Task<Phone> ReachesAsync(TestClient pc, RouteState route) =>
        (await pc.ReachesAsync(state => state.Phones is [{ Routes: [{ Link: Link.Usb } first, ..] }] && first.State == route, $"a cable that is {route}")).Phones[0];
}
