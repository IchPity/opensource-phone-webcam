using System.Text;
using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Tests.Protocol;

/// <summary>The examples from protocol/PROTOCOL.md, and what a faulty or hostile phone could send instead.</summary>
public class ControlCodecTests
{
    private const string Capabilities = """
        {"type":"capabilities","orientationSensor":true,"cameras":[
          {"id":"0","facing":"back","kind":"main","focalLength":26,
           "zoom":{"min":0.6,"max":8.0},
           "exposure":{"min":-2.0,"max":2.0,"step":0.1667},
           "torch":true,
           "modes":[{"width":1280,"height":720,"fps":[24,30,60]},{"width":1920,"height":1080,"fps":[24,30]}]}]}
        """;

    private const string Settings = """
        {"type":"settings","settings":{
          "camera":"0","width":1280,"height":720,"fps":30,"bitrate":0,
          "zoom":1.0,"exposure":0.0,"torch":false,"focus":"auto",
          "mirror":false,"framing":"fill","orientation":"auto","tilt":0.0}}
        """;

    private const string Status = """
        {"type":"status","streaming":true,"width":1280,"height":720,"fps":30,"bitrate":6000,
         "measuredFps":29.9,"dropped":0,
         "position":"right","angle":88.4,"rotation":180.0,
         "battery":81,"charging":true,"thermal":"normal","problem":null}
        """;

    [Fact]
    public void Reads_hello()
    {
        var hello = Assert.IsType<Hello>(Parse(
            """{"type":"hello","protocol":{"min":1,"max":1},"name":"Pixel 8","app":"1.0.0","model":"Google Pixel 8","os":"Android 16","paired":true}"""));
        Assert.Equal(new Hello(new VersionRange(1, 1), "Pixel 8", "1.0.0", "Google Pixel 8", "Android 16", true), hello);
    }

    [Fact]
    public void Reads_capabilities()
    {
        var capabilities = Assert.IsType<Capabilities>(Parse(Capabilities));
        Assert.True(capabilities.OrientationSensor);
        var camera = Assert.Single(capabilities.Cameras);
        Assert.Equal(("0", Facing.Back, CameraKind.Main, 26, true), (camera.Id, camera.Facing, camera.Kind, camera.FocalLength, camera.Torch));
        Assert.Equal(new ZoomRange(0.6, 8.0), camera.Zoom);
        Assert.Equal(new ExposureRange(-2.0, 2.0, 0.1667), camera.Exposure);
        Assert.Equal([(1280, 720), (1920, 1080)], camera.Modes.Select(mode => (mode.Width, mode.Height)));
        Assert.Equal([24, 30, 60], camera.Modes[0].Fps);
    }

    [Fact]
    public void Reads_settings()
    {
        var report = Assert.IsType<SettingsReport>(Parse(Settings));
        Assert.Equal(
            new StreamSettings("0", 1280, 720, 30, 0, 1.0, 0.0, false, Focus.Auto, false, Framing.Fill, Orientation.Auto, 0.0),
            report.Settings);
    }

    [Fact]
    public void Reads_status()
    {
        var status = Assert.IsType<PhoneStatus>(Parse(Status));
        Assert.Equal(
            new PhoneStatus(true, 1280, 720, 30, 6000, 29.9, 0, Position.Right, 88.4, 180.0, 81, true, Thermal.Normal, null),
            status);

        status = Assert.IsType<PhoneStatus>(Parse(Status
            .Replace("\"right\",\"angle\":88.4", "\"flat\",\"angle\":null")
            .Replace("\"problem\":null", "\"problem\":\"camera_in_use\"")));
        Assert.Equal((Position.Flat, null, StreamProblem.CameraInUse), (status.Position, status.Angle, status.Problem));
    }

    [Theory]
    [InlineData("\"position\":\"right\",\"angle\":88.4", "\"position\":\"unknown\"")]
    [InlineData(",\"problem\":null", "")]
    public void Treats_a_missing_nullable_field_like_null(string present, string missing)
    {
        Assert.Contains(present, Status);
        Assert.IsType<PhoneStatus>(Parse(Status.Replace(present, missing)));
    }

