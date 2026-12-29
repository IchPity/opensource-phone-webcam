using System.Buffers.Binary;

namespace PhoneWebcam.Core.Protocol;

/// <summary>An encoded picture, see "Video messages" in protocol/PROTOCOL.md.</summary>
/// <param name="CaptureTime">Microseconds on the clock of the phone.</param>
/// <param name="Data">One H.264 access unit in Annex B format.</param>
internal readonly record struct VideoFrame(
    bool IsKeyFrame,
    uint Sequence,
    long CaptureTime,
    int Width,
    int Height,
    ReadOnlyMemory<byte> Data)
{
    public const int HeaderSize = 16;

    private const byte KeyFrameFlag = 0x01;

    public static VideoFrame Parse(RawMessage message)
    {
        if (message.Payload.Length < HeaderSize)
        {
            throw new ProtocolException("Video message is too short");
        }

        var header = message.Payload.Span;
        return new VideoFrame(
            (message.Flags & KeyFrameFlag) != 0,
            BinaryPrimitives.ReadUInt32BigEndian(header),
            (long)BinaryPrimitives.ReadUInt64BigEndian(header[4..]),
            BinaryPrimitives.ReadUInt16BigEndian(header[12..]),
            BinaryPrimitives.ReadUInt16BigEndian(header[14..]),
            message.Payload[HeaderSize..]);
    }

    /// <summary>The whole message as it goes over the wire.</summary>
    public byte[] ToMessage()
    {
        var message = GC.AllocateUninitializedArray<byte>(MessageReader.HeaderSize + HeaderSize + Data.Length);
        MessageReader.WriteHeader(message, MessageKind.Video, IsKeyFrame ? KeyFrameFlag : (byte)0, HeaderSize + Data.Length);

        var payload = message.AsSpan(MessageReader.HeaderSize);
        BinaryPrimitives.WriteUInt32BigEndian(payload, Sequence);
        BinaryPrimitives.WriteUInt64BigEndian(payload[4..], (ulong)CaptureTime);
        BinaryPrimitives.WriteUInt16BigEndian(payload[12..], (ushort)Width);
        BinaryPrimitives.WriteUInt16BigEndian(payload[14..], (ushort)Height);
        Data.Span.CopyTo(payload[HeaderSize..]);
        return message;
    }
}
