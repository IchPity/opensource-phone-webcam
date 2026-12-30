using System.Diagnostics;
using System.Net.Http;
using System.Windows.Threading;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Demo;

/// <summary>
/// Works without a phone: shows any state and reacts like a real phone, with a drawn picture.
/// For <c>PhoneWebcam.exe --demo</c>, screenshots and tests.
/// </summary>
public sealed class FakeWebcamClient : IWebcamClient
{
    /// <summary>How long the simulated phone takes to answer.</summary>
    public static readonly TimeSpan AnswerTime = TimeSpan.FromMilliseconds(80);

    public static readonly TimeSpan ConnectTime = TimeSpan.FromMilliseconds(700);

    /// <summary>How long the simulated user is busy with the setup of the audio driver.</summary>
    public static readonly TimeSpan SetupTime = TimeSpan.FromSeconds(3);

    private static readonly TimeSpan DownloadStep = TimeSpan.FromMilliseconds(100);

    private readonly Lock _lock = new();
    private readonly TimeProvider _time;
    private readonly DemoPhone _phone = new();
    private readonly Thread? _cameraThread;
    private readonly CancellationTokenSource _disposed = new();
    private ClientState _state = new();
    private bool _previewVisible;
    private volatile bool _pictureChanged = true;

    /// <param name="hasCamera">False if nobody looks at the pictures.</param>
    public FakeWebcamClient(ClientState state, bool hasCamera = true, TimeProvider? time = null)
    {
        _state = state;
        _time = time ?? TimeProvider.System;
        if (hasCamera)
        {
            _cameraThread = new Thread(RunCamera) { IsBackground = true, Name = "Demo camera" };
            _cameraThread.SetApartmentState(ApartmentState.STA);
        }
    }

    public event Action<ClientState>? StateChanged;

    public event PictureHandler? PictureReady;

    /// <summary>Rises and falls as if somebody was talking.</summary>
    public double MicrophoneLevel
    {
        get
        {
            if (State is not { Options.Microphone: true, PhoneStatus.Microphone: MicrophoneState.On })
            {
                return 0;
            }

            var seconds = _time.GetTimestamp() / (double)_time.TimestampFrequency;
            return 0.05 + 0.75 * Math.Max(0, Math.Sin(seconds * 1.3)) * Math.Abs(Math.Sin(seconds * 9));
        }
    }

    public ClientState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>What the user interface asked for, newest last.</summary>
    public List<SettingsChange> Changes { get; } = [];

    /// <summary>What comes of the next setup of the microphone. Null if it cannot be downloaded.</summary>
    public VirtualMicrophoneStatus? MicrophoneSetupResult { get; set; } = DemoStates.VirtualMicrophone;

    public bool IsPreviewVisible
    {
        get
        {
            lock (_lock)
            {
                return _previewVisible;
            }
        }
    }

    public Task StartAsync()
    {
        _cameraThread?.Start();
        return Task.CompletedTask;
    }

    /// <summary>Jumps to a state.</summary>
    public void Show(ClientState state) => Change(_ => state);

    /// <param name="angle">Clockwise rotation in degrees, null to put the phone flat on the table.</param>
    public void TurnPhone(double? angle)
    {
        lock (_lock)
        {
            _phone.Turn(angle);
        }

        Change(WithMeasuredPosition);
    }

    public void Connect(string phoneId)
    {
        var phone = State.Phones.FirstOrDefault(phone => phone.Id == phoneId);
        if (phone is null)
        {
            return;
        }

        var route = phone.Routes.FirstOrDefault(route => route.State == RouteState.Ready);
        var connection = new Connection { PhoneId = phone.Id, PhoneName = phone.Name, Link = route?.Link };
        Change(state => state with { Connection = connection with { Phase = ConnectionPhase.Connecting } });
        After(ConnectTime, state => (route, phone.IsPaired) switch
        {
            (null, _) => state with { Connection = connection with { Problem = ConnectionProblem.Unreachable } },
            (_, true) => Connected(state, connection),
            _ => state with
            {
                Connection = connection with { Phase = ConnectionPhase.Pairing },
                Pairing = new(phone.Name, "048213", route.Link, ConfirmHere: route.Link == Link.WiFi),
            },
        });
    }

