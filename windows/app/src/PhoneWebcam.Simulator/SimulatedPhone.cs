using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using PhoneWebcam.Core;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Storage;
using PhoneWebcam.Simulator.Sound;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Simulator;

/// <summary>
/// Plays the phone: waits for PCs, pairs with them and sends a test picture instead of a camera picture.
/// It follows protocol/PROTOCOL.md like the Android app, and makes trouble on request.
/// It only listens on this PC, so that Windows does not ask about the firewall.
/// </summary>
internal sealed class SimulatedPhone : IAsyncDisposable
{
    /// <summary>The clock of the phone differs from the one of the PC, as in reality. In microseconds.</summary>
    public const long ClockOffset = 987_654_321_000;

    private const int FirstPort = 47653;
    private const int LastPort = 47657;

    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan FastStatus = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan SlowStatus = TimeSpan.FromSeconds(1);

    // Protects everything below. Connections, the camera and the user all act at the same time.
    private readonly Lock _gate = new();
    private readonly PhoneOptions _options;
    private readonly DeviceIdentity _identity;
    private readonly PairedPcs _pairedPcs;
    private readonly PhoneSensor _sensor;
    private readonly Dictionary<PcConnection, Task> _connections = [];
    private readonly Timer _ticking;
    private TcpListener? _listener;
    private PcConnection? _session;
    private PcConnection? _pairing;
    private QrInvitation? _invitation;
    private PhoneCamera? _camera;
    private bool _isVideoWanted;
    private readonly Clapper _clapper = new();
    private PhoneMicrophone? _microphone;
    private bool _isMicrophoneOn;
    private MicrophoneState? _microphoneTrouble;
    private bool _isSoundWanted;
    private StreamProblem? _problem;
    private PhoneStatus? _lastStatus;
    private TimeSpan _lastStatusTime;

    public SimulatedPhone(PhoneOptions options)
    {
        Directory.CreateDirectory(options.Folder);
        _options = options;
        Settings = options.Settings;
        _isMicrophoneOn = options.HasMicrophoneOn;
        _identity = DeviceIdentity.LoadOrCreate(options.Folder);
        _pairedPcs = new PairedPcs(options.Folder);
        _sensor = new PhoneSensor(options.HasSensor);
        _ticking = new Timer(_ => Tick(), null, TickInterval, TickInterval);
        SwitchOn();
    }

    /// <summary>Tells in one line of English what happens on the phone.</summary>
    public event Action<string>? Reported;

    /// <summary>Raised with the number and the NV12 data of each picture before it is encoded. Only valid during the call.</summary>
    public event Action<uint, ReadOnlyMemory<byte>>? PictureTaken;

    public int Port { get; private set; }

    public byte[] Fingerprint => _identity.Fingerprint;

    public StreamSettings Settings { get; private set; }

    /// <summary>The angle the phone is held at, in clockwise degrees.</summary>
    public double Angle => _sensor.Target;

    /// <summary>The code on the screen of the phone while it waits for its user.</summary>
    public string? PairingCode { get; private set; }

    /// <summary>Whether the app is switched on.</summary>
    public bool IsOn
    {
        get
        {
            lock (_gate)
            {
                return _listener is not null;
            }
        }
    }

    /// <summary>The cable to the PC, if there is one, see <see cref="FakeAdbServer"/>.</summary>
    public UsbCable? Cable { get; set; }

    /// <summary>The PC in the session. Null if there is none.</summary>
    public string? ConnectedPc
    {
        get
        {
            lock (_gate)
            {
                return _session?.PcName;
            }
        }
    }

    public PhoneStatus Status
    {
        get
        {
            lock (_gate)
            {
                return CurrentStatus();
            }
        }
    }

    /// <summary>How many PCs the phone trusts.</summary>
    public int PairedPcCount
    {
        get
        {
            lock (_gate)
            {
                return _pairedPcs.Count;
            }
        }
    }

    /// <summary>Why the camera of the phone does not work. Null if it does.</summary>
    public StreamProblem? Problem
    {
        get => _problem;
        set
        {
            lock (_gate)
            {
                _problem = value;
                UpdateCamera();
            }
        }
    }

    /// <summary>The switch of the user for the microphone.</summary>
    public bool IsMicrophoneOn
    {
        get => _isMicrophoneOn;
        set
        {
            lock (_gate)
            {
                _isMicrophoneOn = value;
                UpdateMicrophone();
                SendStatus();
            }
        }
    }

