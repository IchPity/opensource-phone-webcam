using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace PhoneWebcam.Core.Protocol;

/// <summary>The formulas under "Pairing" in protocol/PROTOCOL.md.</summary>
internal static class PairingCrypto
{
    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(SecretConverter.Length);

    public static byte[] Commitment(byte[] pcFingerprint, byte[] phoneFingerprint, byte[] pcNonce) =>
        SHA256.HashData([.. "pw1 commit"u8, .. pcFingerprint, .. phoneFingerprint, .. pcNonce]);

    /// <summary>The six digits that both devices show.</summary>
    public static string Code(byte[] pcFingerprint, byte[] phoneFingerprint, byte[] pcNonce, byte[] phoneNonce)
    {
        var hash = SHA256.HashData([.. "pw1 code"u8, .. pcFingerprint, .. phoneFingerprint, .. pcNonce, .. phoneNonce]);
        return (BinaryPrimitives.ReadUInt32BigEndian(hash) % 1_000_000).ToString("D6");
    }

    /// <summary>Announced by the phone that has scanned the QR code with this secret.</summary>
    public static string PairingTag(byte[] secret) =>
        Convert.ToHexStringLower(SHA256.HashData([.. "pw1 tag"u8, .. secret]).AsSpan(0, 8));

    public static byte[] PcProof(byte[] secret, byte[] pcFingerprint, byte[] phoneFingerprint) =>
        HMACSHA256.HashData(secret.AsSpan(), [.. "pw1 pc"u8, .. pcFingerprint, .. phoneFingerprint]);

    public static byte[] PhoneProof(byte[] secret, byte[] pcFingerprint, byte[] phoneFingerprint) =>
        HMACSHA256.HashData(secret.AsSpan(), [.. "pw1 phone"u8, .. phoneFingerprint, .. pcFingerprint]);

    /// <summary>What a phone announces as "id", and how this program names phones.</summary>
    public static string DiscoveryId(ReadOnlySpan<byte> phoneFingerprint) => Convert.ToHexStringLower(phoneFingerprint[..8]);
}

/// <summary>The content of a QR code for pairing.</summary>
internal sealed record QrInvitation(string PcName, byte[] PcFingerprint, byte[] Secret)
{
    private const string Prefix = "phonewebcam://pair?";

    public override string ToString() =>
        $"{Prefix}v=1&n={Uri.EscapeDataString(PcName)}&f={Base64Url.EncodeToString(PcFingerprint)}&s={Base64Url.EncodeToString(Secret)}";

    /// <returns>Null if this is not an invitation of a version we know.</returns>
    public static QrInvitation? Parse(string text)
    {
        if (!text.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var fields = new Dictionary<string, string>();
        foreach (var field in text[Prefix.Length..].Split('&'))
        {
            var parts = field.Split('=', 2);
            fields[parts[0]] = parts.Length == 2 ? parts[1] : "";
        }

        var fingerprint = new byte[SecretConverter.Length];
        var secret = new byte[SecretConverter.Length];
        return fields.GetValueOrDefault("v") == "1"
               && SecretConverter.TryDecode(fields.GetValueOrDefault("f"), fingerprint)
               && SecretConverter.TryDecode(fields.GetValueOrDefault("s"), secret)
            ? new QrInvitation(Uri.UnescapeDataString(fields.GetValueOrDefault("n", "")), fingerprint, secret)
            : null;
    }
}