    public bool ConnectToAddress(string address)
    {
        if (!System.Net.IPEndPoint.TryParse(address, out _))
        {
            return false;
        }

        Change(state => state with { Connection = new() { Phase = ConnectionPhase.Connecting, Link = Link.WiFi } });
        After(ConnectTime, state => state with { Connection = new() { Problem = ConnectionProblem.Unreachable } });
        return true;
    }

    public void Disconnect() => Change(state => Disconnected(state, null));

    public void ForgetPhone(string phoneId) => Change(state =>
        (state.Connection.PhoneId == phoneId ? Disconnected(state, null) : state) with
        {
            Phones = [.. state.Phones.Where(phone => phone.Id != phoneId)],
        });

    public void AnswerPairing(PairingPrompt prompt, bool codesMatch) => Change(state => state.Pairing != prompt ? state : codesMatch
        ? Connected(state with { Phones = [.. state.Phones.Select(phone => phone with { IsPaired = true })] }, state.Connection)
        : Disconnected(state, ConnectionProblem.PairingRejected));

    public void CreateInvitation()
    {
        const string code = "phonewebcam://pair?v=1&n=DEMO-PC&f=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA&s=AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
        Change(state => state with { Invitation = new(code, _time.GetUtcNow().AddMinutes(5)) });
    }

    public void CancelInvitation() => Change(state => state with { Invitation = null });

    public void ChangeSettings(SettingsChange change)
    {
        lock (_lock)
        {
            Changes.Add(change);
        }

        After(AnswerTime, state => WithMeasuredPosition(state.Settings is { } settings
            ? state with { Settings = Apply(change, settings, state.Cameras) }
            : state));
    }

    public void ChangeOptions(ClientOptions options) => Change(state => state with
    {
        Options = options,

        // Without anybody who wants the sound, the microphone of the phone stops, but stays switched on.
        PhoneStatus = state.PhoneStatus is { Microphone: MicrophoneState.On or MicrophoneState.Ready } status
            ? status with { Microphone = options.Microphone ? MicrophoneState.On : MicrophoneState.Ready }
            : state.PhoneStatus,
    });

    public void SetPreviewVisible(bool visible)
    {
        lock (_lock)
        {
            _previewVisible = visible;
        }

        _pictureChanged = true;
    }

