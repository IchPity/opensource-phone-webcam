using System.Security.Cryptography;
using PhoneWebcam.Core.Camera;
using PhoneWebcam.Core.Client;
using PhoneWebcam.Core.Platform;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Core.Usb;
using PhoneWebcam.Core.Video;

namespace PhoneWebcam.Core;

/// <summary>Brings the picture of a phone to this PC.</summary>
public sealed class WebcamClient : IWebcamClient
{
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan StartPatience = TimeSpan.FromSeconds(3);

    /// <summary>A picture that stands still for this long looks like a frozen program.</summary>
    private static readonly TimeSpan PictureLifetime = TimeSpan.FromSeconds(3);

    private readonly ClientSetup _setup;
    private readonly Log _log;
    private readonly SettingsStore _settings;
    private readonly PhoneDirectory _directory;
    private readonly ConnectionManager _connections;
    private readonly PictureHub _pictures = new();
    private readonly PreviewFeed _preview;
    private readonly FramePipeServer _frames;
    private readonly VirtualCamera _camera;
    private readonly UsbSearch _usb;
    private readonly StateStore _state;
    private readonly CancellationTokenSource _stopping = new();
    private readonly Timer _ticking;
    private volatile Task<DeviceIdentity>? _identity;
    private volatile OpenInvitation? _invitation;
    private volatile bool _isPreviewVisible;
    private Task _previewing = Task.CompletedTask;

    public WebcamClient()
        : this(ClientSetup.OfTheProgram)
    {
    }

    internal WebcamClient(ClientSetup setup)
    {
        _setup = setup;
        _log = new Log(setup.DataFolder);
        _settings = new SettingsStore(setup.DataFolder, _log);
        _directory = new PhoneDirectory(_settings, OnChanged);
        _preview = new PreviewFeed(_pictures, _log);
        _frames = new FramePipeServer(setup.PipeName, _pictures, _log, OnChanged);
        _camera = new VirtualCamera(setup.CameraClassId, _log, OnChanged);
        _ticking = new Timer(_ => OnTick());
        var cameraUse = new CameraUse(
            () => _settings.Current.Options.OnDemand, () => _isPreviewVisible || _frames.Viewers > 0, setup.CameraGrace);
        var context = new LinkContext(setup, _pictures, _directory, _log, OnChanged, CancelInvitation);
        _state = new StateStore(Build, _log);
        _connections = new ConnectionManager(
            context, cameraUse, () => _settings.Current.Options, () => _invitation?.Secret, _state.Refresh);
        var adb = new AdbProgram([Path.Combine(setup.DataFolder, AdbProgram.FolderName), .. setup.AdbFolders], _log);
        _usb = new UsbSearch(new AdbServer(setup.AdbPort), adb, _directory, () => _connections.Current?.Route, setup.SearchPause, _log, OnChanged);
        _state.Refresh();
    }

    public event Action<ClientState>? StateChanged
    {
        add => _state.Changed += value;
        remove => _state.Changed -= value;
    }

    public event PictureHandler? PictureReady
    {
        add => _preview.PictureReady += value;
        remove => _preview.PictureReady -= value;
    }

    public ClientState State => _state.Current;

    public double MicrophoneLevel => 0;

    public async Task StartAsync()
    {
        if (_identity is not null)
        {
            throw new InvalidOperationException("Already started");
        }

        _log.Info($"Version {AppInfo.Version} starts");
        var identity = _identity = Task.Run(LoadIdentityAsync);
        _connections.Start(identity);
        _frames.Start();
        _camera.Start();
        _usb.Start(identity);
        _previewing = Task.Run(() => _preview.RunAsync(_stopping.Token));
        _ticking.Change(Tick, Tick);

        // This only takes long if something else holds the file, and then everything but connections works already.
        await Task.WhenAny(identity, Task.Delay(StartPatience)).ConfigureAwait(false);
    }

    public void Connect(string phoneId)
    {
        if (_directory.Find(phoneId) is { } phone)
        {
            _connections.Connect(phone);
        }
    }

    public bool ConnectToAddress(string address)
    {
        if (NetworkRoute.Parse(address) is not { } route)
        {
            return false;
        }

        _connections.Connect(route);
        return true;
    }

    public void Disconnect() => _connections.Disconnect();

    public void ForgetPhone(string phoneId)
    {
        if (_directory.Find(phoneId) is { } phone)
        {
            _connections.Abandon(phone);
            _directory.Forget(phone);
        }
    }

    public void AnswerPairing(PairingPrompt prompt, bool codesMatch)
    {
        if (_connections.Current is { } link && link.State.Pairing == prompt)
        {
            link.AnswerPairing(codesMatch);
        }
    }

    public void CreateInvitation()
    {
        if (_identity is { IsCompletedSuccessfully: true } identity)
        {
            var code = new QrInvitation(Environment.MachineName, identity.Result.Fingerprint, PairingCrypto.NewSecret());
            Invite(new OpenInvitation(new Invitation(code.ToString(), DateTimeOffset.UtcNow + InvitationLifetime), code.Secret));
        }
    }

