using PhoneWebcam.Core;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Simulator;

/// <summary>How the simulated phone is held. It turns as fast as a hand would do it, not in one step.</summary>
internal sealed class PhoneSensor(bool exists)
{
    private const double DegreesPerSecond = 360;
    private const double Gravity = 9.81;

    private readonly PositionFollower _follower = new();
    private TimeSpan _lastUpdate;

    /// <summary>The angle the phone is turning to.</summary>
    public double Target { get; set; }

    public bool IsFlat { get; set; }

    /// <summary>How the phone is really held, whatever the sensor says.</summary>
    public double Angle { get; private set; }

    public Position Position =>
        !exists ? Position.Unknown : _follower.IsFlat ? Position.Flat : Geometry.NearestPosition(_follower.Measured);

    /// <summary>Null when flat or without a sensor.</summary>
    public double? Measured => exists && !_follower.IsFlat ? _follower.Measured : null;

    /// <summary>The angle D of protocol/PROTOCOL.md for a setting.</summary>
    public double AngleFor(Orientation orientation) => orientation switch
    {
        Orientation.Auto => exists ? (int)_follower.Position * 90 : 0,
        Orientation.Level => exists ? _follower.Level : 0,
        Orientation.Right => 90,
        Orientation.Down => 180,
        Orientation.Left => 270,
        _ => 0,
    };

    public void Update(TimeSpan now)
    {
        var step = DegreesPerSecond * (now - _lastUpdate).TotalSeconds;
        var rest = Geometry.Difference(Angle, Target);
        Angle = Geometry.Normalize(Math.Abs(rest) <= step ? Target : Angle + Math.CopySign(step, rest));
        _lastUpdate = now;

        var (sin, cos) = Math.SinCos(double.DegreesToRadians(Angle));
        var inPlane = IsFlat ? 0.05 : 0.98;
        _follower.Update(
            -sin * inPlane * Gravity,
            cos * inPlane * Gravity,
            Math.Sqrt(1 - (inPlane * inPlane)) * Gravity,
            now);
    }
}
