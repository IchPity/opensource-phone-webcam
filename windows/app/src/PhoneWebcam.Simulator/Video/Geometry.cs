using PhoneWebcam.Core;

namespace PhoneWebcam.Simulator.Video;

/// <summary>The formulas under "Position of the phone" in protocol/PROTOCOL.md. All angles are clockwise degrees.</summary>
internal static class Geometry
{
    /// <summary>How far the phone is turned, from the accelerometer.</summary>
    public static double MeasuredAngle(double x, double y) => Normalize(double.RadiansToDegrees(Math.Atan2(-x, y)));

    /// <summary>The share of gravity in the plane of the screen: 1 when the phone stands, 0 when it lies flat.</summary>
    public static double InPlaneShare(double x, double y, double z) =>
        double.Hypot(x, y) / Math.Sqrt((x * x) + (y * y) + (z * z));

    /// <summary>The rotation that turns the raw camera picture upright.</summary>
    public static double Rotation(Facing facing, int sensorOrientation, double angle, double tilt) =>
        Normalize(sensorOrientation + (facing == Facing.Front ? -angle : angle) + tilt);

    /// <summary>How much a camera picture has to be scaled to fill the output, or to fit into it.</summary>
    public static double Scale(bool fill, double width, double height, double outputWidth, double outputHeight, double rotation)
    {
        var c = Math.Abs(Math.Cos(double.DegreesToRadians(rotation)));
        var s = Math.Abs(Math.Sin(double.DegreesToRadians(rotation)));
        return fill
            ? Math.Max(((outputWidth * c) + (outputHeight * s)) / width, ((outputWidth * s) + (outputHeight * c)) / height)
            : Math.Min(outputWidth / ((width * c) + (height * s)), outputHeight / ((width * s) + (height * c)));
    }

    public static double Normalize(double degrees) => ((degrees % 360) + 360) % 360;

    /// <summary>The short way from one angle to another, between -180 and 180.</summary>
    public static double Difference(double from, double to) => Normalize(to - from + 180) - 180;

    public static Position NearestPosition(double angle) => (int)Math.Round(Normalize(angle) / 90) switch
    {
        1 => Position.Right,
        2 => Position.Down,
        3 => Position.Left,
        _ => Position.Up,
    };
}

/// <summary>Follows the accelerometer for the orientations "auto" and "level".</summary>
internal sealed class PositionFollower
{
    private const double FlatBelow = 0.34;
    private const double StandingAbove = 0.42;
    private const double SwitchDistance = 55;

    private static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan Smoothing = TimeSpan.FromMilliseconds(80);

    private TimeSpan? _lastUpdate;
    private TimeSpan? _awaySince;

    public bool IsFlat { get; private set; }

    /// <summary>The measured angle. Keeps its value while the phone lies flat.</summary>
    public double Measured { get; private set; }

    /// <summary>For "auto": one of the four upright positions.</summary>
    public Position Position { get; private set; } = Position.Up;

    /// <summary>For "level": the measured angle without its trembling.</summary>
    public double Level { get; private set; }

    public void Update(double x, double y, double z, TimeSpan now)
    {
        var share = Geometry.InPlaneShare(x, y, z);
        IsFlat = IsFlat ? share <= StandingAbove : share < FlatBelow;
        if (IsFlat)
        {
            _awaySince = null;
            return;
        }

        Measured = Geometry.MeasuredAngle(x, y);
        if (_lastUpdate is null)
        {
            Position = Geometry.NearestPosition(Measured);
            Level = Measured;
        }
        else
        {
            var weight = 1 - Math.Exp(-(now - _lastUpdate.Value) / Smoothing);
            Level = Geometry.Normalize(Level + (weight * Geometry.Difference(Level, Measured)));
        }

        _lastUpdate = now;
        if (Math.Abs(Geometry.Difference((int)Position * 90, Measured)) <= SwitchDistance)
        {
            _awaySince = null;
            return;
        }

        _awaySince ??= now;
        if (now - _awaySince >= SettleTime)
        {
            Position = Geometry.NearestPosition(Measured);
            _awaySince = null;
        }
    }
}
