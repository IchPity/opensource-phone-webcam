using System.Collections.Concurrent;
using System.Diagnostics;
using PhoneWebcam.Core.Tests.Camera;
using PhoneWebcam.Core.Tests.Video;
using PhoneWebcam.Simulator;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Core.Tests.Client;

/// <summary>The whole way from the simulated phone to the user interface.</summary>
public sealed class ClientTests : IDisposable
{
    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();
    private readonly TemporaryFolder _otherPhoneFolder = new();

    public void Dispose()
    {
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
        _otherPhoneFolder.Dispose();
    }

    [Fact]
    public async Task First_connection_pairs_and_shows_pictures()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.Client.StartAsync();
        pc.Client.SetPreviewVisible(true);

        Assert.True(pc.Client.ConnectToAddress($"127.0.0.1:{phone.Port}"));
        await pc.ReachesAsync(ConnectionPhase.Pairing);
        var prompt = pc.State.Pairing!;
        Assert.True(prompt.ConfirmHere);
        Assert.Equal(("Simulated Phone", Link.WiFi), (prompt.PhoneName, prompt.Link));
        pc.Client.AnswerPairing(prompt, codesMatch: true);
        await pc.ReachesAsync(ConnectionPhase.Streaming);

        Assert.Null(pc.State.Pairing);
        Assert.Equal(3, pc.State.Cameras.Count);
        Assert.True(pc.State.HasOrientationSensor);
        Assert.Equal((1280, 720), (pc.State.Settings!.Width, pc.State.Settings.Height));
        var known = Assert.Single(pc.State.Phones);
        Assert.Equal(("Simulated Phone", true), (known.Name, known.IsPaired));
        Assert.Equal(known.Id, pc.State.Connection.PhoneId);

        await pc.ReachesAsync(state => state.Statistics is { LatencyMs: not null, RoundTripMs: not null }, "statistics with latency");
        await pc.ReachesAsync(_ => pc.LastPicture.Number > 0, "a picture with a number");
        Assert.Equal((1280, 720), (pc.LastPicture.Width, pc.LastPicture.Height));

