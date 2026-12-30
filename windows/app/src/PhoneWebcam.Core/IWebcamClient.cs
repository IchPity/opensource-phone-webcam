namespace PhoneWebcam.Core;

/// <summary>
/// Everything the user interface needs: phones, connection, picture, sound, settings and the virtual devices.
/// All members can be called from any thread and none of them blocks. Events arrive on worker threads.
/// </summary>
public interface IWebcamClient : IAsyncDisposable
{
    /// <summary>The current state. Immutable and replaced as a whole on every change.</summary>
    ClientState State { get; }

    event Action<ClientState>? StateChanged;

    /// <summary>
    /// Raised for the newest decoded picture. The picture is only valid during the call.
    /// A slow handler misses pictures, but does not slow down the virtual camera.
    /// </summary>
    event PictureHandler? PictureReady;

    /// <summary>
    /// How loud the sound from the phone is right now, from 0 to 1. Made for a level meter: cheap enough to be read for every frame.
    /// </summary>
    double MicrophoneLevel { get; }

    /// <summary>Starts the search for phones, the frame pipe and the virtual camera.</summary>
    Task StartAsync();

    /// <summary>Connects to a phone from <see cref="ClientState.Phones"/>, best route first, and reconnects when the link breaks.</summary>
    void Connect(string phoneId);

    /// <summary>Connects to an address the user typed in, such as "192.168.0.23" or "192.168.0.23:47654".</summary>
    /// <returns>False if this is not an address.</returns>
    bool ConnectToAddress(string address);

    /// <summary>Disconnects and stays disconnected until the user connects again.</summary>
    void Disconnect();

    /// <summary>Unpairs a phone and removes it from the list.</summary>
    void ForgetPhone(string phoneId);

    /// <summary>Answers <see cref="ClientState.Pairing"/> when it asks for a confirmation on the PC.</summary>
    /// <param name="prompt">The question the user has seen. The answer is ignored if another one has taken its place.</param>
    void AnswerPairing(PairingPrompt prompt, bool codesMatch);

    /// <summary>Creates a new QR code for pairing, see <see cref="ClientState.Invitation"/>.</summary>
    void CreateInvitation();

    void CancelInvitation();

    /// <summary>Asks the phone for changes. What is really in effect arrives in <see cref="ClientState.Settings"/>.</summary>
    void ChangeSettings(SettingsChange change);

    void ChangeOptions(ClientOptions options);

    /// <summary>Tells whether the preview is visible, which counts as a use of the camera and the microphone.</summary>
    void SetPreviewVisible(bool visible);

