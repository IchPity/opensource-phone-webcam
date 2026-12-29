using PhoneWebcam.Core;

namespace PhoneWebcam.App.Demo;

/// <summary>Works out what a real phone would measure and do, see "Position of the phone" in protocol/PROTOCOL.md.</summary>
public sealed class DemoPhone
{
    private double _angleInUse;

    /// <summary>Clockwise rotation of the phone in degrees, null while it lies flat.</summary>
    public double? Angle { get; private set; } = 90;

    public Position Position { get; private set; } = Position.Right;

    public void Turn(double? angle)
    {
        Angle = angle is { } degrees ? Normalize(degrees) : null;
        if (Angle is not { } measured)
        {
            Position = Position.Flat;
            return;
        }

        // The position changes only well beyond the diagonal, so that it does not flicker.
        if (Position is Position.Flat || Math.Abs(Difference(measured, DegreesOf(Position))) > 55)
        {
            Position = (Position)((int)Math.Round(measured / 90) % 4);
        }

        _angleInUse = measured;
    }

    /// <summary>The clockwise rotation of the camera picture, and how far the finished picture is from upright.</summary>
    public (double Rotation, double Lean) Apply(StreamSettings settings, Facing facing)
    {
        var used = settings.Orientation switch
        {
            Orientation.Up => 0,
            Orientation.Right => 90,
            Orientation.Down => 180,
            Orientation.Left => 270,
            Orientation.Level => _angleInUse,
            _ => Position is Position.Flat ? Math.Round(_angleInUse / 90) * 90 : DegreesOf(Position),
        };
        var direction = facing == Facing.Front ? -1 : 1;
        var rotation = Normalize(DemoCamera.SensorOrientation + direction * used + settings.Tilt);
        var lean = direction * Difference(used, _angleInUse) + settings.Tilt;
        return (rotation, lean);
    }

    private static double DegreesOf(Position position) => (int)position * 90;

    private static double Normalize(double degrees) => (degrees % 360 + 360) % 360;

    /// <summary>The short way from b to a, between -180 and 180 degrees.</summary>
    private static double Difference(double a, double b) => Normalize(a - b + 180) - 180;
}