        // Every phase comes once and in this order, so nothing flickers.
        ConnectionPhase[] order =
            [ConnectionPhase.Disconnected, ConnectionPhase.Connecting, ConnectionPhase.Pairing, ConnectionPhase.Connected, ConnectionPhase.Streaming];
        Assert.Equal(order.Where(pc.Phases.Contains), pc.Phases);
    }

    [Fact]
    public async Task An_answer_to_another_question_does_not_count()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.Client.StartAsync();
        pc.Client.ConnectToAddress($"127.0.0.1:{phone.Port}");
        await pc.ReachesAsync(ConnectionPhase.Pairing);
        var prompt = pc.State.Pairing!;

        pc.Client.AnswerPairing(prompt with { Code = prompt.Code == "000000" ? "000001" : "000000" }, codesMatch: true);

        Assert.Equal(prompt, pc.State.Pairing);
        Assert.Empty(pc.State.Phones);
        pc.Client.AnswerPairing(prompt, codesMatch: false);
        await pc.ReachesAsync(state => state.Connection.Problem == ConnectionProblem.PairingRejected, "a rejected pairing");
        Assert.Empty(pc.State.Phones);
    }

    [Fact]
    public async Task A_paired_phone_comes_back_by_itself_after_a_restart()
    {
        await using var phone = StartPhone();
        await using (var pc = new TestClient(_pcFolder.Path))
        {
            await pc.StartAndPairAsync(phone);
        }

        await using var again = new TestClient(_pcFolder.Path);
        await again.Client.StartAsync();

        await again.ReachesAsync(ConnectionPhase.Connected);
        Assert.DoesNotContain(ConnectionPhase.Pairing, again.Phases);
        Assert.Equal(1, phone.PairedPcCount);
    }

    [Fact]
    public async Task A_broken_connection_is_repaired_and_keeps_the_controls()
    {
        await using var phone = StartPhoneOnQuietPort();
        await using var pc = new TestClient(_pcFolder.Path);
        pc.Client.SetPreviewVisible(true);
        await pc.StartAndPairAsync(phone);
        await pc.ReachesAsync(ConnectionPhase.Streaming);

        phone.Vanish();
        var lost = await pc.ReachesAsync(ConnectionPhase.Reconnecting);
        Assert.Equal(ConnectionProblem.LinkLost, lost.Connection.Problem);
        Assert.NotEmpty(lost.Cameras);
        Assert.NotNull(lost.Settings);
        Assert.Null(lost.PhoneStatus);

        phone.SwitchOn();
        var back = await pc.ReachesAsync(ConnectionPhase.Streaming);
        Assert.Null(back.Connection.Problem);
    }

    [Fact]
    public async Task A_phone_that_was_switched_off_comes_back_by_itself()
    {
        await using var phone = StartPhoneOnQuietPort();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);

        phone.SwitchOff();
        var off = await pc.ReachesAsync(state => state.Connection.Problem == ConnectionProblem.SwitchedOff, "a phone that is switched off");
        Assert.Equal(ConnectionPhase.Disconnected, off.Connection.Phase);

        phone.SwitchOn();
        await pc.ReachesAsync(ConnectionPhase.Connected);
    }

    [Fact]
    public async Task The_camera_only_runs_while_somebody_looks()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);
        Assert.False(phone.Status.Streaming);

        pc.Client.SetPreviewVisible(true);
        await pc.ReachesAsync(state => state.PhoneStatus!.Streaming, "a running camera");
        pc.Client.SetPreviewVisible(false);
        await pc.ReachesAsync(state => !state.PhoneStatus!.Streaming, "a stopped camera");

        pc.Client.ChangeOptions(pc.State.Options with { OnDemand = false });
        Assert.False(pc.State.Options.OnDemand);
        await pc.ReachesAsync(state => state.PhoneStatus!.Streaming, "a camera that always runs");
    }

    [Fact]
    public async Task A_program_that_uses_the_camera_gets_the_pictures_of_the_phone()
    {
        var originals = new ConcurrentDictionary<uint, byte[]>();
        await using var phone = StartPhone();
        phone.PictureTaken += (number, picture) =>
        {
            originals[number] = picture.ToArray();
            originals.TryRemove(number - 60, out _);
        };
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);
        await using var camera = await TestCamera.OpenAsync(pc.PipeName);
        camera.IsInUse = false;
        Assert.Equal(Answer.NoPicture, (await camera.AskAsync(0, 0)).Status);
        Assert.False(phone.Status.Streaming);

        // Opening the camera in a program starts the camera of the phone.
        camera.IsInUse = true;
        var last = 0L;
        var pictures = new List<ushort>();
        while (pictures.Count < 10)
        {
            var answer = await camera.AskAsync(last, 1000);
            if (answer.Status != Answer.Frame)
            {
                continue;
            }

            Assert.Equal((1280, 720), (answer.Width, answer.Height));

            // The clocks of the two differ by days, and each has its own unit.
            Assert.InRange(Stopwatch.GetElapsedTime(answer.Time), TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(10));
            var number = FrameCode.Read(answer.Picture, answer.Width, answer.Height, answer.Stride);
            Assert.True(number is not null, "The picture is damaged");
            Assert.InRange(Quality.Psnr(originals[number.Value], answer.Picture), 35, 100);
            pictures.Add(number.Value);
            last = answer.Sequence;
        }

        Assert.Equal(pictures.Distinct().Order(), pictures);
        Assert.Equal(1, pc.State.VirtualCamera.Viewers);

        // Closing it stops the camera of the phone.
        await camera.DisposeAsync();
        await pc.ReachesAsync(state => state.VirtualCamera.Viewers == 0 && !state.PhoneStatus!.Streaming, "a stopped camera");
    }

    [Fact]
    public async Task Settings_come_back_from_the_phone()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        pc.Client.SetPreviewVisible(true);
        await pc.StartAndPairAsync(phone);

        pc.Client.ChangeSettings(new SettingsChange { Width = 1920, Height = 1080, Zoom = 100, Framing = Framing.Blur });

        await pc.ReachesAsync(state => state.Settings is { Width: 1920, Height: 1080, Zoom: 8, Framing: Framing.Blur }, "the new settings");
        await pc.ReachesAsync(_ => pc.LastPicture is { Number: not null, Width: 1920, Height: 1080 }, "a picture in the new size");
        phone.Change(new SettingsChange { Mirror = true });
        await pc.ReachesAsync(state => state.Settings!.Mirror, "a change on the phone");
    }

    [Fact]
    public async Task Whoever_disconnects_stays_disconnected()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);
        var id = pc.State.Connection.PhoneId;

        pc.Client.Disconnect();

        Assert.Equal((ConnectionPhase.Disconnected, id), (pc.State.Connection.Phase, pc.State.Connection.PhoneId));
        await pc.ReachesAsync(_ => phone.ConnectedPc is null, "a phone without a PC");
        await StaysDisconnectedAsync(pc);
        Assert.Equal(1, phone.PairedPcCount);
        pc.Client.Connect(id!);
        await pc.ReachesAsync(ConnectionPhase.Connected);
    }

    [Fact]
    public async Task Whoever_is_disconnected_by_the_phone_stays_disconnected()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);

        phone.Disconnect();

        await pc.ReachesAsync(state => state.Connection.Problem == ConnectionProblem.DisconnectedByPhone, "a phone that does not want to");
        await StaysDisconnectedAsync(pc);
        Assert.Equal(ConnectionProblem.DisconnectedByPhone, pc.State.Connection.Problem);
    }

    [Fact]
    public async Task Forgetting_works_from_both_sides()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);
        pc.Client.ForgetPhone(pc.State.Connection.PhoneId!);
        await pc.ReachesAsync(state => state.Phones.Count == 0 && phone.PairedPcCount == 0, "a forgotten phone and a forgotten PC");

        await pc.PairAsync(phone);
        phone.ForgetPcs();
        await pc.ReachesAsync(state => state.Phones.Count == 0 && state.Connection.Problem == ConnectionProblem.Unpaired, "a phone that has forgotten the PC");
    }

    [Fact]
    public async Task A_qr_code_is_good_for_one_phone()
    {
        await using var phone = StartPhone();
        await using var otherPhone = new SimulatedPhone(new PhoneOptions(_otherPhoneFolder.Path) { Port = 0 });
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.Client.StartAsync();
        pc.Client.CreateInvitation();
        var text = pc.State.Invitation!.Text;
        Assert.True(phone.Scan(text));
        Assert.True(otherPhone.Scan(text));

        pc.Client.ConnectToAddress($"127.0.0.1:{phone.Port}");
        await pc.ReachesAsync(ConnectionPhase.Connected);
        Assert.DoesNotContain(ConnectionPhase.Pairing, pc.Phases);
        Assert.Null(pc.State.Invitation);

        // The second one has to show a code like any other phone.
        pc.Client.ConnectToAddress($"127.0.0.1:{otherPhone.Port}");
        await pc.ReachesAsync(ConnectionPhase.Pairing);
        Assert.Single(pc.State.Phones);
    }

    [Fact]
    public async Task Whoever_opens_the_camera_later_does_not_see_the_past()
    {
        await using var phone = StartPhone();
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.StartAndPairAsync(phone);
        pc.Client.SetPreviewVisible(true);
        await pc.ReachesAsync(_ => pc.LastPicture.Number > 0, "a picture");

        pc.Client.SetPreviewVisible(false);
        await pc.ReachesAsync(_ => !phone.Status.Streaming, "a phone that has closed its camera");

        await using var camera = await TestCamera.OpenAsync(pc.PipeName);
        var answer = await camera.AskAsync(0, 0);
        Assert.Equal(Answer.NoPicture, answer.Status);

        // The phone needs a moment to open its camera again, and one request does not wait that long.
        for (var i = 0; i < 30 && answer.Status == Answer.NoPicture; i++)
        {
            answer = await camera.AskAsync(0, 1000);
        }

        Assert.Equal(Answer.Frame, answer.Status);
    }

    [Fact]
    public async Task Nobody_at_an_address_is_a_problem()
    {
        await using var pc = new TestClient(_pcFolder.Path);
        await pc.Client.StartAsync();
        Assert.False(pc.Client.ConnectToAddress("my phone"));

        // Port 9 is reserved for throwing data away, and nobody does that any more.
        Assert.True(pc.Client.ConnectToAddress("127.0.0.1:9"));
        await pc.ReachesAsync(state => state.Connection is { Phase: ConnectionPhase.Disconnected, Problem: ConnectionProblem.Unreachable }, "nobody there");
    }

    /// <summary>Longer than several pauses between two attempts.</summary>
    private static async Task StaysDisconnectedAsync(TestClient pc)
    {
        var end = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (DateTime.UtcNow < end)
        {
            Assert.Equal(ConnectionPhase.Disconnected, pc.State.Connection.Phase);
            await Task.Delay(20);
        }
    }

    private SimulatedPhone StartPhone() => new(new PhoneOptions(_phoneFolder.Path) { Port = 0 });

    /// <summary>Windows only gives out the ports above 49152 by itself, so nobody takes this one while the phone is off.</summary>
    private SimulatedPhone StartPhoneOnQuietPort()
    {
        while (true)
        {
            try
            {
                return new SimulatedPhone(new PhoneOptions(_phoneFolder.Path) { Port = Random.Shared.Next(20_000, 40_000) });
            }
            catch (IOException)
            {
                // Taken by another program.
            }
        }
    }
}