    [Fact]
    public void Writes_only_the_settings_that_change()
    {
        var message = ControlCodec.ToMessage(new SettingsRequest(new SettingsChange { Orientation = Orientation.Left, Framing = Framing.Blur }));
        Assert.Equal(
            """{"type":"set","settings":{"framing":"blur","orientation":"left"}}""",
            Encoding.UTF8.GetString(message.AsSpan(MessageReader.HeaderSize)));
    }

    [Fact]
    public void Writes_errors_with_all_fields()
    {
        var message = ControlCodec.ToMessage(new ErrorReport(ErrorCode.BadMessage, Fatal: true));
        Assert.Equal(
            """{"type":"error","code":"bad_message","message":"","fatal":true}""",
            Encoding.UTF8.GetString(message.AsSpan(MessageReader.HeaderSize)));
    }

    [Fact]
    public void Ignores_unknown_types_and_fields()
    {
        Assert.Null(Parse("""{"type":"future","value":1}"""));
        Assert.Equal(new Bye("off"), Parse("""{"type":"bye","reason":"off","future":{"a":[1,2]}}"""));
    }

    [Theory]
    [InlineData("""{"type":"bye"}""")]
    [InlineData("""{"type":"bye","reason":null}""")]
    [InlineData("""{"type":"hello","protocol":{"min":2,"max":1},"name":"x","app":"1"}""")]
    [InlineData("""{"type":"pair_challenge","nonce":"AAAA"}""")]
    [InlineData("""{"type":"pair_challenge","nonce":"W_puBb5oEbkl8G5VG7rQXlkYUF5t9vBu6LZqSmPvcKc="}""")]
    [InlineData("""{"type":"pair_challenge","nonce":"W+puBb5oEbkl8G5VG7rQXlkYUF5t9vBu6LZqSmPvcKc"}""")]
    [InlineData("""{"type":"pair_challenge","nonce":7}""")]
    [InlineData("""{"type":"ping","id":1,"time":1.5}""")]
    [InlineData("""{"type":"ping","id":1,"time":99999999999999999999}""")]
    public void Refuses_missing_or_malformed_fields(string json) =>
        Assert.Throws<ProtocolException>(() => Parse(json));

    [Theory]
    [InlineData("\"facing\":\"back\"", "\"facing\":\"sideways\"")]
    [InlineData("\"facing\":\"back\"", "\"facing\":7")]
    [InlineData("\"min\":0.6,\"max\":8.0", "\"min\":0,\"max\":8.0")]
    [InlineData("\"min\":0.6,\"max\":8.0", "\"min\":0.6,\"max\":1e999")]
    [InlineData("\"width\":1280", "\"width\":100000")]
    [InlineData("\"width\":1280", "\"width\":1281")]
    [InlineData("\"fps\":[24,30,60]", "\"fps\":[0]")]
    [InlineData("\"id\":\"0\"", "\"id\":\"\"")]
    [InlineData("\"cameras\":[", "\"cameras\":[null,")]
    [InlineData("\"modes\":[", "\"modes\":[null,")]
    public void Refuses_implausible_capabilities(string good, string bad)
    {
        Assert.Contains(good, Capabilities);
        Assert.Throws<ProtocolException>(() => Parse(Capabilities.Replace(good, bad)));
    }

    [Theory]
    [InlineData("\"zoom\":1.0", "\"zoom\":-1")]
    [InlineData("\"tilt\":0.0", "\"tilt\":90")]
    [InlineData("\"fps\":30", "\"fps\":0")]
    [InlineData("\"framing\":\"fill\"", "\"framing\":\"stretch\"")]
    public void Refuses_implausible_settings(string good, string bad)
    {
        Assert.Contains(good, Settings);
        Assert.Throws<ProtocolException>(() => Parse(Settings.Replace(good, bad)));
    }

    [Theory]
    [InlineData("\"battery\":81", "\"battery\":-1")]
    [InlineData("\"measuredFps\":29.9", "\"measuredFps\":1e999")]
    [InlineData("\"rotation\":180.0", "\"rotation\":\"180\"")]
    public void Refuses_implausible_status(string good, string bad)
    {
        Assert.Contains(good, Status);
        Assert.Throws<ProtocolException>(() => Parse(Status.Replace(good, bad)));
    }

    private static object? Parse(string json) => ControlCodec.Parse(Encoding.UTF8.GetBytes(json));
}
