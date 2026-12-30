using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;
using PhoneWebcam.Core.Protocol;
using PhoneWebcam.Core.Session;

namespace PhoneWebcam.Core.Tests.Session;

/// <summary>A phone that says exactly what a test wants, also what no real phone would say.</summary>
internal sealed class ScriptedPhone(SslStream stream) : IAsyncDisposable
{
    /// <summary>What a phone says at the start of a session.</summary>
    public const string State =
        """{"type":"capabilities","orientationSensor":true,"cameras":[{"id":"0","facing":"back","kind":"main","focalLength":26,"zoom":{"min":1,"max":8},"exposure":{"min":-2,"max":2,"step":0.1667},"torch":true,"modes":[{"width":1280,"height":720,"fps":[30]}]}]}""" + "\n"
        + """{"type":"settings","settings":{"camera":"0","width":1280,"height":720,"fps":30,"bitrate":0,"zoom":1,"exposure":0,"torch":false,"focus":"auto","mirror":false,"framing":"fill","orientation":"auto","tilt":0}}""" + "\n"
        + """{"type":"status","streaming":false,"width":1280,"height":720,"fps":30,"bitrate":6000,"measuredFps":0,"dropped":0,"position":"up","angle":0,"rotation":90,"battery":50,"charging":false,"thermal":"normal","problem":null}""";

    private readonly MessageReader _reader = new(stream);

    /// <summary>Everything the PC has said, except for its signs of life.</summary>
    public List<string> Heard { get; } = [];

    public static async Task<ScriptedPhone> AcceptAsync(TcpListener listener, DeviceIdentity identity)
    {
        var client = await listener.AcceptTcpClientAsync(TestContext.Current.CancellationToken);
        return new ScriptedPhone(await SecureLink.AcceptAsync(client.GetStream(), identity, TestContext.Current.CancellationToken));
    }

    public static string Hello(bool isPaired, int min = 1, int max = 1) =>
        $$"""{"type":"hello","protocol":{"min":{{min}},"max":{{max}}},"name":"Test","app":"1.0.0","model":"Test","os":"Android 16","paired":{{(isPaired ? "true" : "false")}}}""";

    /// <param name="lines">One message per line.</param>
    public async Task SayAsync(string lines)
    {
        foreach (var line in lines.Split('\n'))
        {
            await SendAsync(MessageKind.Control, Encoding.UTF8.GetBytes(line));
        }
    }

    public async Task SendAsync(MessageKind kind, byte[] payload)
    {
        var message = new byte[MessageReader.HeaderSize + payload.Length];
        MessageReader.WriteHeader(message, kind, 0, payload.Length);
        payload.CopyTo(message, MessageReader.HeaderSize);
        await stream.WriteAsync(message);
    }

    public async Task WriteAsync(byte[] bytes) => await stream.WriteAsync(bytes);

    /// <summary>Waits until the PC has sent a message of this type.</summary>
    public async Task<string> HearAsync(string type)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while (true)
        {
            var raw = await _reader.ReadAsync(patience.Token);
            var text = Encoding.UTF8.GetString(raw.Payload.Span);
            if (text.Contains("\"type\":\"ping\""))
            {
                continue;
            }

            Heard.Add(text);
            if (text.Contains($"\"type\":\"{type}\""))
            {
                return text;
            }
        }
    }

    public ValueTask DisposeAsync() => stream.DisposeAsync();
}
