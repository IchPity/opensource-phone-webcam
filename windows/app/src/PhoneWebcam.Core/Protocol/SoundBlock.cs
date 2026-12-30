using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace PhoneWebcam.Core.Protocol;

/// <summary>A piece of sound, see "Audio messages" in protocol/PROTOCOL.md.</summary>
/// <param name="Position">Of the first sample, counted since the microphone was started.</param>
/// <param name="CaptureTime">Of the first sample, in microseconds on the clock of the phone.</param>
/// <param name="Data">The samples: mono, signed 16 bit, little-endian.</param>
internal readonly record struct SoundBlock(long Position, long CaptureTime, ReadOnlyMemory<byte> Data)
{
    public const int HeaderSize = 16;

    /// <summary>Samples per second.</summary>
    public const int Rate = 48_000;

    public int Length => Data.Length / sizeof(short);

    /// <summary>The samples. Both ARM64 and x64 store numbers in the byte order of the protocol.</summary>
    public ReadOnlySpan<short> Samples => MemoryMarshal.Cast<byte, short>(Data.Span);

    public static SoundBlock Parse(RawMessage message)
    {
        var size = message.Payload.Length - HeaderSize;
        if (size <= 0 || size % sizeof(short) != 0)
        {
            throw new ProtocolException("Audio message with half a sample or none");
        }

        var header = message.Payload.Span;
        return new SoundBlock(
            (long)BinaryPrimitives.ReadUInt64BigEndian(header),
            (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]),
            message.Payload[HeaderSize..]);
    }

    /// <summary>The whole message as it goes over the wire.</summary>
    public byte[] ToMessage()
    {
        var message = GC.AllocateUninitializedArray<byte>(MessageReader.HeaderSize + HeaderSize + Data.Length);
        MessageReader.WriteHeader(message, MessageKind.Audio, 0, HeaderSize + Data.Length);

        var payload = message.AsSpan(MessageReader.HeaderSize);
        BinaryPrimitives.WriteUInt64BigEndian(payload, (ulong)Position);
        BinaryPrimitives.WriteUInt64BigEndian(payload[8..], (ulong)CaptureTime);
        Data.Span.CopyTo(payload[HeaderSize..]);
        return message;
    }
}