    /// <summary><see cref="MicrophoneState.Silenced"/>, <see cref="MicrophoneState.Failed"/>, or null if the microphone works.</summary>
    public MicrophoneState? MicrophoneTrouble
    {
        get => _microphoneTrouble;
        set
        {
            lock (_gate)
            {
                _microphoneTrouble = value;
                UpdateMicrophone();
                SendStatus();
            }
        }
    }

    private static TimeSpan Now => TimeSpan.FromMicroseconds(PhoneClock.Now);

    public void SwitchOn()
    {
        lock (_gate)
        {
            if (_listener is null)
            {
                _listener = Listen();
                Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                _ = AcceptAsync(_listener);
            }
        }
    }

    /// <summary>Says good-bye to all PCs and stops listening.</summary>
    public void SwitchOff()
    {
        lock (_gate)
        {
            _listener?.Stop();
            _listener = null;
            EndAll(new Bye(ByeReason.Off));
        }
    }

    /// <summary>Holds the phone at another angle, in clockwise degrees.</summary>
    public void Turn(double angle)
    {
        lock (_gate)
        {
            _sensor.Target = Geometry.Normalize(angle);
            _sensor.IsFlat = false;
        }
    }

    public void LayFlat()
    {
        lock (_gate)
        {
            _sensor.IsFlat = true;
        }
    }

    /// <summary>Changes settings on the phone itself.</summary>
    public void Change(SettingsChange change)
    {
        lock (_gate)
        {
            Settings = PhoneCameras.Apply(Settings, change, out _);
            _session?.Send(new SettingsReport(Settings));
        }
    }

    /// <summary>The user answers the question whether the PC may use the phone.</summary>
    public void AnswerPairing(bool allow)
    {
        lock (_gate)
        {
            if (_pairing is not { } connection || PairingCode is null)
            {
                return;
            }

            if (allow)
            {
                AcceptPairing(connection, proof: null);
            }
            else
            {
                _pairedPcs.Remove(connection.Fingerprint);
                connection.End(new PairResult(false, PairFailure.Rejected));
            }
        }
    }

    /// <summary>Acts as if the user had scanned a QR code.</summary>
    /// <returns>False if this is not a code for pairing.</returns>
    public bool Scan(string text)
    {
        lock (_gate)
        {
            _invitation = QrInvitation.Parse(text);
            return _invitation is not null;
        }
    }

    /// <summary>The user presses disconnect on the phone.</summary>
    public void Disconnect()
    {
        lock (_gate)
        {
            EndAll(new Bye(ByeReason.User));
        }
    }

    /// <summary>The user removes all paired PCs on the phone.</summary>
    public void ForgetPcs()
    {
        lock (_gate)
        {
            _pairedPcs.Clear();
            EndAll(new Bye(ByeReason.Unpaired));
        }
    }

    /// <summary>All connections break without a word, but new ones are welcome.</summary>
    public void DropConnections()
    {
        lock (_gate)
        {
            foreach (var connection in _connections.Keys)
            {
                connection.Drop();
            }
        }
    }

    /// <summary>Nobody can reach the phone any more, as if somebody had pulled out the cable. <see cref="SwitchOn"/> repairs it.</summary>
    public void Vanish()
    {
        lock (_gate)
        {
            _listener?.Stop();
            _listener = null;
            DropConnections();
        }
    }

    public async ValueTask DisposeAsync()
    {
        SwitchOff();
        Task[] ending;
        lock (_gate)
        {
            ending = [.. _connections.Values];
        }

        await Task.WhenAll(ending);
        await _ticking.DisposeAsync();
        _identity.Dispose();
    }

    public void Report(string text) => Reported?.Invoke(text);

    // What follows is for the connections and the camera.

    public bool IsPaired(PcConnection connection)
    {
        lock (_gate)
        {
            return _pairedPcs.Contains(connection.Fingerprint);
        }
    }

    /// <summary>Whether another PC is using the phone. The same PC may come back and replace its old connection.</summary>
    public bool IsBusy(PcConnection connection)
    {
        lock (_gate)
        {
            return _session is not null && !_session.Fingerprint.AsSpan().SequenceEqual(connection.Fingerprint);
        }
    }

    public void StartSession(PcConnection connection)
    {
        lock (_gate)
        {
            if (_session != connection)
            {
                _session?.End(new Bye(ByeReason.Replaced));
                _isVideoWanted = false;
                _isSoundWanted = false;
                _session = connection;
                UpdateCamera();
                UpdateMicrophone();
            }

            connection.StartSession();
            connection.Send(new Capabilities(_options.HasSensor, PhoneCameras.All));
            connection.Send(new SettingsReport(Settings));
            SendStatus();
        }

        Report($"{connection.PcName} is connected");
    }

