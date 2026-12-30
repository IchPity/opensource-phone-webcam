using System.Buffers.Binary;
using System.IO.Pipes;
using System.Security.Principal;

namespace PhoneWebcam.Core.Tests.Camera;

/// <summary>What the app has answered. The names follow protocol/FRAME-PIPE.md.</summary>
internal sealed record Answer(uint Status, long Sequence, long Time, int Width, int Height, int Stride, uint Matrix, uint Range, byte[] Picture)
{
    public const uint Frame = 0;
    public const uint NoNewFrame = 1;
    public const uint NoPicture = 2;
}

/// <summary>Plays the virtual camera: asks the app for pictures, as the camera DLL does.</summary>
internal sealed class TestCamera : IAsyncDisposable
{
    private readonly NamedPipeClientStream _pipe;

    private TestCamera(NamedPipeClientStream pipe) => _pipe = pipe;

    public PipeStream Pipe => _pipe;

    public bool IsInUse { get; set; } = true;

    public static async Task<TestCamera> OpenAsync(string name)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        return new TestCamera(pipe);
    }

    /// <param name="last">Sequence number of the last frame, 0 for none.</param>
    /// <param name="patience">In milliseconds.</param>
    public async Task<Answer> AskAsync(long last, uint patience)
    {
        await SendRequestAsync(last, patience);
        return await ReadAnswerAsync();
    }

    public async Task SendRequestAsync(long last, uint patience)
    {
        var request = new byte[24];
        "PWFQ"u8.CopyTo(request);
        BinaryPrimitives.WriteUInt16LittleEndian(request.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(request.AsSpan(6), 24);
        BinaryPrimitives.WriteInt64LittleEndian(request.AsSpan(8), last);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), patience);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(20), IsInUse ? 1u : 0u);
        await _pipe.WriteAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task<Answer> ReadAnswerAsync()
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var header = new byte[64];
        await _pipe.ReadExactlyAsync(header, patience.Token);
        Assert.Equal("PWFS"u8, header.AsSpan(0, 4));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4)));
        Assert.Equal(64, BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(6)));

        uint Number(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(offset));
        var picture = new byte[Number(12)];
        await _pipe.ReadExactlyAsync(picture, patience.Token);
        return new Answer(
            Number(8),
            BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(16)),
            BinaryPrimitives.ReadInt64LittleEndian(header.AsSpan(24)),
            (int)Number(36),
            (int)Number(40),
            (int)Number(44),
            Number(48),
            Number(52),
            picture);
    }

    public ValueTask DisposeAsync() => _pipe.DisposeAsync();
}
