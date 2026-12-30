using System.Buffers.Binary;

namespace PhoneWebcam.Core.Camera;

/// <summary>What the virtual camera asks for. See protocol/FRAME-PIPE.md.</summary>
/// <param name="LastSequence">Number of the last frame the camera got, 0 for none.</param>
/// <param name="Patience">How long the answer may take if there is nothing new.</param>
/// <param name="IsInUse">A program is using the camera right now.</param>
internal readonly record struct FrameRequest(long LastSequence, TimeSpan Patience, bool IsInUse);

/// <param name="Sequence">Starts at 1 and increases with every frame.</param>
/// <param name="Time">When the phone took the picture, in ticks of the performance counter of this PC. 0 if unknown.</param>
internal readonly record struct FrameHeader(
    long Sequence, long Time, int Width, int Height, int Stride, ColorMatrix Matrix, ColorRange Range);

/// <summary>The messages between the app and the virtual camera. See protocol/FRAME-PIPE.md.</summary>
internal static class FramePipe
{
    public const int RequestSize = 24;
    public const int ResponseSize = 64;

    private const uint RequestMagic = 0x51465750;
    private const uint ResponseMagic = 0x53465750;
    private const ushort Version = 1;
    private const uint LongestPatience = 1000;
    private const uint InUse = 1;
    private const uint StatusNoNewFrame = 1;
    private const uint StatusNoPicture = 2;
    private const uint FormatNv12 = 1;

    /// <summary>Name of the pipe for a Windows session, without the prefix that all pipes have.</summary>
    public static string NameOf(int session) => $"OpenSourcePhoneWebcam.Frames.v1.{session}";

    /// <returns>Null if this is no valid request.</returns>
    public static FrameRequest? ReadRequest(ReadOnlySpan<byte> message)
    {
        if (BinaryPrimitives.ReadUInt32LittleEndian(message) != RequestMagic
            || BinaryPrimitives.ReadUInt16LittleEndian(message[4..]) != Version
            || BinaryPrimitives.ReadUInt16LittleEndian(message[6..]) != RequestSize)
        {
            return null;
        }

        var patience = Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(message[16..]), LongestPatience);
        return new FrameRequest(
            BinaryPrimitives.ReadInt64LittleEndian(message[8..]),
            TimeSpan.FromMilliseconds(patience),
            (BinaryPrimitives.ReadUInt32LittleEndian(message[20..]) & InUse) != 0);
    }

    /// <summary>Announces a picture, which has to follow right after this message.</summary>
    public static void WriteFrame(Span<byte> message, in FrameHeader frame)
    {
        Begin(message, status: 0);
        BinaryPrimitives.WriteInt32LittleEndian(message[12..], frame.Stride * frame.Height * 3 / 2);
        BinaryPrimitives.WriteInt64LittleEndian(message[16..], frame.Sequence);
        BinaryPrimitives.WriteInt64LittleEndian(message[24..], frame.Time);
        BinaryPrimitives.WriteUInt32LittleEndian(message[32..], FormatNv12);
        BinaryPrimitives.WriteInt32LittleEndian(message[36..], frame.Width);
        BinaryPrimitives.WriteInt32LittleEndian(message[40..], frame.Height);
        BinaryPrimitives.WriteInt32LittleEndian(message[44..], frame.Stride);
        BinaryPrimitives.WriteInt32LittleEndian(message[48..], (int)frame.Matrix);
        BinaryPrimitives.WriteInt32LittleEndian(message[52..], (int)frame.Range);
    }

    /// <summary>The camera already has the newest picture.</summary>
    public static void WriteNoNewFrame(Span<byte> message) => Begin(message, StatusNoNewFrame);

    /// <summary>There is nothing to show, for example because no phone is connected.</summary>
    public static void WriteNoPicture(Span<byte> message) => Begin(message, StatusNoPicture);

    private static void Begin(Span<byte> message, uint status)
    {
        message[..ResponseSize].Clear();
        BinaryPrimitives.WriteUInt32LittleEndian(message, ResponseMagic);
        BinaryPrimitives.WriteUInt16LittleEndian(message[4..], Version);
        BinaryPrimitives.WriteUInt16LittleEndian(message[6..], ResponseSize);
        BinaryPrimitives.WriteUInt32LittleEndian(message[8..], status);
    }
}