    public async Task InstallAdbAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        await PretendToDownloadAsync(progress, cancellationToken);
        Change(state => state with { Adb = AdbState.Ready });
    }

    public async Task InstallVirtualMicrophoneAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        await PretendToDownloadAsync(progress, cancellationToken);
        var result = MicrophoneSetupResult ?? throw new HttpRequestException("The simulated maker cannot be reached");
        await Task.Delay(SetupTime, _time, CancellationToken.None);
        Change(state => state with { VirtualMicrophone = result });
    }

    public ValueTask DisposeAsync()
    {
        _disposed.Cancel();
        return ValueTask.CompletedTask;
    }

    private static ClientState Connected(ClientState state, Connection connection) => state with
    {
        Connection = connection with { Phase = ConnectionPhase.Streaming, Problem = null },
        Pairing = null,
        Invitation = null,
        Cameras = DemoStates.Cameras,
        HasOrientationSensor = true,
        Settings = state.Settings ?? DemoStates.Settings,
        PhoneStatus = DemoStates.Status,
        Statistics = DemoStates.Live.Statistics,
    };

    private static ClientState Disconnected(ClientState state, ConnectionProblem? problem) => state with
    {
        Connection = new() { PhoneId = state.Connection.PhoneId, PhoneName = state.Connection.PhoneName, Problem = problem },
        Pairing = null,
        Cameras = [],
        Settings = null,
        PhoneStatus = null,
        Statistics = null,
    };

    private static StreamSettings Apply(SettingsChange change, StreamSettings settings, IReadOnlyList<CameraInfo> cameras)
    {
        var camera = cameras.FirstOrDefault(camera => camera.Id == (change.Camera ?? settings.Camera)) ?? cameras[0];
        var width = change.Width ?? settings.Width;
        var height = change.Height ?? settings.Height;
        var mode = camera.Modes.FirstOrDefault(mode => mode.Width == width && mode.Height == height) ?? camera.Modes[0];
        var fps = change.Fps ?? settings.Fps;
        return new StreamSettings(
            camera.Id,
            mode.Width,
            mode.Height,
            mode.Fps.Contains(fps) ? fps : mode.Fps.MinBy(other => Math.Abs(other - fps)),
            change.Bitrate ?? settings.Bitrate,
            Math.Clamp(change.Zoom ?? settings.Zoom, camera.Zoom.Min, camera.Zoom.Max),
            Math.Clamp(change.Exposure ?? settings.Exposure, camera.Exposure.Min, camera.Exposure.Max),
            camera.Torch && (change.Torch ?? settings.Torch),
            change.Focus ?? settings.Focus,
            change.Mirror ?? settings.Mirror,
            change.Framing ?? settings.Framing,
            change.Orientation ?? settings.Orientation,
            Math.Clamp(change.Tilt ?? settings.Tilt, -45, 45));
    }

    private ClientState WithMeasuredPosition(ClientState state)
    {
        if (state is not { Settings: { } settings, PhoneStatus: { } status, HasOrientationSensor: true })
        {
            return state;
        }

        return state with
        {
            PhoneStatus = status with
            {
                Position = _phone.Position,
                Angle = _phone.Angle,
                Rotation = _phone.Apply(settings, CameraInUse(state).Facing).Rotation,
                Width = settings.Width,
                Height = settings.Height,
                Fps = settings.Fps,
            },
            Statistics = state.Statistics is { } statistics
                ? statistics with { Width = settings.Width, Height = settings.Height, FramesPerSecond = settings.Fps - 0.1 }
                : null,
        };
    }

    private static CameraInfo CameraInUse(ClientState state) =>
        state.Cameras.FirstOrDefault(camera => camera.Id == state.Settings?.Camera) ?? state.Cameras[0];

    private async Task PretendToDownloadAsync(IProgress<double>? progress, CancellationToken cancellationToken)
    {
        for (var step = 0; step <= 20; step++)
        {
            progress?.Report(step / 20.0);
            await Task.Delay(DownloadStep, _time, cancellationToken);
        }
    }

    private void After(TimeSpan delay, Func<ClientState, ClientState> change) =>
        Task.Delay(delay, _time, _disposed.Token).ContinueWith(
            _ => Change(change), CancellationToken.None, TaskContinuationOptions.OnlyOnRanToCompletion | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    private void Change(Func<ClientState, ClientState> change)
    {
        ClientState state;
        lock (_lock)
        {
            state = _state = change(_state);
        }

        _pictureChanged = true;
        StateChanged?.Invoke(state);
    }

    /// <summary>Films with up to 30 pictures per second while something changes, otherwise only twice per second.</summary>
    private void RunCamera()
    {
        var camera = new DemoCamera();
        var sequence = 0L;
        var lastPicture = Stopwatch.StartNew();
        var timer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(33) };
        timer.Tick += (_, _) =>
        {
            if (_disposed.IsCancellationRequested)
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
                return;
            }

            if (!_pictureChanged && lastPicture.ElapsedMilliseconds < 500)
            {
                return;
            }

            _pictureChanged = false;
            lastPicture.Restart();
            Film(camera, ref sequence);
        };
        timer.Start();
        Dispatcher.Run();
    }

    private void Film(DemoCamera camera, ref long sequence)
    {
        ClientState state;
        double rotation, lean;
        lock (_lock)
        {
            state = _state;
            var isFilming = _previewVisible && state is
            {
                Connection.Phase: ConnectionPhase.Streaming, Settings: not null, PhoneStatus.Problem: null,
            };
            if (!isFilming)
            {
                return;
            }

            (rotation, lean) = _phone.Apply(state.Settings!, CameraInUse(state).Facing);
        }

        var settings = state.Settings!;
        PictureReady?.Invoke(new Picture
        {
            Data = camera.Film(settings, CameraInUse(state).Kind, rotation, lean),
            Width = settings.Width,
            Height = settings.Height,
            Stride = settings.Width,
            Matrix = ColorMatrix.Bt709,
            Range = ColorRange.Limited,
            Sequence = ++sequence,
        });
    }
}
