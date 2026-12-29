using PhoneWebcam.Core;

namespace PhoneWebcam.Simulator;

/// <summary>The cameras of the simulated phone and the settings they accept.</summary>
internal static class PhoneCameras
{
    private const int MinBitrate = 500;
    private const int MaxBitrate = 40_000;

    private static readonly VideoMode[] MainModes = [new(1280, 720, [24, 30, 60]), new(1920, 1080, [24, 30, 60])];
    private static readonly VideoMode[] OtherModes = [new(1280, 720, [24, 30]), new(1920, 1080, [24, 30])];
    private static readonly ExposureRange Exposure = new(-2, 2, 0.1667);

    public static readonly IReadOnlyList<CameraInfo> All =
    [
        new("0", Facing.Back, CameraKind.Main, 26, new ZoomRange(0.6, 8), Exposure, Torch: true, MainModes),
        new("1", Facing.Front, CameraKind.Front, 24, new ZoomRange(1, 4), Exposure, Torch: false, OtherModes),
        new("2", Facing.Back, CameraKind.Ultrawide, 13, new ZoomRange(1, 4), Exposure, Torch: false, OtherModes),
    ];

    public static readonly StreamSettings Defaults = new(
        "0", 1280, 720, 30, 0, 1, 0, Torch: false, Focus.Auto, Mirror: false, Framing.Fill, Orientation.Auto, 0);

    public static CameraInfo Find(string id) => All.First(camera => camera.Id == id);

    /// <summary>How the sensor is built in, in degrees. These are the values of most phones.</summary>
    public static int SensorOrientation(Facing facing) => facing == Facing.Front ? 270 : 90;

    /// <summary>What the encoder uses for a picture of this kind when the setting is 0.</summary>
    public static int Bitrate(StreamSettings settings) =>
        settings.Bitrate != 0 ? settings.Bitrate : (settings.Height > 720 ? 10_000 : 6_000) * (settings.Fps > 30 ? 3 : 2) / 2;

    /// <summary>Applies a change as far as possible.</summary>
    /// <param name="isSupported">False if the camera or the mode does not exist. Everything else still applies.</param>
    public static StreamSettings Apply(StreamSettings settings, SettingsChange change, out bool isSupported)
    {
        var camera = All.FirstOrDefault(camera => camera.Id == (change.Camera ?? settings.Camera));
        isSupported = camera is not null;
        camera ??= Find(settings.Camera);

        var (width, height, fps) = (change.Width ?? settings.Width, change.Height ?? settings.Height, change.Fps ?? settings.Fps);
        if (!HasMode(camera, width, height, fps))
        {
            isSupported &= (change.Width, change.Height, change.Fps) is (null, null, null);
            (width, height, fps) = ClosestMode(camera, settings);
        }

        var bitrate = change.Bitrate ?? settings.Bitrate;
        return new StreamSettings(
            camera.Id,
            width,
            height,
            fps,
            bitrate <= 0 ? 0 : Math.Clamp(bitrate, MinBitrate, MaxBitrate),
            Math.Clamp(change.Zoom ?? settings.Zoom, camera.Zoom.Min, camera.Zoom.Max),
            Math.Clamp(change.Exposure ?? settings.Exposure, camera.Exposure.Min, camera.Exposure.Max),
            camera.Torch && (change.Torch ?? settings.Torch),
            change.Focus ?? settings.Focus,
            change.Mirror ?? settings.Mirror,
            change.Framing ?? settings.Framing,
            change.Orientation ?? settings.Orientation,
            Math.Clamp(change.Tilt ?? settings.Tilt, -45, 45));
    }

    private static bool HasMode(CameraInfo camera, int width, int height, int fps) =>
        camera.Modes.Any(mode => mode.Width == width && mode.Height == height && mode.Fps.Contains(fps));

    private static (int Width, int Height, int Fps) ClosestMode(CameraInfo camera, StreamSettings wanted)
    {
        var mode = camera.Modes.MinBy(mode => Math.Abs(mode.Height - wanted.Height))!;
        return (mode.Width, mode.Height, mode.Fps.MinBy(fps => Math.Abs(fps - wanted.Fps)));
    }
}
