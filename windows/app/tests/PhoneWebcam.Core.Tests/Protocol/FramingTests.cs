using System.Text.Json;
using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Tests.Protocol;

public class FramingTests
{
    private static readonly JsonElement Framing = Vectors.Load("framing.json");

    public static TheoryData<string, string> Ignored => Vectors.Explained("framing.json", "ignored");

    public static TheoryData<string, string> Invalid => Vectors.Explained("framing.json", "invalid");

    public static TheoryData<string, string> InvalidAudio => Vectors.Explained("framing.json", "invalidAudio");

    [Fact]
    public async Task Reads_control_messages()
    {
        foreach (var vector in Framing.GetProperty("control").EnumerateArray())
        {
            var message = await ReadAsync(vector.Hex("hex"));
            Assert.Equal(MessageKind.Control, message.Kind);
            Assert.Equal(vector.Text("json"), System.Text.Encoding.UTF8.GetString(message.Payload.Span));
        }

        var ping = ControlCodec.Parse((await ReadAsync(Framing.GetProperty("control")[0].Hex("hex"))).Payload);
        Assert.Equal(new Ping(7, 81234567), ping);
        var bye = ControlCodec.Parse((await ReadAsync(Framing.GetProperty("control")[1].Hex("hex"))).Payload);
        Assert.Equal(new Bye("user"), bye);
    }

    [Fact]
    public void Writes_control_messages()
    {
        Assert.Equal(Framing.GetProperty("control")[0].Hex("hex"), ControlCodec.ToMessage(new Ping(7, 81234567)));
    }

    [Fact]
    public async Task Reads_and_writes_video_messages()
    {
        foreach (var vector in Framing.GetProperty("video").EnumerateArray())
        {
            var frame = VideoFrame.Parse(await ReadAsync(vector.Hex("hex")));

            Assert.Equal(vector.GetProperty("keyFrame").GetBoolean(), frame.IsKeyFrame);
            Assert.Equal(vector.GetProperty("sequence").GetUInt32(), frame.Sequence);
            Assert.Equal(vector.GetProperty("captureTime").GetInt64(), frame.CaptureTime);
            Assert.Equal(vector.GetProperty("width").GetInt32(), frame.Width);
            Assert.Equal(vector.GetProperty("height").GetInt32(), frame.Height);
            Assert.Equal(vector.Hex("data"), frame.Data.ToArray());
            Assert.Equal(vector.Hex("hex"), frame.ToMessage());
        }
    }

    [Fact]
    public async Task Reads_and_writes_audio_messages()
    {
        foreach (var vector in Framing.GetProperty("audio").EnumerateArray())
        {
            var sound = SoundBlock.Parse(await ReadAsync(vector.Hex("hex")));

            Assert.Equal(vector.GetProperty("position").GetInt64(), sound.Position);
            Assert.Equal(vector.GetProperty("captureTime").GetInt64(), sound.CaptureTime);
            Assert.Equal(vector.GetProperty("samples").EnumerateArray().Select(sample => sample.GetInt16()), sound.Samples.ToArray());
            Assert.Equal(vector.Hex("hex"), sound.ToMessage());
        }
    }

    [Theory]
    [MemberData(nameof(Ignored))]
    public async Task Tolerates_what_a_newer_version_may_send(string why, string hex)
    {
        var message = await ReadAsync(Convert.FromHexString(hex));
        var meaning = message.Kind == MessageKind.Control ? ControlCodec.Parse(message.Payload) : null;
        Assert.True(meaning is null or Ping, why);
    }

    [Theory]
    [MemberData(nameof(Invalid))]
    [MemberData(nameof(InvalidAudio))]
    public async Task Refuses_invalid_messages(string why, string hex)
    {
        var exception = await Record.ExceptionAsync(async () =>
        {
            var message = await ReadAsync(Convert.FromHexString(hex));
            _ = message.Kind switch
            {
                MessageKind.Video => VideoFrame.Parse(message),
                MessageKind.Audio => SoundBlock.Parse(message),
                _ => ControlCodec.Parse(message.Payload),
            };
        });
        Assert.True(exception is ProtocolException, $"{why}: {exception}");
    }

    [Fact]
    public async Task Reads_messages_that_arrive_in_pieces()
    {
        var bytes = Framing.GetProperty("video")[0].Hex("hex");
        var reader = new MessageReader(new OneByteStream([.. bytes, .. bytes]));
        for (var i = 0; i < 2; i++)
        {
            var frame = VideoFrame.Parse(await reader.ReadAsync(TestContext.Current.CancellationToken));
            Assert.Equal(1280, frame.Width);
        }

        await Assert.ThrowsAsync<EndOfStreamException>(
            async () => await reader.ReadAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<RawMessage> ReadAsync(byte[] bytes) =>
        await new MessageReader(new MemoryStream(bytes)).ReadAsync(TestContext.Current.CancellationToken);

    private sealed class OneByteStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(1, buffer.Length)], cancellationToken);
    }
}
