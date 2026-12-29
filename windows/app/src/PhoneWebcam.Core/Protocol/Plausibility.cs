namespace PhoneWebcam.Core.Protocol;

/// <summary>Checks the numbers in messages, so that nobody behind the parser has to expect nonsense from a phone.</summary>
internal static class Plausibility
{
    public const int MinSize = 16;
    public const int MaxWidth = 3840;
    public const int MaxHeight = 2160;

    private const int MaxCameras = 32;
    private const int MaxModes = 128;
    private const int MaxFps = 240;
    private const int MaxIdLength = 64;

    public static bool Check(object message) => message switch
    {
        Hello hello => hello.Protocol.Min >= 1 && hello.Protocol.Max >= hello.Protocol.Min,
        Capabilities capabilities => capabilities.Cameras.Count <= MaxCameras && capabilities.Cameras.All(IsCamera),
        SettingsReport report => IsSettings(report.Settings),
        PhoneStatus status => IsStatus(status),
        _ => true,
    };

    public static bool IsPictureSize(int width, int height) =>
        width is >= MinSize and <= MaxWidth && height is >= MinSize and <= MaxHeight && width % 2 == 0 && height % 2 == 0;

    // The JSON parser lets null through in lists, whatever the type says.
    private static bool IsCamera(CameraInfo? camera) =>
        camera is not null
        && IsId(camera.Id)
        && camera.FocalLength >= 0
        && double.IsFinite(camera.Zoom.Max) && camera.Zoom.Min > 0 && camera.Zoom.Max >= camera.Zoom.Min
        && double.IsFinite(camera.Exposure.Min) && double.IsFinite(camera.Exposure.Max) && camera.Exposure.Max >= camera.Exposure.Min
        && double.IsFinite(camera.Exposure.Step) && camera.Exposure.Step >= 0
        && camera.Modes.Count <= MaxModes
        && camera.Modes.All(IsMode);

    private static bool IsMode(VideoMode? mode) =>
        mode is not null && IsPictureSize(mode.Width, mode.Height) && mode.Fps.All(fps => fps is >= 1 and <= MaxFps);

    private static bool IsSettings(StreamSettings settings) =>
        IsId(settings.Camera)
        && IsPictureSize(settings.Width, settings.Height)
        && settings.Fps is >= 1 and <= MaxFps
        && settings.Bitrate >= 0
        && double.IsFinite(settings.Zoom) && settings.Zoom > 0
        && double.IsFinite(settings.Exposure)
        && settings.Tilt is >= -45 and <= 45;

    private static bool IsStatus(PhoneStatus status) =>
        status is { Width: >= 0, Height: >= 0, Fps: >= 0, Bitrate: >= 0, Dropped: >= 0, MeasuredFps: >= 0, Battery: >= 0 and <= 100 }
        && double.IsFinite(status.MeasuredFps)
        && double.IsFinite(status.Rotation)
        && double.IsFinite(status.Angle ?? 0);

    private static bool IsId(string id) => id.Length is >= 1 and <= MaxIdLength;
}
