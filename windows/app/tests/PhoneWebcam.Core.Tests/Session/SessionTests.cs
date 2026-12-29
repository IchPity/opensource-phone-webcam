using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Core.Tests.Session;

/// <summary>The PC side of a connection against the simulated phone, over real connections.</summary>
public sealed class SessionTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly TemporaryFolder _pcFolder = new();
    private readonly TemporaryFolder _phoneFolder = new();
    private readonly DeviceIdentity _pc;

    public SessionTests() => _pc = DeviceIdentity.LoadOrCreate(_pcFolder.Path);

    public void Dispose()
    {
        _pc.Dispose();
        _pcFolder.Dispose();
        _phoneFolder.Dispose();
    }

    [Fact]
    public async Task Pairing_over_usb_needs_only_the_phone()
    {
        await using var phone = new SimulatedPhone(Options());
        var pc = Connect(phone, Link.Usb);

        await pc.Reaches(() => pc.State is not null);

        Assert.True(pc.IsPairedNow);
        Assert.Equal(6, pc.Code?.Length);
        Assert.Equal(Environment.MachineName, phone.ConnectedPc);
        pc.Session.Close(ByeReason.User);
        Assert.Null(await pc.Ended);
    }

    [Fact]
    public async Task Pairing_over_wifi_also_needs_the_pc()
    {
        await using var phone = new SimulatedPhone(Options());
        var pc = Connect(phone, Link.WiFi);
        await pc.Reaches(() => phone.ConnectedPc is not null);
        Assert.False(pc.IsPairedNow);
        Assert.Null(pc.State);

        pc.Session.AnswerPairing(codesMatch: true);

        await pc.Reaches(() => pc.State is not null);
        Assert.True(pc.IsPairedNow);
    }

    [Fact]
    public async Task Different_codes_unpair_the_phone_as_well()
    {
        await using var phone = new SimulatedPhone(Options());
        var pc = Connect(phone, Link.WiFi);
        await pc.Reaches(() => phone.ConnectedPc is not null);

        pc.Session.AnswerPairing(codesMatch: false);

        Assert.Equal(ConnectionProblem.PairingRejected, await pc.Ended);
        Assert.False(pc.IsPairedNow);
        await pc.Reaches(() => phone.PairedPcCount == 0, evenAfterTheEnd: true);
    }

    [Fact]
    public async Task Pictures_arrive_complete_and_in_order()
    {
        await using var phone = new SimulatedPhone(Options());
        var pc = Connect(phone, Link.Usb);
        pc.Session.SetVideoWanted(true);

        await pc.Reaches(() => pc.Pictures.Count >= 30);

        var numbers = pc.Pictures.Take(30).ToArray();
        Assert.Equal(Enumerable.Range(0, 30).Select(number => (ushort?)number), numbers);
        pc.Session.Close(ByeReason.User);
        Assert.Null(await pc.Ended);
    }

    private PhoneOptions Options() => new(_phoneFolder.Path) { Port = 0 };

    private TestPc Connect(SimulatedPhone phone, Link link, bool mayPair = true) =>
        new(phone, new SessionTarget(link) { MayPair = mayPair }, _pc, new Log(_pcFolder.Path));

    /// <summary>A PC that writes down what it learns.</summary>
    private sealed class TestPc : ISessionListener
    {
        private readonly H264Decoder _decoder = new(new PicturePool());

        public TestPc(SimulatedPhone phone, SessionTarget target, DeviceIdentity identity, Log log)
        {
            Session = new PhoneSession(target, identity, Environment.MachineName, new SessionLimits(), this, log);
            Ended = RunAsync(phone.Port);
        }

        public PhoneSession Session { get; }

        public Task<ConnectionProblem?> Ended { get; }

        public bool IsPairedNow { get; private set; }

        public string? Code { get; private set; }

        public PhoneStatus? State { get; private set; }

        /// <summary>The numbers that are painted into the decoded pictures.</summary>
        public ConcurrentQueue<ushort?> Pictures { get; } = [];

        public async Task Reaches(Func<bool> condition, bool evenAfterTheEnd = false)
        {
            using var patience = new CancellationTokenSource(Patience);
            while (!condition())
            {
                Assert.False(Ended.IsCompleted && !evenAfterTheEnd, $"The connection has ended: {(Ended.IsCompleted ? Ended.Result : null)}");
                await Task.Delay(10, patience.Token);
            }
        }

        public bool IsPaired(byte[] fingerprint) => IsPairedNow;

        public void OnGreeting(PhoneInfo phone)
        {
        }

        public void OnPairingCode(string code) => Code = code;

        public void OnPaired(PhoneInfo phone) => IsPairedNow = true;

        public void OnPhoneState(Capabilities capabilities, StreamSettings settings, PhoneStatus status) => State = status;

        public void OnVideo(VideoFrame frame, long? captureTime)
        {
            var picture = _decoder.Decode(frame.Data.Span, captureTime ?? 0);
            Pictures.Enqueue(picture is null ? null : FrameCode.Read(picture.Bytes, picture.Width, picture.Height, picture.Width));
            picture?.Release();
        }

        private async Task<ConnectionProblem?> RunAsync(int port)
        {
            using var client = new TcpClient { NoDelay = true };
            await client.ConnectAsync(IPAddress.Loopback, port);
            return await Session.RunAsync(client.GetStream());
        }
    }
}
