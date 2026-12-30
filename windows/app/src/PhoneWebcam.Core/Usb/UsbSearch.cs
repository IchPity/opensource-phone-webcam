using System.Net.Sockets;
using System.Security.Authentication;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Usb;

/// <summary>Finds the phones on a cable, and sees whether the app is switched on there.</summary>
/// <param name="usedRoute">The connection that is in use or being made. It already shows that the phone is there.</param>
/// <param name="pause">Between two looks at a phone whose app is switched on. Everything more urgent happens in a fraction of it.</param>
/// <param name="changed">Called when <see cref="State"/> has changed.</param>
internal sealed class UsbSearch(
    AdbServer server, AdbProgram program, PhoneDirectory directory, Func<PhoneRoute?> usedRoute, TimeSpan pause, Log log, Action changed)
{
    private static readonly TimeSpan LookPatience = TimeSpan.FromSeconds(5);

    /// <summary>The user is probably just about to switch the app on.</summary>
    private readonly TimeSpan _pauseWithoutApp = pause / 5;

    /// <summary>Whoever has ended the server, such as Android Studio for an update, most likely wants to start another one.</summary>
    private readonly TimeSpan _courtesy = pause / 3;
    private readonly TimeSpan _retryPause = pause / 2;

    private readonly CancellationTokenSource _stopping = new();
    private readonly Signal _woken = new();
    private readonly Signal _devicesChanged = new();
    private volatile IReadOnlyList<AdbDevice> _devices = [];
    private Task _running = Task.CompletedTask;

    /// <summary>What is known about a device.</summary>
    /// <param name="Next">When it is time to look again.</param>
    private sealed record Look(AdbDevice Device, Sighting Sighting, long Next);

    public AdbState State { get; private set; } = AdbState.Unknown;

    private static long Now => Environment.TickCount64;

    public void Start(Task<DeviceIdentity> identity) =>
        _running = Task.WhenAll(Task.Run(WatchAsync), Task.Run(() => LookAsync(identity)));

    /// <summary>Has to be called when adb has been installed.</summary>
    public void Wake() => _woken.Set();

    public async Task StopAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        Wake();
        _devicesChanged.Set();
        await _running.ConfigureAwait(false);
    }

    /// <summary>Follows the list of the adb server, and starts a server if there is none.</summary>
    private async Task WatchAsync()
    {
        var hasStartedServer = false;
        while (!_stopping.IsCancellationRequested)
        {
            var next = _woken.Next;
            var rest = TimeSpan.Zero;
            try
            {
                await foreach (var devices in server.WatchAsync(_stopping.Token).ConfigureAwait(false))
                {
                    hasStartedServer = false;
                    Report(AdbState.Ready);
                    SetDevices(devices);
                }
            }
            catch (Exception exception) when (exception is IOException or SocketException)
            {
                SetDevices([]);
                if (State == AdbState.Ready)
                {
                    Report(AdbState.Unknown);
                    rest = _courtesy;
                }
                else if (program.Find() is not { } file)
                {
                    Report(AdbState.Missing);
                    rest = _retryPause;
                }
                else if (hasStartedServer || !await StartServerAsync(file).ConfigureAwait(false))
                {
                    Report(AdbState.Failed);
                    hasStartedServer = false;
                    rest = _retryPause;
                }
                else
                {
                    hasStartedServer = true;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                log.Error("The search for phones on a cable failed", exception);
                rest = _retryPause;
            }

            await Signal.WaitAsync(next, rest).ConfigureAwait(false);
        }
    }

    private async Task<bool> StartServerAsync(string file)
    {
        try
        {
            return await program.StartServerAsync(file, server.Port, _stopping.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private void SetDevices(IReadOnlyList<AdbDevice> devices)
    {
        _devices = devices;
        _devicesChanged.Set();
    }

    private void Report(AdbState state)
    {
        if (State != state)
        {
            log.Info($"adb: {state}");
            State = state;
            changed();
        }
    }

    /// <summary>Looks again and again whether the app is switched on.</summary>
    private async Task LookAsync(Task<DeviceIdentity> loading)
    {
        await ((Task)loading).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        IReadOnlyList<Look> looks = [];
        while (loading.IsCompletedSuccessfully && !_stopping.IsCancellationRequested)
        {
            var next = _devicesChanged.Next;
            try
            {
                var last = looks;
                looks = await Task.WhenAll(_devices.Select(device =>
                    LookAtAsync(device, last.FirstOrDefault(look => look.Device == device), loading.Result))).ConfigureAwait(false);
                if (!looks.Select(look => look.Sighting).SequenceEqual(last.Select(look => look.Sighting)))
                {
                    directory.Report(Link.Usb, [.. looks.Select(look => look.Sighting)]);
                }
            }
            catch (Exception exception)
            {
                log.Error("Looking at the phones on a cable failed", exception);
            }

            await Signal.WaitAsync(next, pause / 10).ConfigureAwait(false);
        }
    }

    private async Task<Look> LookAtAsync(AdbDevice device, Look? last, DeviceIdentity identity)
    {
        if (device.State != "device")
        {
            return new Look(device, Describe(device, device.State is "unauthorized" or "authorizing" ? RouteState.Unauthorized : RouteState.Offline), 0);
        }

        if (last is not null && usedRoute() == last.Sighting.Route)
        {
            return last with { Next = 0 };
        }

        if (last is not null && last.Next > Now)
        {
            return last;
        }

        using var patience = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token);
        patience.CancelAfter(LookPatience);
        for (var port = PhoneRoute.FirstPort; port <= PhoneRoute.LastPort; port++)
        {
            if (await IdentifyAsync(device, port, identity, patience.Token).ConfigureAwait(false) is { } id)
            {
                return new Look(device, Describe(device, RouteState.Ready, port, id), Now + (long)pause.TotalMilliseconds);
            }
        }

        // It still is the same phone, even if its app cannot say so any more.
        var known = last?.Sighting.DiscoveryId;
        return new Look(device, Describe(device, RouteState.AppNotOn, id: known), Now + (long)_pauseWithoutApp.TotalMilliseconds);
    }

    /// <summary>Asks for the certificate of the phone and leaves again.</summary>
    /// <returns>The discovery ID of the phone, or null if this app does not answer at this port.</returns>
    private async Task<string?> IdentifyAsync(AdbDevice device, int port, DeviceIdentity identity, CancellationToken cancellationToken)
    {
        try
        {
            var tunnel = await server.OpenAsync(device.Serial, port, cancellationToken).ConfigureAwait(false);
            if (tunnel is null)
            {
                return null;
            }

            await using var tls = await SecureLink.ConnectAsync(tunnel, identity, cancellationToken).ConfigureAwait(false);
            return PairingCrypto.DiscoveryId(SecureLink.PeerFingerprint(tls));
        }
        catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException or OperationCanceledException)
        {
            return null;
        }
    }

    private Sighting Describe(AdbDevice device, RouteState state, int port = PhoneRoute.FirstPort, string? id = null) =>
        new(new UsbRoute(server, device.Serial, port), state)
        {
            DiscoveryId = id,
            Name = device.Model,
            Model = device.Model.Length > 0 ? device.Model : null,
            UsbSerial = device.Serial,
        };
}
