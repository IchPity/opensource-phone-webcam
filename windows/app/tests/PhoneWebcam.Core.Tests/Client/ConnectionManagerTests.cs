using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Video;
using PhoneWebcam.Simulator;

namespace PhoneWebcam.Core.Tests.Client;

/// <summary>What only goes wrong when two things happen at the same moment, so that the manager has to be held up for it.</summary>
public sealed class ConnectionManagerTests : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TemporaryFolder _firstFolder = new();
    private readonly TemporaryFolder _secondFolder = new();
    private readonly TemporaryFolder _pcFolder = new();

    public void Dispose()
    {
        _firstFolder.Dispose();
        _secondFolder.Dispose();
        _pcFolder.Dispose();
    }

    [Fact]
    public async Task Only_the_phone_that_says_so_is_forgotten()
    {
        await using var first = new SimulatedPhone(new PhoneOptions(_firstFolder.Path) { Port = 0 });
        await using var second = new SimulatedPhone(new PhoneOptions(_secondFolder.Path) { Port = 0 });
        var log = new Log(_pcFolder.Path);
        using var settings = new SettingsStore(_pcFolder.Path, log);
        using var identity = DeviceIdentity.LoadOrCreate(_pcFolder.Path);
        using var isFree = new ManualResetEventSlim(initialState: true);
        using var isHeld = new ManualResetEventSlim();
        ConnectionManager? manager = null;
        var directory = new PhoneDirectory(settings, () => manager?.Wake());

        // The manager asks this question again and again, so it can be held up here.
        var cameraUse = new CameraUse(() => true, Hold, TimeSpan.Zero);
        manager = new ConnectionManager(
            new LinkContext(new ClientSetup(), new PictureHub(), directory, log, () => manager?.Wake(), () => { }),
            cameraUse,
            () => new ClientOptions(),
            () => null,
            () => { });
        manager.Start(Task.FromResult(identity));
        var secondPhone = await PairAsync(second);
        var firstPhone = await PairAsync(first);

        // The first phone says good-bye, and before the manager gets to it, the user picks the second one.
        isFree.Reset();
        manager.Wake();
        Assert.True(isHeld.Wait(Patience, TestContext.Current.CancellationToken));
        var link = manager.Current!;
        first.ForgetPcs();
        Assert.Equal(ConnectionProblem.Unpaired, await link.Completion.WaitAsync(Patience, TestContext.Current.CancellationToken));
        manager.Connect(directory.Find(secondPhone)!);
        isFree.Set();

        await ReachesAsync(() => IsConnectedTo(secondPhone));
        Assert.True(directory.IsPaired(secondPhone));
        Assert.False(directory.IsPaired(firstPhone));
        await manager.StopAsync();

        bool Hold()
        {
            if (!isFree.IsSet)
            {
                isHeld.Set();
                isFree.Wait(Patience);
            }

            return false;
        }

        async Task<byte[]> PairAsync(SimulatedPhone phone)
        {
            manager.Connect(NetworkRoute.Parse($"127.0.0.1:{phone.Port}")!);
            await ReachesAsync(() => manager.Current?.Route.Address == $"127.0.0.1:{phone.Port}" && manager.Current.State.Pairing is not null);
            manager.Current!.AnswerPairing(codesMatch: true);
            await ReachesAsync(() => manager.Current is { State.IsEstablished: true });
            return manager.Current!.State.Phone!.Fingerprint;
        }

        bool IsConnectedTo(byte[] fingerprint) =>
            manager.Current is { State: { IsEstablished: true, Phone: { } phone } } && phone.Fingerprint.AsSpan().SequenceEqual(fingerprint);
    }

    private static async Task ReachesAsync(Func<bool> condition)
    {
        using var patience = new CancellationTokenSource(Patience);
        while (!condition())
        {
            await Task.Delay(10, patience.Token);
        }
    }
}
