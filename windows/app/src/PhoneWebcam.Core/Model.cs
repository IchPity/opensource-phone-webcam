using System.Text.Json.Serialization;
using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core;

// Data that both the messages and the user interface work with. See protocol/PROTOCOL.md.

[JsonConverter(typeof(WordConverter<Facing>))]
public enum Facing
{
    [JsonStringEnumMemberName("back")] Back,
    [JsonStringEnumMemberName("front")] Front,
    [JsonStringEnumMemberName("external")] External,
}

[JsonConverter(typeof(WordConverter<CameraKind>))]
public enum CameraKind
{
    [JsonStringEnumMemberName("main")] Main,
    [JsonStringEnumMemberName("ultrawide")] Ultrawide,
    [JsonStringEnumMemberName("tele")] Tele,
    [JsonStringEnumMemberName("front")] Front,
    [JsonStringEnumMemberName("other")] Other,
}

/// <param name="FocalLength">35 mm equivalent in millimeters, 0 if unknown.</param>
public sealed record CameraInfo(
    string Id,
    Facing Facing,
    CameraKind Kind,
    int FocalLength,
    ZoomRange Zoom,
    ExposureRange Exposure,
    bool Torch,
    IReadOnlyList<VideoMode> Modes);

public sealed record ZoomRange(double Min, double Max);

/// <summary>Exposure compensation in EV. Min = Max = 0 if the camera does not support it.</summary>
public sealed record ExposureRange(double Min, double Max, double Step);

public sealed record VideoMode(int Width, int Height, IReadOnlyList<int> Fps);

/// <summary>Where the rotation of the picture comes from.</summary>
[JsonConverter(typeof(WordConverter<Orientation>))]
public enum Orientation
{
    /// <summary>Follows gravity in steps of 90 degrees.</summary>
    [JsonStringEnumMemberName("auto")] Auto,

    /// <summary>Follows gravity continuously and keeps the horizon level.</summary>
    [JsonStringEnumMemberName("level")] Level,
    [JsonStringEnumMemberName("up")] Up,
    [JsonStringEnumMemberName("right")] Right,
    [JsonStringEnumMemberName("down")] Down,
    [JsonStringEnumMemberName("left")] Left,
}

/// <summary>How the phone is held: the direction in which its top edge points, seen from the front.</summary>
[JsonConverter(typeof(WordConverter<Position>))]
public enum Position
{
    [JsonStringEnumMemberName("up")] Up,
    [JsonStringEnumMemberName("right")] Right,
    [JsonStringEnumMemberName("down")] Down,
    [JsonStringEnumMemberName("left")] Left,
    [JsonStringEnumMemberName("flat")] Flat,
    [JsonStringEnumMemberName("unknown")] Unknown,
}

[JsonConverter(typeof(WordConverter<Framing>))]
public enum Framing
{
    /// <summary>No borders, the edges are cut off.</summary>
    [JsonStringEnumMemberName("fill")] Fill,

    /// <summary>The whole picture with black borders.</summary>
    [JsonStringEnumMemberName("fit")] Fit,

    /// <summary>The whole picture with blurred borders.</summary>
    [JsonStringEnumMemberName("blur")] Blur,
}

[JsonConverter(typeof(WordConverter<Focus>))]
public enum Focus
{
    [JsonStringEnumMemberName("auto")] Auto,
    [JsonStringEnumMemberName("locked")] Locked,
}

public sealed record StreamSettings(
    string Camera,
    int Width,
    int Height,
    int Fps,
    int Bitrate,
    double Zoom,
    double Exposure,
    bool Torch,
    Focus Focus,
    bool Mirror,
    Framing Framing,
    Orientation Orientation,
    double Tilt);

/// <summary>A partial change of <see cref="StreamSettings"/>. Null leaves a setting as it is.</summary>
public sealed record SettingsChange
{
    public string? Camera { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public int? Fps { get; init; }
    public int? Bitrate { get; init; }
    public double? Zoom { get; init; }
    public double? Exposure { get; init; }
    public bool? Torch { get; init; }
    public Focus? Focus { get; init; }
    public bool? Mirror { get; init; }
    public Framing? Framing { get; init; }
    public Orientation? Orientation { get; init; }
    public double? Tilt { get; init; }
}

/// <summary>Why there is no picture although one was asked for.</summary>
[JsonConverter(typeof(WordConverter<StreamProblem>))]
public enum StreamProblem
{
    [JsonStringEnumMemberName("camera_in_use")] CameraInUse,
    [JsonStringEnumMemberName("camera_disabled")] CameraDisabled,
    [JsonStringEnumMemberName("camera_permission")] CameraPermission,
    [JsonStringEnumMemberName("camera_failed")] CameraFailed,
    [JsonStringEnumMemberName("encoder_failed")] EncoderFailed,
    [JsonStringEnumMemberName("too_hot")] TooHot,
}

/// <summary>What the microphone of the phone is doing.</summary>
[JsonConverter(typeof(WordConverter<MicrophoneState>))]
public enum MicrophoneState
{
    /// <summary>The user has not switched it on. That is only possible on the phone.</summary>
    [JsonStringEnumMemberName("off")] Off,

    /// <summary>Switched on, but it does not run because nobody asked for sound.</summary>
    [JsonStringEnumMemberName("ready")] Ready,
    [JsonStringEnumMemberName("on")] On,

    /// <summary>Android only delivers silence, for example during a phone call.</summary>
    [JsonStringEnumMemberName("silenced")] Silenced,
    [JsonStringEnumMemberName("failed")] Failed,
}

[JsonConverter(typeof(WordConverter<Thermal>))]
public enum Thermal
{
    [JsonStringEnumMemberName("normal")] Normal,
    [JsonStringEnumMemberName("warm")] Warm,
    [JsonStringEnumMemberName("hot")] Hot,
}

/// <param name="Angle">Measured clockwise rotation of the phone in degrees. Null when flat or unknown.</param>
/// <param name="Rotation">Clockwise rotation currently applied to the raw camera picture.</param>
/// <param name="Battery">Percent.</param>
public sealed record PhoneStatus(
    bool Streaming,
    int Width,
    int Height,
    int Fps,
    int Bitrate,
    double MeasuredFps,
    long Dropped,
    Position Position,
    double? Angle,
    double Rotation,
    int Battery,
    bool Charging,
    Thermal Thermal,
    StreamProblem? Problem,
    MicrophoneState Microphone = MicrophoneState.Off);
