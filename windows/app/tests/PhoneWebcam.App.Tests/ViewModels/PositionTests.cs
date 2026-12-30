using System.IO;
using System.Text.Json;
using PhoneWebcam.App.Demo;
using PhoneWebcam.App.ViewModels;
using PhoneWebcam.Core;

namespace PhoneWebcam.App.Tests.ViewModels;

public sealed class PositionTests
{
    private const string MainCamera = "0";
    private const string FrontCamera = "1";

    private readonly TestApp _app = new(DemoStates.Live);

    private PositionViewModel Position => _app.Model.Position;

    private StreamSettings Settings => _app.Client.State.Settings!;

    /// <summary>The protocol describes a phone from the side of its screen, the user looks into the camera.</summary>
    [Theory]
    [InlineData(MainCamera, 0, "Upright, charging port at the bottom")]
    [InlineData(MainCamera, 90, "On its side, charging port on the right")]
    [InlineData(MainCamera, 180, "Upside down, charging port at the top")]
    [InlineData(MainCamera, 270, "On its side, charging port on the left")]
    [InlineData(FrontCamera, 0, "Upright, charging port at the bottom")]
    [InlineData(FrontCamera, 90, "On its side, charging port on the left")]
    [InlineData(FrontCamera, 180, "Upside down, charging port at the top")]
    [InlineData(FrontCamera, 270, "On its side, charging port on the right")]
    public void Says_how_the_phone_lies_as_the_user_sees_it(string camera, double angle, string expected)
    {
        Use(settings => settings with { Camera = camera });

        _app.Client.TurnPhone(angle);

        Assert.Equal($"Detected: {expected}.", Position.Message);
        var detected = Assert.Single(new[] { Position.Top, Position.Right, Position.Bottom, Position.Left }, place => place.IsDetected);
        Assert.Equal(expected, detected.Name);
        Assert.Equal(detected.DrawnAngle, Normalize(Position.PhoneAngle));
    }

    [Theory]
    [InlineData(MainCamera, Orientation.Left)]
    [InlineData(FrontCamera, Orientation.Right)]
    public void Clicking_a_phone_on_the_dial_fixes_the_position_it_shows(string camera, Orientation expected)
    {
        Use(settings => settings with { Camera = camera });

        Position.Right.IsSelected = true;
        Answer();

        Assert.Equal(expected, Settings.Orientation);
        Assert.True(Position.IsFixed);
        Assert.True(Position.Right.IsSelected);
        Assert.False(Position.Left.IsSelected);
    }

    [Fact]
    public void Fixing_keeps_the_position_the_phone_has_right_now()
    {
        _app.Client.TurnPhone(180);

        Position.IsFixed = true;
        Answer();

        Assert.Equal(Orientation.Down, Settings.Orientation);
        Assert.Equal("Fixed: Upside down, charging port at the top.", Position.Message);
    }

    [Fact]
    public void Says_if_the_phone_no_longer_lies_in_its_fixed_position()
    {
        Position.IsFixed = true;
        Answer();

        _app.Client.TurnPhone(0);

        Assert.StartsWith("Fixed, but the phone lies differently", Position.Message);
    }

    [Fact]
    public void Phone_that_lies_flat_asks_for_its_position()
    {
        _app.Client.TurnPhone(null);

        Assert.True(Position.NeedsAnswer);
        Assert.StartsWith("Lying flat", Position.Message);

        Position.Top.IsSelected = true;
        Answer();

        Assert.False(Position.NeedsAnswer);
        Assert.Equal(Orientation.Up, Settings.Orientation);
    }

    [Fact]
    public void Phone_without_a_sensor_asks_for_its_position()
    {
        _app.Client.Show(DemoStates.NoOrientationSensor with { Settings = DemoStates.Settings });

        Assert.True(Position.NeedsAnswer);
        Assert.StartsWith("This phone cannot feel", Position.Message);
    }