    public void OnRequest(PcConnection connection, object message)
    {
        lock (_gate)
        {
            if (connection != _session)
            {
                return;
            }

            switch (message)
            {
                case StartStream:
                    _isVideoWanted = true;
                    UpdateCamera();
                    SendStatus();
                    break;
                case StopStream:
                    _isVideoWanted = false;
                    UpdateCamera();
                    SendStatus();
                    break;
                case StartSound:
                    _isSoundWanted = true;
                    UpdateMicrophone();
                    SendStatus();
                    break;
                case StopSound:
                    _isSoundWanted = false;
                    UpdateMicrophone();
                    SendStatus();
                    break;
                case KeyFrameRequest:
                    _camera?.RequestKeyFrame();
                    break;
                case SettingsRequest request:
                    Settings = PhoneCameras.Apply(Settings, request.Settings, out var isSupported);
                    if (!isSupported)
                    {
                        connection.Send(new ErrorReport(ErrorCode.UnsupportedSetting, "No such camera or mode"));
                    }

                    connection.Send(new SettingsReport(Settings));
                    break;
            }
        }
    }

    public void OnBye(PcConnection connection, string reason)
    {
        if (reason == ByeReason.Unpaired)
        {
            lock (_gate)
            {
                _pairedPcs.Remove(connection.Fingerprint);
            }
        }

        Report($"{connection.PcName} says good-bye ({reason})");
    }

    public void OnClosed(PcConnection connection)
    {
        lock (_gate)
        {
            _connections.Remove(connection);
            LeavePairing(connection);
            if (_session == connection)
            {
                _session = null;
                _isVideoWanted = false;
                _isSoundWanted = false;
                UpdateCamera();
                UpdateMicrophone();
                Report($"{connection.PcName} is no longer connected");
            }
        }
    }

    /// <returns>False if another PC is pairing.</returns>
    public bool EnterPairing(PcConnection connection)
    {
        lock (_gate)
        {
            _pairing ??= connection;
            return _pairing == connection;
        }
    }

    public void AskUser(PcConnection connection, string code)
    {
        Report($"{connection.PcName} wants to pair, code {code[..3]} {code[3..]}");
        lock (_gate)
        {
            PairingCode = code;
        }

        if (_options.Pairing != PairingAnswer.Ask)
        {
            AnswerPairing(_options.Pairing == PairingAnswer.Allow);
        }
    }

    public void CheckInvitation(PcConnection connection, byte[] proof)
    {
        lock (_gate)
        {
            if (_invitation is { } invitation
                && invitation.PcFingerprint.AsSpan().SequenceEqual(connection.Fingerprint)
                && CryptographicOperations.FixedTimeEquals(
                    proof, PairingCrypto.PcProof(invitation.Secret, connection.Fingerprint, Fingerprint)))
            {
                _invitation = null;
                AcceptPairing(connection, PairingCrypto.PhoneProof(invitation.Secret, connection.Fingerprint, Fingerprint));
            }
            else
            {
                LeavePairing(connection);
                connection.Send(new PairResult(false, _invitation is null ? PairFailure.Expired : PairFailure.Mismatch));
            }
        }
    }

    /// <summary>What the camera sees right now, and what the encoder has to make of it.</summary>
    public (VideoFormat Format, View View) Look()
    {
        lock (_gate)
        {
            _sensor.Update(Now);
            var settings = Settings;
            var facing = PhoneCameras.Find(settings.Camera).Facing;
            var view = new View(
                settings.Width,
                settings.Height,
                facing,
                CurrentRotation(),
                Geometry.Rotation(facing, PhoneCameras.SensorOrientation(facing), _sensor.Angle, 0),
                settings.Zoom,
                settings.Exposure,
                settings.Mirror,
                settings.Framing,
                $"{settings.Width} x {settings.Height}  {settings.Fps} fps  {settings.Orientation}  {settings.Framing}  {settings.Zoom:0.0}x");
            return (new VideoFormat(settings.Width, settings.Height, settings.Fps, PhoneCameras.Bitrate(settings)), view);
        }
    }

    /// <summary>Whether the clapper lights up the picture taken at this time. It only does that while the microphone runs.</summary>
    public bool IsLit(long time)
    {
        lock (_gate)
        {
            return _microphone is not null && _clapper.IsLit(time);
        }
    }

    public void OnPicture(uint number, ReadOnlyMemory<byte> picture) => PictureTaken?.Invoke(number, picture);

    public void OnCameraFailed(PhoneCamera camera, Exception exception)
    {
        Report($"The encoder failed: {Log.Describe(exception)}");
        lock (_gate)
        {
            if (_camera == camera)
            {
                Problem = StreamProblem.EncoderFailed;
            }
        }
    }

