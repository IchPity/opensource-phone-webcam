using System.Buffers.Binary;
using System.Numerics;

namespace PhoneWebcam.Core.Protocol;

internal enum MessageKind : byte
{
    Control = 1,
    Video = 2,
    Audio = 3,
}

/// <summary>One message from the other side. The payload is only valid until the next message is read.</summary>
internal readonly record struct RawMessage(MessageKind Kind, byte Flags, ReadOnlyMemory<byte> Payload);

/// <summary>The other side breaks the rules of protocol/PROTOCOL.md.</summary>
internal sealed class ProtocolException(string message) : Exception(message);

/// <summary>Reads messages from a stream, see "Framing" in protocol/PROTOCOL.md.</summary>
internal sealed class MessageReader(Stream stream)
{
    public const int HeaderSize = 8;
    public const int MaxControlPayload = 65_536;
    public const int MaxAudioPayload = 9_616;
    public const int MaxPayload = 4_194_304;

    private readonly byte[] _header = new byte[HeaderSize];
    private byte[] _payload = new byte[64 * 1024];

    /// <exception cref="ProtocolException">The message is longer than allowed.</exception>
    /// <exception cref="EndOfStreamException">The other side has closed the connection.</exception>
    public async ValueTask<RawMessage> ReadAsync(CancellationToken cancellationToken)
    {
        await stream.ReadExactlyAsync(_header, cancellationToken).ConfigureAwait(false);

        var kind = (MessageKind)_header[0];
        var length = BinaryPrimitives.ReadUInt32BigEndian(_header.AsSpan(4));
        if (length > LimitOf(kind))
        {
            throw new ProtocolException("Message is too long");
        }

        if (length > _payload.Length)
        {
            _payload = GC.AllocateUninitializedArray<byte>((int)BitOperations.RoundUpToPowerOf2(length));
        }

        var payload = _payload.AsMemory(0, (int)length);
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return new RawMessage(kind, _header[1], payload);
    }

    public static void WriteHeader(Span<byte> destination, MessageKind kind, byte flags, int payloadLength)
    {
        destination[0] = (byte)kind;
        destination[1] = flags;
        BinaryPrimitives.WriteUInt16BigEndian(destination[2..], 0);
        BinaryPrimitives.WriteUInt32BigEndian(destination[4..], (uint)payloadLength);
    }

    private static int LimitOf(MessageKind kind) => kind switch
    {
        MessageKind.Control => MaxControlPayload,
        MessageKind.Audio => MaxAudioPayload,
        _ => MaxPayload,
    };
}
