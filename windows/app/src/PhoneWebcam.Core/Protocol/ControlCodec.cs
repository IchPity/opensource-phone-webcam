using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PhoneWebcam.Core.Protocol;

/// <summary>Turns the records from Messages.cs into JSON messages and back.</summary>
internal static class ControlCodec
{
    private static readonly Dictionary<string, Type> TypesByName = new()
    {
        ["hello"] = typeof(Hello),
        ["capabilities"] = typeof(Capabilities),
        ["settings"] = typeof(SettingsReport),
        ["set"] = typeof(SettingsRequest),
        ["start"] = typeof(StartStream),
        ["stop"] = typeof(StopStream),
        ["keyframe"] = typeof(KeyFrameRequest),
        ["start_audio"] = typeof(StartSound),
        ["stop_audio"] = typeof(StopSound),
        ["status"] = typeof(PhoneStatus),
        ["ping"] = typeof(Ping),
        ["pong"] = typeof(Pong),
        ["error"] = typeof(ErrorReport),
        ["bye"] = typeof(Bye),
        ["pair_request"] = typeof(PairRequest),
        ["pair_challenge"] = typeof(PairChallenge),
        ["pair_reveal"] = typeof(PairReveal),
        ["pair_result"] = typeof(PairResult),
    };

    private static readonly Dictionary<Type, string> NamesByType =
        TypesByName.ToDictionary(entry => entry.Value, entry => entry.Key);

    private static readonly JsonSerializerOptions Options = new(ProtocolJson.Default.Options)
    {
        TypeInfoResolver = ProtocolJson.Default.WithAddedModifier(AllowMissingNullables),
    };

    private static readonly UTF8Encoding StrictUtf8 = new(false, throwOnInvalidBytes: true);

    /// <returns>One of the records from Messages.cs, or null if the type is unknown and the message is to be ignored.</returns>
    /// <exception cref="ProtocolException">This is not a valid message.</exception>
    public static object? Parse(ReadOnlyMemory<byte> payload)
    {
        try
        {
            // The JSON parser only checks the encoding of strings that somebody reads.
            StrictUtf8.GetCharCount(payload.Span);

            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("type", out var type)
                || type.ValueKind != JsonValueKind.String)
            {
                throw new ProtocolException("Control message without a type");
            }

            if (!TypesByName.TryGetValue(type.GetString()!, out var messageType))
            {
                return null;
            }

            var message = document.RootElement.Deserialize(Options.GetTypeInfo(messageType));
            return message is not null && Plausibility.Check(message)
                ? message
                : throw new ProtocolException($"Implausible values in {type}");
        }
        catch (Exception exception) when (exception is JsonException or DecoderFallbackException or InvalidOperationException)
        {
            throw new ProtocolException("Malformed control message");
        }
    }

    /// <summary>The whole message as it goes over the wire.</summary>
    public static byte[] ToMessage(object message)
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        buffer.Advance(MessageReader.HeaderSize);
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("type", NamesByType[message.GetType()]);
            foreach (var property in JsonSerializer.SerializeToElement(message, Options.GetTypeInfo(message.GetType())).EnumerateObject())
            {
                property.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        var bytes = buffer.WrittenSpan.ToArray();
        MessageReader.WriteHeader(bytes, MessageKind.Control, 0, bytes.Length - MessageReader.HeaderSize);
        return bytes;
    }

    /// <summary>A field that may be null may just as well be missing.</summary>
    private static void AllowMissingNullables(JsonTypeInfo type)
    {
        foreach (var property in type.Properties.Where(property => property.AssociatedParameter is { IsNullable: true }))
        {
            property.IsRequired = false;
        }
    }
}
