using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Core.Tests.Session;

/// <summary>A PC that writes down what it learns.</summary>
internal sealed class TestPc : ISessionListener
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private readonly VideoReceiver _video;

    public TestPc(int port, SessionTarget target, DeviceIdentity identity, Log log, SessionLimits? limits = null, bool isPaired = false)
    {
        IsPaired = isPaired;
        _video = new VideoReceiver(new PicturePool(), log);
        Session = new PhoneSession(target, identity, "TEST-PC", limits ?? new SessionLimits(), this, log);
        Ended = RunAsync(port);
    }

    public PhoneSession Session { get; }

    public Task<ConnectionProblem?> Ended { get; }

    public bool IsPaired { get; private set; }

    public string? Code { get; private set; }

    public PhoneStatus? State { get; private set; }

    /// <summary>The numbers that are painted into the decoded pictures.</summary>
    public ConcurrentQueue<ushort?> Pictures { get; } = [];

    /// <summary>Position, capture time on the clock of this PC, and samples.</summary>
    public ConcurrentQueue<(long Position, long? Time, short[] Samples)> Sounds { get; } = [];

    public async Task Reaches(Func<bool> condition, bool evenAfterTheEnd = false)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!condition())
        {
            Assert.False(Ended.IsCompleted && !evenAfterTheEnd, $"The connection has ended: {(Ended.IsCompleted ? Ended.Result : null)}");
            await Task.Delay(10, patience.Token);
        }
    }

    bool ISessionListener.IsPaired(byte[] fingerprint) => IsPaired;

    void ISessionListener.OnGreeting(PhoneInfo phone)
    {
    }

    void ISessionListener.OnPairingCode(string code) => Code = code;

    void ISessionListener.OnPaired(PhoneInfo phone) => IsPaired = true;

    void ISessionListener.OnPhoneState(Capabilities capabilities, StreamSettings settings, PhoneStatus status) => State = status;

    void ISessionListener.OnVideo(VideoFrame frame, long? captureTime)
    {
        var picture = _video.Receive(frame, captureTime ?? 0);
        Pictures.Enqueue(picture is null ? null : FrameCode.Read(picture.Bytes, picture.Width, picture.Height, picture.Width));
        picture?.Release();
    }

    void ISessionListener.OnSound(SoundBlock sound, long? captureTime) => Sounds.Enqueue((sound.Position, captureTime, sound.Samples.ToArray()));

    private async Task<ConnectionProblem?> RunAsync(int port)
    {
        using var client = new TcpClient { NoDelay = true };
        await client.ConnectAsync(IPAddress.Loopback, port);
        using (_video)
        {
            return await Session.RunAsync(client.GetStream());
        }
    }
}
