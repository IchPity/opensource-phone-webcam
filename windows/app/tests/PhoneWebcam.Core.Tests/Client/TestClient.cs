using System.Collections.Concurrent;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Simulator;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Core.Tests.Client;

/// <summary>A complete client with short waiting times, which writes down the pictures it shows.</summary>
internal sealed class TestClient : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly ConcurrentQueue<ClientState> _history = [];

    public TestClient(string folder, Func<ClientSetup, ClientSetup>? change = null)
    {
        var setup = new ClientSetup
        {
            DataFolder = folder,
            PipeName = $"PhoneWebcam.Tests.{Guid.NewGuid():N}",

            // The tests must not find the real phones of this PC.
            AdbPort = 0,
            AdbFolders = [],

            // There is no such DLL, so the tests never show a camera to other programs.
            CameraClassId = Guid.NewGuid().ToString("B"),
            CameraGrace = TimeSpan.FromMilliseconds(500),
            SearchPause = TimeSpan.FromMilliseconds(500),
            Limits = new SessionLimits { Silence = TimeSpan.FromSeconds(3), PingInterval = TimeSpan.FromMilliseconds(200) },
        };
        PipeName = setup.PipeName;
        Client = new WebcamClient(change?.Invoke(setup) ?? setup);
        Client.StateChanged += _history.Enqueue;
        Client.PictureReady += (in picture) => LastPicture = (FrameCode.Read(picture.Data, picture.Width, picture.Height, picture.Stride), picture.Width, picture.Height);
    }

    /// <summary>Where the virtual camera would ask for pictures.</summary>
    public string PipeName { get; }

    public WebcamClient Client { get; }

    public ClientState State => Client.State;

    /// <summary>The number that is painted into the last picture, and its size.</summary>
    public (ushort? Number, int Width, int Height) LastPicture { get; private set; }

    /// <summary>The phases the user interface has seen, without repetitions. Very short ones may be missing.</summary>
    public IReadOnlyList<ConnectionPhase> Phases =>
        [.. _history.Select(state => state.Connection.Phase).Aggregate(new List<ConnectionPhase>(), (phases, phase) =>
        {
            if (phases.Count == 0 || phases[^1] != phase)
            {
                phases.Add(phase);
            }

            return phases;
        })];

    /// <returns>The state in which this was the case. By now there may already be a newer one.</returns>
    public Task<ClientState> ReachesAsync(ConnectionPhase phase) => ReachesAsync(state => state.Connection.Phase == phase, phase.ToString());

    /// <inheritdoc cref="ReachesAsync(ConnectionPhase)"/>
    /// <param name="condition">Has to stay true until somebody changes something, because this only looks now and then.</param>
    public async Task<ClientState> ReachesAsync(Func<ClientState, bool> condition, string what)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (true)
        {
            var state = State;
            if (condition(state))
            {
                return state;
            }

            Assert.False(patience.IsCancellationRequested, $"Never reached: {what}. Now: {state.Connection}");
            await Task.Delay(10);
        }
    }

    /// <summary>Connects to a phone that does not know this PC yet.</summary>
    public async Task PairAsync(SimulatedPhone phone)
    {
        Assert.True(Client.ConnectToAddress($"127.0.0.1:{phone.Port}"));
        await ReachesAsync(ConnectionPhase.Pairing);
        Client.AnswerPairing(State.Pairing!, codesMatch: true);
        await ReachesAsync(ConnectionPhase.Connected);
    }

    public async Task StartAndPairAsync(SimulatedPhone phone)
    {
        await Client.StartAsync();
        await PairAsync(phone);
    }

    public ValueTask DisposeAsync() => Client.DisposeAsync();
}
