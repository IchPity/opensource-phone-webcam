using PhoneWebcam.App.Text;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Demo;

public sealed record DemoState(string Name, ClientState State);

/// <summary>Every state the user interface has to deal with, for the demo, screenshots and tests.</summary>
public static class DemoStates
{
    public const string PhoneId = "a1b2c3d4e5f60718";
    public const string PhoneName = "Pixel 8";

    public static VirtualMicrophoneStatus VirtualMicrophone { get; } = new(VirtualMicrophoneState.Ready, "CABLE Output (VB-Audio Virtual Cable)");

    public static IReadOnlyList<CameraInfo> Cameras { get; } =
    [
        Camera("0", Facing.Back, CameraKind.Main, 26, new(0.6, 8), torch: true, fullHdFps: [24, 30, 60]),
        Camera("2", Facing.Back, CameraKind.Ultrawide, 13, new(1, 4), torch: false, fullHdFps: [24, 30]),
        Camera("3", Facing.Back, CameraKind.Tele, 112, new(1, 5), torch: true, fullHdFps: [24, 30]),
        Camera("1", Facing.Front, CameraKind.Front, 24, new(1, 4), torch: false, fullHdFps: [24, 30]),
    ];

    public static StreamSettings Settings { get; } = new(
        "0", 1280, 720, 30, 0, 1, 0, false, Focus.Auto, false, Framing.Fill, Orientation.Auto, 0);

    public static PhoneStatus Status { get; } = new(
        true, 1280, 720, 30, 6000, 29.9, 0, Position.Right, 90, 180, 81, true, Thermal.Normal, null);

    /// <summary>A fresh installation on a PC with adb.</summary>
    public static ClientState FirstStart { get; } = new()
    {
        Adb = AdbState.Ready,
        VirtualCamera = new(VirtualCameraState.Running),
        VirtualMicrophone = new(VirtualMicrophoneState.NotInstalled),
    };

    public static ClientState Waiting { get; } = FirstStart with { Phones = [Phone()] };

    public static ClientState Live { get; } = Waiting with
    {
        Phones = [Phone(Ready(Link.Usb))],
        Connection = new() { Phase = ConnectionPhase.Streaming, PhoneId = PhoneId, PhoneName = PhoneName, Link = Link.Usb },
        Cameras = Cameras,
        HasOrientationSensor = true,
        Settings = Settings,
        PhoneStatus = Status,
        Statistics = new(1280, 720, 29.9, 6040, 74, 3, 2),
    };

    /// <summary>In a call: a program shows the picture and listens.</summary>
    public static ClientState LiveInProgram { get; } = Live with
    {
        VirtualCamera = new(VirtualCameraState.Running, 1),
        VirtualMicrophone = VirtualMicrophone with { Listeners = 1 },
        PhoneStatus = Status with { Microphone = MicrophoneState.On },
    };

    public static ClientState LiveOverWiFi { get; } = LiveInProgram with
    {
        Phones = [Phone(Ready(Link.WiFi))],
        Connection = Live.Connection with { Link = Link.WiFi },
        PhoneStatus = Status with { Charging = false, Battery = 64 },
        Statistics = new(1280, 720, 29.4, 5870, 112, 9, 14),
    };

    public static ClientState Reconnecting { get; } = Live with
    {
        Phones = [Phone()],
        Connection = Live.Connection with { Phase = ConnectionPhase.Reconnecting, Problem = ConnectionProblem.LinkLost },
        PhoneStatus = null,
        Statistics = null,
    };

    public static ClientState PairingByCable { get; } = Pairing(Link.Usb);

    public static ClientState PairingOverWiFi { get; } = Pairing(Link.WiFi);

    public static ClientState NoOrientationSensor { get; } = Live with
    {
        HasOrientationSensor = false,
        Settings = Settings with { Orientation = Orientation.Right },
        PhoneStatus = Status with { Position = Position.Unknown, Angle = null },
    };

    /// <summary>A camera that can do nothing but film.</summary>
    public static ClientState SimpleCamera { get; } = Live with
    {
        Cameras = [new("0", Facing.Back, CameraKind.Main, 0, new(1, 1), new(0, 0, 0), false, [new(1280, 720, [30])])],
    };

    public static ClientState AdbMissing { get; } = Waiting with { Adb = AdbState.Missing };

    public static ClientState WithRoute(RouteState route, bool isPaired = true) =>
        Waiting with { Phones = [Phone(new Route(Link.Usb, "USB", route)) with { IsPaired = isPaired }] };

    public static ClientState With(StreamProblem problem) => Live with
    {
        Connection = Live.Connection with { Phase = ConnectionPhase.Connected },
        PhoneStatus = Status with { Streaming = false, Problem = problem },
        Statistics = null,
    };

    public static ClientState With(ConnectionProblem problem) => Waiting with
    {
        Connection = new() { PhoneId = PhoneId, PhoneName = PhoneName, Problem = problem },
    };

    public static ClientState With(VirtualCameraState camera) => Live with { VirtualCamera = new(camera) };

