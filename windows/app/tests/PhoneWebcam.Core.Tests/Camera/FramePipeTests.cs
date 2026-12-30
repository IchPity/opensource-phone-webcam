using System.Text.Json;
using PhoneWebcam.Core.Camera;

namespace PhoneWebcam.Core.Tests.Camera;

public class FramePipeTests
{
    private const string File = "frame-pipe.json";

    public static TheoryData<string, string> InvalidRequests => Vectors.Explained(File, "invalidRequests");

    [Fact]
    public void Requests_are_read()
    {
        foreach (var vector in Vectors.Load(File).GetProperty("requests").EnumerateArray())
        {
            var request = FramePipe.ReadRequest(vector.Hex("hex"));

            Assert.Equal(
                new FrameRequest(
                    vector.GetProperty("lastSequence").GetInt64(),
                    TimeSpan.FromMilliseconds(vector.GetProperty("timeoutMs").GetInt32()),
                    vector.GetProperty("inUse").GetBoolean()),
                request);
        }
    }

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Invalid_requests_are_refused(string why, string hex) =>
        Assert.True(FramePipe.ReadRequest(Convert.FromHexString(hex)) is null, why);

    [Fact]
    public void Nobody_waits_longer_than_a_second()
    {
        var request = Vectors.Load(File).GetProperty("requests")[0].Hex("hex");
        request.AsSpan(16, 4).Fill(0xFF);

        Assert.Equal(TimeSpan.FromSeconds(1), FramePipe.ReadRequest(request)?.Patience);
    }

    [Fact]
    public void Responses_are_written()
    {
        foreach (var vector in Vectors.Load(File).GetProperty("responses").EnumerateArray())
        {
            // Whatever was in the memory before must not get out.
            var message = new byte[FramePipe.ResponseSize];
            message.AsSpan().Fill(0xFF);

            Write(message, vector);

            Assert.Equal(vector.Text("hex"), Convert.ToHexStringLower(message));
        }
    }

    private static void Write(byte[] message, JsonElement vector)
    {
        int Number(string property) => vector.GetProperty(property).GetInt32();
        switch ((uint)Number("status"))
        {
            case Answer.Frame:
                FramePipe.WriteFrame(message, new FrameHeader(
                    vector.GetProperty("sequence").GetInt64(),
                    vector.GetProperty("time").GetInt64(),
                    Number("width"),
                    Number("height"),
                    Number("stride"),
                    (ColorMatrix)Number("matrix"),
                    (ColorRange)Number("range")));
                break;
            case Answer.NoNewFrame:
                FramePipe.WriteNoNewFrame(message);
                break;
            default:
                FramePipe.WriteNoPicture(message);
                break;
        }
    }
}