    private TcpListener Listen()
    {
        // Whoever knows the port of a phone finds it there again after it was switched off and on.
        var ports = Port > 0 ? [Port] : _options.Port is { } port ? [port] : Enumerable.Range(FirstPort, LastPort - FirstPort + 1);
        foreach (var candidate in ports)
        {
            var listener = new TcpListener(IPAddress.Loopback, candidate) { ExclusiveAddressUse = true };
            try
            {
                listener.Start();
                return listener;
            }
            catch (SocketException exception) when (exception.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied)
            {
                listener.Dispose();
            }
        }

        throw new IOException("All ports are taken");
    }

    private async Task AcceptAsync(TcpListener listener)
    {
        while (true)
        {
            Socket socket;
            try
            {
                socket = await listener.AcceptSocketAsync();
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                return;
            }

            socket.NoDelay = true;
            socket.SendBufferSize = 256 * 1024;
            var connection = new PcConnection(socket, this, _identity, _options);
            lock (_gate)
            {
                _connections.Add(connection, Task.Run(connection.RunAsync));
            }
        }
    }

    private void EndAll(object lastMessage)
    {
        foreach (var connection in _connections.Keys)
        {
            connection.End(lastMessage);
        }
    }

    private void AcceptPairing(PcConnection connection, byte[]? proof)
    {
        LeavePairing(connection);
        _pairedPcs.Add(connection.Fingerprint);
        connection.Send(new PairResult(true, Proof: proof));
        StartSession(connection);
    }

    private void LeavePairing(PcConnection connection)
    {
        if (_pairing == connection)
        {
            _pairing = null;
            PairingCode = null;
        }
    }

    private void UpdateCamera()
    {
        var isNeeded = _session is not null && _isVideoWanted && _problem is null;
        if (isNeeded && _camera is null)
        {
            _camera = new PhoneCamera(this, _session!);
        }
        else if (!isNeeded && _camera is not null)
        {
            _camera.Stop();
            _camera = null;
        }
    }

    private MicrophoneState CurrentMicrophone() =>
        !_isMicrophoneOn ? MicrophoneState.Off :
        _session is null || !_isSoundWanted ? MicrophoneState.Ready :
        _microphoneTrouble ?? MicrophoneState.On;

    private void UpdateMicrophone()
    {
        var isNeeded = CurrentMicrophone() is MicrophoneState.On or MicrophoneState.Silenced;
        if (isNeeded && _microphone is null)
        {
            _microphone = new PhoneMicrophone(
                _session!, _options.Tone, _clapper, () => _microphoneTrouble == MicrophoneState.Silenced, () => _camera is not null);
            _microphone.Start();
        }
        else if (!isNeeded && _microphone is not null)
        {
            _microphone.Stop();
            _microphone = null;
        }
    }

    private double CurrentRotation()
    {
        var facing = PhoneCameras.Find(Settings.Camera).Facing;
        return Geometry.Rotation(
            facing, PhoneCameras.SensorOrientation(facing), _sensor.AngleFor(Settings.Orientation), Settings.Tilt);
    }

    private PhoneStatus CurrentStatus() => new(
        _camera is not null,
        Settings.Width,
        Settings.Height,
        Settings.Fps,
        PhoneCameras.Bitrate(Settings),
        _camera?.MeasuredFps ?? 0,
        _camera?.Dropped ?? 0,
        _sensor.Position,
        _sensor.Measured is { } angle ? Math.Round(angle, 1) : null,
        Math.Round(CurrentRotation(), 1),
        81,
        Charging: true,
        Thermal.Normal,
        _isVideoWanted ? _problem : null,
        CurrentMicrophone());

    /// <summary>Tells the PC about the phone once per second, and faster while something moves.</summary>
    private void Tick()
    {
        lock (_gate)
        {
            _sensor.Update(Now);
            var age = Now - _lastStatusTime;
            if (age >= SlowStatus || (age >= FastStatus && IsDifferent(CurrentStatus(), _lastStatus)))
            {
                SendStatus();
            }
        }
    }

    private static bool IsDifferent(PhoneStatus status, PhoneStatus? last) =>
        (status.Position, status.Angle, status.Rotation, status.Streaming, status.Problem, status.Microphone)
        != (last?.Position, last?.Angle, last?.Rotation, last?.Streaming, last?.Problem, last?.Microphone);

    private void SendStatus()
    {
        _lastStatus = CurrentStatus();
        _lastStatusTime = Now;
        _session?.Send(_lastStatus);
    }
}
