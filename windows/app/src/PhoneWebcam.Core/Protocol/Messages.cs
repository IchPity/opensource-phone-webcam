using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PhoneWebcam.Core.Protocol;

// The control messages of protocol/PROTOCOL.md. "status" is PhoneStatus in Model.cs.

internal sealed record Hello(
    VersionRange Protocol,
    string Name,
    string App,
    string? Model = null,
    string? Os = null,
    bool? Paired = null);

internal sealed record VersionRange(int Min, int Max)
{
    public static readonly VersionRange Supported = new(1, 1);

    public bool Overlaps(VersionRange other) => Min <= other.Max && other.Min <= Max;
}

internal sealed record Capabilities(bool OrientationSensor, IReadOnlyList<CameraInfo> Cameras);

internal sealed record SettingsReport(StreamSettings Settings);

internal sealed record SettingsRequest(SettingsChange Settings);

internal sealed record StartStream;

internal sealed record StopStream;

internal sealed record KeyFrameRequest;

internal sealed record StartSound;

internal sealed record StopSound;

internal sealed record Ping(long Id, long Time);

internal sealed record Pong(long Id, long Time, long Received);

internal sealed record ErrorReport(string Code, string Message = "", bool Fatal = false);

internal sealed record Bye(string Reason);

internal sealed record PairRequest(string Method, byte[]? Commitment = null, byte[]? Proof = null);

internal sealed record PairChallenge(byte[] Nonce);

internal sealed record PairReveal(byte[] Nonce);

internal sealed record PairResult(bool Ok, string? Reason = null, byte[]? Proof = null);

internal static class ErrorCode
{
    public const string IncompatibleVersion = "incompatible_version";
    public const string BadMessage = "bad_message";
    public const string NotPaired = "not_paired";
    public const string PairingRejected = "pairing_rejected";
    public const string PairingFailed = "pairing_failed";
    public const string Busy = "busy";
    public const string UnsupportedSetting = "unsupported_setting";
    public const string Internal = "internal";
}

internal static class ByeReason
{
    public const string User = "user";
    public const string Off = "off";
    public const string Replaced = "replaced";
    public const string Unpaired = "unpaired";
}

internal static class PairMethod
{
    public const string Code = "code";
    public const string Qr = "qr";
}

internal static class PairFailure
{
    public const string Rejected = "rejected";
    public const string Timeout = "timeout";
    public const string Expired = "expired";
    public const string Mismatch = "mismatch";
}

/// <summary>Reads and writes the words of the protocol, and refuses numbers in their place.</summary>
internal sealed class WordConverter<T>() : JsonStringEnumConverter<T>(namingPolicy: null, allowIntegerValues: false)
    where T : struct, Enum;

/// <summary>Nonces, commitments and proofs: always 32 bytes, as base64url without padding.</summary>
internal sealed class SecretConverter : JsonConverter<byte[]>
{
    public const int Length = 32;

    public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        var bytes = new byte[Length];
        return text is not null && TryDecode(text, bytes) ? bytes : throw new JsonException("Not 32 bytes in base64url");
    }

    public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
        writer.WriteStringValue(Base64Url.EncodeToString(value));

    public static bool TryDecode(ReadOnlySpan<char> text, Span<byte> destination) =>
        text.Length == Base64Url.GetEncodedLength(Length)
        && Base64Url.IsValid(text)
        && Base64Url.TryDecodeFromChars(text, destination, out var written)
        && written == Length;
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true,
    Converters = [typeof(SecretConverter)])]
[JsonSerializable(typeof(Hello))]
[JsonSerializable(typeof(Capabilities))]
[JsonSerializable(typeof(SettingsReport))]
[JsonSerializable(typeof(SettingsRequest))]
[JsonSerializable(typeof(StartStream))]
[JsonSerializable(typeof(StopStream))]
[JsonSerializable(typeof(KeyFrameRequest))]
[JsonSerializable(typeof(StartSound))]
[JsonSerializable(typeof(StopSound))]
[JsonSerializable(typeof(PhoneStatus))]
[JsonSerializable(typeof(Ping))]
[JsonSerializable(typeof(Pong))]
[JsonSerializable(typeof(ErrorReport))]
[JsonSerializable(typeof(Bye))]
[JsonSerializable(typeof(PairRequest))]
[JsonSerializable(typeof(PairChallenge))]
[JsonSerializable(typeof(PairReveal))]
[JsonSerializable(typeof(PairResult))]
internal sealed partial class ProtocolJson : JsonSerializerContext;
