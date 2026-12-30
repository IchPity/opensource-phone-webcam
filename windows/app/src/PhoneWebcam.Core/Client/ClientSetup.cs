using System.Diagnostics;
using PhoneWebcam.Core.Camera;
using PhoneWebcam.Core.Session;
using PhoneWebcam.Core.Usb;

namespace PhoneWebcam.Core.Client;

/// <summary>Where the client works, and how patient it is.</summary>
internal sealed record ClientSetup
{
    /// <summary>The setup of the real program. No test may use it.</summary>
    public static ClientSetup OfTheProgram => new()
    {
        AdbPort = int.TryParse(Environment.GetEnvironmentVariable(AdbProgram.PortVariable), out var port) ? port : 5037,
        AdbFolders = AdbProgram.UsualFolders,
    };

    public string DataFolder { get; init; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenSourcePhoneWebcam");

    /// <summary>Where the virtual camera gets its pictures.</summary>
    public string PipeName { get; init; } = FramePipe.NameOf(Process.GetCurrentProcess().SessionId);

    /// <summary>Under which the DLL of the virtual camera is registered.</summary>
    public string CameraClassId { get; init; } = "{124d9465-cbc4-4f96-b4b9-20078afe19f4}";

    public SessionLimits Limits { get; init; } = new();

    /// <summary>Where the adb server listens. Zero is nowhere, so that a test which forgets to set this never reaches a real phone.</summary>
    public int AdbPort { get; init; }

    /// <summary>Where to look for adb if no server is running, apart from the data folder.</summary>
    public IReadOnlyList<string> AdbFolders { get; init; } = [];

    /// <summary>How long the camera of the phone stays on after its last use, so that switching between programs is quick.</summary>
    public TimeSpan CameraGrace { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>After this time, a lost connection counts as ended. The search for the phone goes on quietly.</summary>
    public TimeSpan ReconnectPatience { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Between two attempts on the same route that nobody has asked for, and between two looks at the phones on a cable.</summary>
    public TimeSpan SearchPause { get; init; } = TimeSpan.FromSeconds(10);
}