    [Fact]
    public void Leaning_phone_is_pointed_to_the_setting_that_helps()
    {
        _app.Client.TurnPhone(70);
        Assert.Contains("Always level", Position.Message);
        Assert.Equal(20, Math.Abs(Position.Lean), 1);

        Position.IsLevel = true;
        Answer();

        Assert.Equal(Orientation.Level, Settings.Orientation);
        Assert.Equal(0, Position.Lean, 1);
    }

    [Fact]
    public void Hint_about_a_leaning_phone_does_not_flicker()
    {
        _app.Client.TurnPhone(90 - 8);
        var leaning = Position.Message;

        _app.Client.TurnPhone(90 - 5);
        Assert.Equal(leaning, Position.Message);

        _app.Client.TurnPhone(90 - 3);
        Assert.NotEqual(leaning, Position.Message);
    }

    [Fact]
    public void Drawing_turns_the_short_way_around()
    {
        _app.Client.TurnPhone(350);
        var before = Position.PhoneAngle;

        _app.Client.TurnPhone(10);

        Assert.Equal(20, Math.Abs(Position.PhoneAngle - before), 3);
    }

    [Theory]
    [InlineData(false, 7.5)]
    [InlineData(true, -7.5)]
    public void Tilt_goes_the_way_the_user_sees_it_even_in_a_mirrored_picture(bool isMirrored, double sent)
    {
        Use(settings => settings with { Mirror = isMirrored });

        Position.TiltPosition = 7.4;
        Answer();

        Assert.Equal(sent, Settings.Tilt);
        Assert.Equal(7.5, Position.TiltPosition);
        Assert.Equal(7.5, Position.Lean, 3);
        Assert.Equal("7.5°", Position.TiltText);
    }

    [Fact]
    public void Tilt_snaps_to_zero_only_on_the_way_there()
    {
        Position.TiltPosition = 2;
        Position.TiltPosition = 1;
        Assert.Equal(0, Position.TiltPosition);

        Position.TiltPosition = 1;
        Assert.Equal(1, Position.TiltPosition);

        Position.ResetTilt.Execute(null);
        Assert.False(Position.IsTilted);
    }

    [Fact]
    public void Each_way_to_fit_the_picture_is_sent_and_explained()
    {
        var hints = new HashSet<string> { Position.FramingHint };

        Position.IsFit = true;
        Answer();
        Assert.Equal(Framing.Fit, Settings.Framing);
        Assert.True(hints.Add(Position.FramingHint));

        Position.IsBlur = true;
        Answer();
        Assert.Equal(Framing.Blur, Settings.Framing);
        Assert.True(hints.Add(Position.FramingHint));
    }

    [Fact]
    public void Turns_the_picture_like_the_phone_does()
    {
        var vectors = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestVectors", "geometry.json"))).RootElement
            .GetProperty("rotation").EnumerateArray()
            .Where(vector => vector.GetProperty("sensorOrientation").GetInt32() == DemoCamera.SensorOrientation
                && vector.GetProperty("facing").GetString() is "back")
            .ToList();
        Assert.NotEmpty(vectors);

        foreach (var vector in vectors)
        {
            Use(settings => settings with { Orientation = Orientation.Level, Tilt = vector.GetProperty("tilt").GetDouble() });
            _app.Client.TurnPhone(vector.GetProperty("angle").GetDouble());

            var expected = vector.GetProperty("rotation").GetDouble();
            Assert.Equal(expected, Normalize(Position.Rotation), 1);
            Assert.Equal(expected, _app.Client.State.PhoneStatus!.Rotation, 1);
        }
    }

    private static double Normalize(double degrees) => (degrees % 360 + 360) % 360;

    private void Use(Func<StreamSettings, StreamSettings> change) =>
        _app.Client.Show(_app.Client.State with { Settings = change(Settings) });

    private void Answer() => _app.Time.Advance(FakeWebcamClient.AnswerTime);
}