    /// <summary>Downloads adb from Google into the user's profile. Only call this after the user agreed.</summary>
    Task InstallAdbAsync(IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>
    /// Downloads the audio driver VB-CABLE from its maker and starts the setup of the maker, which needs administrator rights.
    /// Only call this after the user agreed. Ends when the user has closed the setup;
    /// what came of it arrives in <see cref="ClientState.VirtualMicrophone"/>.
    /// </summary>
    Task InstallVirtualMicrophoneAsync(IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed record ClientState
{
    /// <summary>Paired phones and phones that can be reached right now.</summary>
    public IReadOnlyList<Phone> Phones { get; init; } = [];

    public Connection Connection { get; init; } = new();

    /// <summary>Set while a pairing code is on the screen.</summary>
    public PairingPrompt? Pairing { get; init; }

    /// <summary>Set while a QR code for pairing is valid.</summary>
    public Invitation? Invitation { get; init; }

    /// <summary>Cameras of the connected phone, best one first. Empty without a connection.</summary>
    public IReadOnlyList<CameraInfo> Cameras { get; init; } = [];

    /// <summary>False if the phone cannot tell how it is held.</summary>
    public bool HasOrientationSensor { get; init; }

    /// <summary>What is in effect on the phone. Null without a connection.</summary>
    public StreamSettings? Settings { get; init; }

    public PhoneStatus? PhoneStatus { get; init; }

    public Statistics? Statistics { get; init; }

    public VirtualCameraStatus VirtualCamera { get; init; } = new(VirtualCameraState.Stopped);

    public VirtualMicrophoneStatus VirtualMicrophone { get; init; } = new(VirtualMicrophoneState.Unknown);

    public AdbState Adb { get; init; } = AdbState.Unknown;

    public ClientOptions Options { get; init; } = new();
}

public enum Link
{
    Usb,
    WiFi,
}

/// <param name="Id">Stays the same while the phone is in the list.</param>
/// <param name="Name">Name from the phone. Untrusted text, already shortened and without control characters.</param>
/// <param name="Routes">How the phone can be reached right now, best one first. Empty when it is out of reach.</param>
public sealed record Phone(string Id, string Name, string? Model, bool IsPaired, IReadOnlyList<Route> Routes);

public sealed record Route(Link Link, string Address, RouteState State);

public enum RouteState
{
    Ready,

    /// <summary>USB: connected, but the app on the phone is not switched on.</summary>
    AppNotOn,

    /// <summary>USB: the user has to allow USB debugging on the phone.</summary>
    Unauthorized,

    /// <summary>USB: adb sees the phone, but cannot talk to it.</summary>
    Offline,
}

public enum ConnectionPhase
{
    Disconnected,
    Connecting,
    Pairing,

    /// <summary>In a session, but without video, for example because no program uses the camera.</summary>
    Connected,
    Streaming,

    /// <summary>The link broke; the client keeps trying.</summary>
    Reconnecting,
}

public sealed record Connection
{
    public ConnectionPhase Phase { get; init; } = ConnectionPhase.Disconnected;

    public string? PhoneId { get; init; }

    public string? PhoneName { get; init; }

    public Link? Link { get; init; }

    /// <summary>Why the last attempt failed or the connection ended. Null if there is nothing to tell.</summary>
    public ConnectionProblem? Problem { get; init; }
}

public enum ConnectionProblem
{
    /// <summary>Nothing answers, for example a wrong address or another network.</summary>
    Unreachable,

    /// <summary>Windows itself refuses the connection, typically because of a VPN or firewall program on this PC.</summary>
    LocalNetworkBlocked,
    AppNotOn,
    LinkLost,

    /// <summary>The phone was switched off by its user.</summary>
    SwitchedOff,

    /// <summary>The user pressed disconnect on the phone. The client does not reconnect by itself.</summary>
    DisconnectedByPhone,

    /// <summary>The pairing was removed on the phone.</summary>
    Unpaired,

    /// <summary>Another PC is using the phone.</summary>
    Busy,

    /// <summary>The app on the phone has to be on the screen for pairing.</summary>
    PhoneNotReadyForPairing,
    PairingRejected,
    PairingTimedOut,
    PairingFailed,

    /// <summary>The phone app is older than this version supports.</summary>
    PhoneAppTooOld,

    /// <summary>The phone app needs a newer version of this program.</summary>
    ThisAppTooOld,
    Internal,
}

/// <param name="Code">Six digits; the phone shows the same ones.</param>
/// <param name="ConfirmHere">True if the user also has to confirm on the PC, see <see cref="IWebcamClient.AnswerPairing"/>.</param>
public sealed record PairingPrompt(string PhoneName, string Code, Link Link, bool ConfirmHere);

/// <param name="Text">Content of the QR code.</param>
public sealed record Invitation(string Text, DateTimeOffset ExpiresAt);

/// <summary>Numbers for the connected phone, updated about once per second.</summary>
/// <param name="LatencyMs">From the capture on the phone to the decoded picture on the PC. Null until it is known.</param>
/// <param name="LostFrames">Frames the phone captured, but dropped since the stream started.</param>
/// <param name="SoundLatencyMs">From the capture on the phone to the virtual microphone. Null without sound.</param>
public sealed record Statistics(
    int Width,
    int Height,
    double FramesPerSecond,
    double KilobitsPerSecond,
    double? LatencyMs,
    double? RoundTripMs,
    long LostFrames,
    double? SoundLatencyMs = null);

/// <param name="Viewers">Programs that use the virtual camera right now.</param>
/// <param name="Detail">Technical detail for a failure, in English.</param>
public sealed record VirtualCameraStatus(VirtualCameraState State, int Viewers = 0, string? Detail = null);

public enum VirtualCameraState
{
    Stopped,
    Running,

    /// <summary>The camera DLL is not registered. The installer does this.</summary>
    NotInstalled,

    /// <summary>The privacy settings of Windows do not let desktop programs use cameras.</summary>
    NotAllowed,

    /// <summary>Needs Windows 11.</summary>
    Unsupported,
    Failed,
}

/// <param name="Name">What the microphone is called in other programs. Null if there is none.</param>
/// <param name="Listeners">Programs that use the virtual microphone right now.</param>
/// <param name="Detail">Technical detail for a failure, in English.</param>
public sealed record VirtualMicrophoneStatus(VirtualMicrophoneState State, string? Name = null, int Listeners = 0, string? Detail = null);

public enum VirtualMicrophoneState
{
    Unknown,
    Ready,

    /// <summary>There is no audio driver to play the sound into. See <see cref="IWebcamClient.InstallVirtualMicrophoneAsync"/>.</summary>
    NotInstalled,

    /// <summary>The audio driver is installed, but only works after a restart of Windows.</summary>
    RestartNeeded,
    Failed,
}

public enum AdbState
{
    Unknown,
    Ready,

    /// <summary>adb was not found, so USB does not work. See <see cref="IWebcamClient.InstallAdbAsync"/>.</summary>
    Missing,
    Failed,
}

public sealed record ClientOptions
{
    /// <summary>Connect to a paired phone as soon as it can be reached.</summary>
    public bool ConnectAutomatically { get; init; } = true;

    /// <summary>Let camera and microphone of the phone run only while a program uses them or the preview is visible.</summary>
    public bool OnDemand { get; init; } = true;

    /// <summary>Use the sound of the phone. The microphone also has to be switched on on the phone.</summary>
    public bool Microphone { get; init; } = true;

    /// <summary>Factor from 0 to 4 for the loudness of the sound. 1 leaves it as it comes from the phone.</summary>
    public double MicrophoneVolume { get; init; } = 1;
}