    public void CancelInvitation() => Invite(null);

    public void ChangeSettings(SettingsChange change) => _connections.Current?.ChangeSettings(change);

    public void ChangeOptions(ClientOptions options)
    {
        var last = _settings.Current.Options;
        _settings.Update(stored => stored with { Options = options.WithinLimits() });
        if (options.ConnectAutomatically && !last.ConnectAutomatically)
        {
            _connections.ConnectAutomatically();
        }

        OnChanged();
    }

    public void SetPreviewVisible(bool visible)
    {
        _isPreviewVisible = visible;
        _connections.Wake();
    }

    public async Task InstallAdbAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        await new AdbInstaller(_setup.DataFolder, AdbInstaller.Google, Publisher.Of, _log).InstallAsync(progress, cancellationToken).ConfigureAwait(false);
        _usb.Wake();
    }

    public Task InstallVirtualMicrophoneAsync(IProgress<double>? progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Sound is not available yet");

    /// <summary>
    /// Removes everything this library has stored: the key, the paired phones, the settings, the log and the downloaded adb, whose server ends.
    /// Only for the removal of the program, never for an update. The program must not run any more.
    /// </summary>
    public static void RemoveUserData(string dataFolder) => StoredData.Remove(dataFolder);

    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _ticking.DisposeAsync().ConfigureAwait(false);
        await Task.WhenAll(_connections.StopAsync(), _frames.StopAsync(), _camera.StopAsync(), _usb.StopAsync()).ConfigureAwait(false);
        await _previewing.ConfigureAwait(false);
        _settings.Dispose();
        if (_identity is { IsCompletedSuccessfully: true } identity)
        {
            identity.Result.Dispose();
        }

        _log.Info("Stopped");
    }

    /// <summary>Without the identity nothing can be connected, so this does not give up before the program ends.</summary>
    private async Task<DeviceIdentity> LoadIdentityAsync()
    {
        var hasFailed = false;
        while (true)
        {
            try
            {
                return DeviceIdentity.LoadOrCreate(_setup.DataFolder);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException)
            {
                if (!hasFailed)
                {
                    hasFailed = true;
                    _log.Error("Cannot load the identity", exception);
                }

                await Task.Delay(Tick, _stopping.Token).ConfigureAwait(false);
            }
        }
    }

    private void Invite(OpenInvitation? invitation)
    {
        _invitation = invitation;
        OnChanged();
    }

    private void OnTick()
    {
        try
        {
            _connections.Current?.UpdateStatistics();
            _pictures.DropOlderThan(PictureLifetime);
            if (_invitation is { } invitation && invitation.Shown.ExpiresAt < DateTimeOffset.UtcNow)
            {
                // At this moment the user interface may already have asked for the next one.
                Interlocked.CompareExchange(ref _invitation, null, invitation);
            }

            // Some things change just because time goes by, such as the number of viewers.
            OnChanged();
        }
        catch (Exception exception)
        {
            // An error in a timer would end the program.
            _log.Error("The regular check failed", exception);
        }
    }

    private void OnChanged()
    {
        _connections.Wake();
        _state.Refresh();
    }

    private ClientState Build(ClientState last)
    {
        var (connection, link) = _connections.Describe();
        return new ClientState
        {
            Phones = ListPhones(last.Phones),
            Connection = connection,
            Pairing = link.Pairing,
            Invitation = _invitation?.Shown,
            Cameras = link.Capabilities?.Cameras ?? [],
            HasOrientationSensor = link.Capabilities?.OrientationSensor ?? false,
            Settings = link.Settings,
            PhoneStatus = link.Status,
            Statistics = link.Statistics,
            VirtualCamera = DescribeCamera(),
            Adb = _usb.State,
            Options = _settings.Current.Options,
        };
    }

    private VirtualCameraStatus DescribeCamera()
    {
        // Without the pipe, the camera has nothing to show.
        var status = _frames.Problem is { } problem ? new VirtualCameraStatus(VirtualCameraState.Failed, Detail: problem) : _camera.Status;
        return status with { Viewers = _frames.Viewers };
    }

    /// <summary>Keeps the last list, and with it possibly the whole last state, if nothing has changed.</summary>
    private IReadOnlyList<Phone> ListPhones(IReadOnlyList<Phone> last)
    {
        var phones = _directory.Phones
            .Select(phone => new Phone(
                phone.Id,
                phone.Name,
                phone.Model,
                phone.Pairing is not null,
                [.. phone.Sightings.Select(sighting => new Route(sighting.Route.Link, sighting.Route.Address, sighting.State))]))
            .ToList();
        var isSame = phones.Count == last.Count
                     && phones.Zip(last).All(pair => pair.First with { Routes = pair.Second.Routes } == pair.Second
                                                     && pair.First.Routes.SequenceEqual(pair.Second.Routes));
        return isSame ? last : phones;
    }

    /// <summary>The QR code on the screen together with the secret in it.</summary>
    private sealed record OpenInvitation(Invitation Shown, byte[] Secret);
}
