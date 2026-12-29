using System.Text.Json;
using PhoneWebcam.Simulator.Video;

namespace PhoneWebcam.Core.Tests.Simulator;

public class GeometryTests
{
    private static readonly JsonElement Vector = Vectors.Load("geometry.json");

    public static TheoryData<string> Sequences =>
        [.. Vector.GetProperty("auto").EnumerateArray().Select(sequence => sequence.Text("name"))];

    [Fact]
    public void Measured_angle_matches_the_vectors()
    {
        foreach (var vector in Vector.GetProperty("measuredAngle").EnumerateArray())
        {
            var (x, y, z) = (Number(vector, "x"), Number(vector, "y"), Number(vector, "z"));
            Assert.Equal(0, Geometry.Difference(Number(vector, "angle"), Geometry.MeasuredAngle(x, y)), 0.06);
            Assert.Equal(Number(vector, "inPlaneShare"), Geometry.InPlaneShare(x, y, z), 0.0001);
        }
    }

    [Fact]
    public void Rotation_matches_the_vectors()
    {
        foreach (var vector in Vector.GetProperty("rotation").EnumerateArray())
        {
            var facing = Enum.Parse<Facing>(vector.Text("facing"), ignoreCase: true);
            var rotation = Geometry.Rotation(facing, (int)Number(vector, "sensorOrientation"), Number(vector, "angle"), Number(vector, "tilt"));
            Assert.Equal(Number(vector, "rotation"), rotation, 0.0001);
        }
    }

    [Fact]
    public void Scale_matches_the_vectors()
    {
        foreach (var vector in Vector.GetProperty("scale").EnumerateArray())
        {
            var (source, output) = (vector.GetProperty("source"), vector.GetProperty("output"));
            foreach (var framing in new[] { "fill", "fit" })
            {
                var scale = Geometry.Scale(
                    framing == "fill",
                    source[0].GetDouble(), source[1].GetDouble(), output[0].GetDouble(), output[1].GetDouble(),
                    Number(vector, "rotation"));
                Assert.Equal(Number(vector, framing), scale, 0.00001);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Sequences))]
    public void Automatic_position_matches_the_vectors(string name)
    {
        var sequence = Vector.GetProperty("auto").EnumerateArray().Single(sequence => sequence.Text("name") == name);
        var follower = new PositionFollower();
        var now = TimeSpan.Zero;
        foreach (var step in sequence.GetProperty("steps").EnumerateArray())
        {
            var gravity = step.GetProperty("accelerometer");
            var end = now + TimeSpan.FromMilliseconds(Number(step, "ms"));
            for (; now < end; now += TimeSpan.FromMilliseconds(20))
            {
                follower.Update(gravity[0].GetDouble(), gravity[1].GetDouble(), gravity[2].GetDouble(), now);
            }

            Assert.Equal(step.Text("expect"), follower.Position.ToString().ToLowerInvariant());
        }
    }

    [Fact]
    public void Level_takes_the_short_way_across_zero()
    {
        var follower = new PositionFollower();
        for (var ms = 0; ms <= 1000; ms += 20)
        {
            var angle = double.DegreesToRadians(ms < 500 ? 350 : 10);
            follower.Update(-Math.Sin(angle) * 9.81, Math.Cos(angle) * 9.81, 0, TimeSpan.FromMilliseconds(ms));
            Assert.InRange(Math.Abs(Geometry.Difference(0, follower.Level)), 0, 10.01);
        }

        Assert.Equal(10, follower.Level, 0.1);
    }

    private static double Number(JsonElement element, string property) => element.GetProperty(property).GetDouble();
}
