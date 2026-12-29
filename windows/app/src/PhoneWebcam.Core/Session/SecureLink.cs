using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace PhoneWebcam.Core.Session;

/// <summary>
/// The TLS part of a connection, see "TLS" in protocol/PROTOCOL.md. Any certificate is accepted here:
/// who the other side is, and whether we trust it, follows from its fingerprint.
/// </summary>
internal static class SecureLink
{
    public static async Task<SslStream> ConnectAsync(Stream transport, DeviceIdentity identity, CancellationToken cancellationToken)
    {
        var stream = new SslStream(transport);
        try
        {
            await stream.AuthenticateAsClientAsync(
                new SslClientAuthenticationOptions
                {
                    TargetHost = "phonewebcam",
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    ClientCertificates = [identity.Certificate],
                    LocalCertificateSelectionCallback = (_, _, _, _, _) => identity.Certificate,
                    RemoteCertificateValidationCallback = IsAnyCertificate,
                    CertificateChainPolicy = OfflinePolicy(),

                    // A resumed session may come without the certificate of the other side.
                    AllowTlsResume = false,
                },
                cancellationToken).ConfigureAwait(false);
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    public static async Task<SslStream> AcceptAsync(Stream transport, DeviceIdentity identity, CancellationToken cancellationToken)
    {
        var stream = new SslStream(transport);
        try
        {
            await stream.AuthenticateAsServerAsync(
                new SslServerAuthenticationOptions
                {
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    ServerCertificate = identity.Certificate,
                    ClientCertificateRequired = true,
                    RemoteCertificateValidationCallback = IsAnyCertificate,
                    CertificateChainPolicy = OfflinePolicy(),
                    AllowTlsResume = false,
                },
                cancellationToken).ConfigureAwait(false);
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>The identity of the other side after the handshake.</summary>
    public static byte[] PeerFingerprint(SslStream stream) => DeviceIdentity.FingerprintOf(stream.RemoteCertificate!);

    private static bool IsAnyCertificate(object sender, X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors) =>
        certificate is not null;

    // A foreign certificate must not make this PC open web addresses that are written in it.
    private static X509ChainPolicy OfflinePolicy() => new()
    {
        DisableCertificateDownloads = true,
        RevocationMode = X509RevocationMode.NoCheck,
        VerificationFlags = X509VerificationFlags.AllFlags,
    };
}