    public static ClientState With(VirtualMicrophoneState microphone) => Live with { VirtualMicrophone = new(microphone) };

    /// <summary>The microphone of the phone, while no program listens yet.</summary>
    public static ClientState With(MicrophoneState microphone) => Live with
    {
        VirtualMicrophone = VirtualMicrophone,
        PhoneStatus = Status with { Microphone = microphone },
    };

    /// <summary>All states under the names that the user interface gives them.</summary>
    public static IEnumerable<DemoState> All(Texts texts)
    {
        yield return new(texts["Picture_Live"], Live);
        yield return new($"{texts["Picture_Live"]}, {texts["Programs_One"]}", LiveInProgram);
        yield return new($"{texts["Picture_Live"]}, {texts["Path_WiFi"]}", LiveOverWiFi);
        yield return new(texts["Position_NoSensor"], NoOrientationSensor);
        yield return new($"{texts["Picture_Live"]}, {texts["Camera_Main"]}", SimpleCamera);
        yield return new(texts["Guide_Title"], FirstStart);
        yield return new(texts.Format("Wait_Away_Title", PhoneName), Waiting);
        yield return new(texts["Adb_Missing_Title"], AdbMissing);
        yield return new(texts["Adb_Failed_Title"], Waiting with { Adb = AdbState.Failed });
        yield return new(texts["Route_Unauthorized_Title"], WithRoute(RouteState.Unauthorized));
        yield return new(texts["Route_Offline_Title"], WithRoute(RouteState.Offline));
        yield return new(texts["Route_AppNotOn_Title"], WithRoute(RouteState.AppNotOn));
        yield return new(texts.Format("Wait_Ready_Title", PhoneName), WithRoute(RouteState.Ready));
        yield return new(texts.Format("Wait_New_Title", PhoneName), WithRoute(RouteState.Ready, isPaired: false));
        yield return new(texts["Path_Connecting"], Waiting with { Connection = Live.Connection with { Phase = ConnectionPhase.Connecting } });
        yield return new($"{texts["Path_Pairing"]} {texts["Path_Usb"]}", PairingByCable);
        yield return new($"{texts["Path_Pairing"]} {texts["Path_WiFi"]}", PairingOverWiFi);
        yield return new(texts["Path_Reconnecting"], Reconnecting);
        yield return new(texts["Hot_Title"], Live with { PhoneStatus = Status with { Thermal = Thermal.Hot } });
        yield return new(texts["BatteryLow_Title"], LiveOverWiFi with { PhoneStatus = Status with { Charging = false, Battery = 9 } });

        foreach (var problem in Enum.GetValues<StreamProblem>())
        {
            yield return new(texts[$"Stream_{problem}_Title"], With(problem));
        }

        foreach (var problem in Enum.GetValues<ConnectionProblem>())
        {
            yield return new(texts[$"Problem_{problem}_Title"], With(problem));
        }

        foreach (var camera in Enum.GetValues<VirtualCameraState>().Where(camera => camera > VirtualCameraState.Running))
        {
            yield return new(texts[$"Camera_{camera}_Title"], With(camera));
        }

        yield return Sound("Microphone_SetUp", With(VirtualMicrophoneState.NotInstalled));
        yield return Sound("MicrophoneSetup_RestartNeeded_Title", With(VirtualMicrophoneState.RestartNeeded));
        yield return Sound("MicrophoneSetup_Broken_Title", With(VirtualMicrophoneState.Failed));
        yield return Sound("Microphone_PhoneOff", With(MicrophoneState.Off));
        yield return Sound("Microphone_Unused", With(MicrophoneState.On));
        yield return Sound("Microphone_Listener", LiveInProgram);
        yield return Sound("Microphone_Silenced", With(MicrophoneState.Silenced));
        yield return Sound("Microphone_PhoneFailed", With(MicrophoneState.Failed));

        DemoState Sound(string text, ClientState state) => new($"{texts["Microphone"]}: {texts.Format(text, "CABLE Output")}", state);
    }

    public static Phone Phone(params Route[] routes) => new(PhoneId, PhoneName, "Google Pixel 8", true, routes);

    public static Route Ready(Link link) => new(link, link == Link.Usb ? "USB" : "192.168.0.23:47653", RouteState.Ready);

    private static ClientState Pairing(Link link) => Waiting with
    {
        Phones = [Phone(Ready(link)) with { IsPaired = false }],
        Connection = new() { Phase = ConnectionPhase.Pairing, PhoneId = PhoneId, PhoneName = PhoneName, Link = link },
        Pairing = new(PhoneName, "048213", link, ConfirmHere: link == Link.WiFi),
    };

    private static CameraInfo Camera(
        string id, Facing facing, CameraKind kind, int focalLength, ZoomRange zoom, bool torch, IReadOnlyList<int> fullHdFps) =>
        new(id, facing, kind, focalLength, zoom, new(-2, 2, 1.0 / 6), torch,
            [new(1280, 720, [24, 30, 60]), new(1920, 1080, fullHdFps)]);
}
