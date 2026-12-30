using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Client;

/// <summary>What only goes wrong when two things happen at the same moment, so that the manager has to be held up for it.</summary>
public sealed class ConnectionManagerTests : IAsyncDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TemporaryFolder _firstFolder = new();
    private readonly TemporaryFolder _secondFolder = new();
    private readonly TemporaryFolder _pcFolder = new();
    private readonly ManualResetEventSlim _isFree = new();
    private readonly ManualResetEventSlim _isHeld = new();
    private readonly SettingsStore _settings;
    private readonly DeviceIdentity _identity;
    private readonly PhoneDirectory _directory;
    private readonly ConnectionManager _manager;
    private volatile string? _heldAddress;

    public ConnectionManagerTests()
    {
        var log = new Log(_pcFolder.Path);
        _settings = new SettingsStore(_pcFolder.Path, log);
        _identity = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        _directory = new PhoneDirectory(_settings, Wake);
        _manager = new ConnectionManager(
            new LinkContext(new ClientSetup(), new PictureHub(), _directory, log, Wake, () => { }),
            new CameraUse(() => true, IsCameraInUse, TimeSpan.Zero),
            () => new ClientOptions(),
            () => null,
            () => { });
        _manager.Start(Task.FromResult(_identity));

        void Wake() => _manager?.Wake();
    }

    public async ValueTask DisposeAsync()
    {
        _isFree.Set();
        await _manager.StopAsync();
        _settings.Dispose();
        _identity.Dispose();
        _isFree.Dispose();
        _isHeld.Dispose();
        _firstFolder.Dispose();
        _secondFolder.Dispose();
        _pcFolder.Dispose();
    }

    [Fact]
    public async Task Only_the_phone_that_says_so_is_forgotten()
    {
        await using var first = new SimulatedPhone(new PhoneOptions(_firstFolder.Path) { Port = 0 });
        await using var second = new SimulatedPhone(new PhoneOptions(_secondFolder.Path) { Port = 0 });
        await PairAsync(second);
        await PairAsync(first);

        // The first phone says good-bye, and before the manager gets to it, the user picks the second one.
        Hold(first);
        _manager.Wake();
        Assert.True(_isHeld.Wait(Patience, TestContext.Current.CancellationToken));
        var link = _manager.Current!;
        first.ForgetPcs();
        Assert.Equal(ConnectionProblem.Unpaired, await link.Completion.WaitAsync(Patience, TestContext.Current.CancellationToken));
        _manager.Connect(_directory.Find(second.Fingerprint)!);
        _isFree.Set();

        await ReachesAsync(() => _manager.Current is { State: { IsEstablished: true, Phone: { } phone } } && phone.Fingerprint.SequenceEqual(second.Fingerprint));
        Assert.True(_directory.IsPaired(second.Fingerprint));
        Assert.False(_directory.IsPaired(first.Fingerprint));
    }

    [Fact]
    public async Task A_phone_can_be_removed_as_soon_as_it_is_in_the_list()
    {
        await using var first = new SimulatedPhone(new PhoneOptions(_firstFolder.Path) { Port = 0 });
        await using var second = new SimulatedPhone(new PhoneOptions(_secondFolder.Path) { Port = 0 });
        await PairAsync(first);

        // The second phone is connected before the manager gets to look at it.
        Hold(second);
        await PairAsync(second);
        Assert.True(_isHeld.IsSet);

        // Whoever sees a connection also has to see to which phone.
        var (connection, _) = _manager.Describe();
        Assert.Equal(connection.PhoneId is null, connection.Phase == ConnectionPhase.Connecting);
        var phone = _directory.Find(second.Fingerprint)!;
        _manager.Abandon(phone);
        _directory.Forget(phone);
        _isFree.Set();

        await ReachesAsync(() => second.PairedPcCount == 0 && second.ConnectedPc is null);
        await ReachesAsync(() => _manager.Describe().Connection.Phase == ConnectionPhase.Disconnected);
        Assert.True(_directory.IsPaired(first.Fingerprint));
    }

    private static async Task ReachesAsync(Func<bool> condition)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!condition())
        {
            await Task.Delay(10, patience.Token);
        }
    }

    private async Task PairAsync(SimulatedPhone phone)
    {
        var route = NetworkRoute.Parse($"127.0.0.1:{phone.Port}")!;
        _manager.Connect(route);
        await ReachesAsync(() => _manager.Current is { State.Pairing: not null } link && link.Route.Address == route.Address);
        _manager.Current!.AnswerPairing(codesMatch: true);
        await ReachesAsync(() => _manager.Current is { State.IsEstablished: true });
    }

    /// <summary>The manager gets stuck as soon as it looks at a connection to this phone.</summary>
    private void Hold(SimulatedPhone phone) => _heldAddress = $"127.0.0.1:{phone.Port}";

    /// <summary>The manager asks this again and again, always on its own thread.</summary>
    private bool IsCameraInUse()
    {
        if (_heldAddress is { } address && _manager.Current?.Route.Address == address)
        {
            _isHeld.Set();
            _isFree.Wait(Patience);
        }

        return false;
    }
}
