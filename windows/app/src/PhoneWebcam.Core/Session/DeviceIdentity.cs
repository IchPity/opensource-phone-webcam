using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PhoneWebcam.Core.Storage;

namespace PhoneWebcam.Core.Session;

/// <summary>
/// The certificate this device shows to others, created once and kept.
/// Windows holds the private key in the user profile, encrypted with DPAPI, because its TLS only works with stored keys.
/// Each data folder has one key with a fixed name, so that keys never pile up, not even after a crash.
/// </summary>
internal sealed class DeviceIdentity : IDisposable
{
    public const string FileName = "identity.cer";

    private static readonly TimeSpan LoadPatience = TimeSpan.FromSeconds(1);

    private DeviceIdentity(X509Certificate2 certificate)
    {
        Certificate = certificate;
        Fingerprint = FingerprintOf(certificate);
    }

    public X509Certificate2 Certificate { get; }

    public byte[] Fingerprint { get; }

    public static byte[] FingerprintOf(X509Certificate certificate) => SHA256.HashData(certificate.GetRawCertData());

    /// <exception cref="IOException">The file with the certificate cannot be accessed right now.</exception>
    /// <exception cref="UnauthorizedAccessException">Same as above.</exception>
    public static DeviceIdentity LoadOrCreate(string folder) => new(Load(folder) ?? Create(folder));

    /// <summary>Removes the certificate and its key.</summary>
    public static void Delete(string folder)
    {
        DeleteKey(folder);
        File.Delete(Path.Combine(folder, FileName));
    }

    /// <summary>Removes the key. It is not in the folder, so removing the folder is not enough.</summary>
    public static void DeleteKey(string folder)
    {
        if (CngKey.Exists(KeyName(folder)))
        {
            using var key = CngKey.Open(KeyName(folder));
            key.Delete();
        }
    }

    public void Dispose() => Certificate.Dispose();

    /// <returns>
    /// Null if there is none yet, or one that will never work again, for example in a profile copied from another PC.
    /// Then a new one takes its place, and all phones have to be paired again.
    /// </returns>
    private static X509Certificate2? Load(string folder)
    {
        try
        {
            return Patience.Try(LoadPatience, () => Open(folder));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    private static X509Certificate2 Open(string folder)
    {
        using var certificate = X509CertificateLoader.LoadCertificate(File.ReadAllBytes(Path.Combine(folder, FileName)));
        using var key = CngKey.Open(KeyName(folder));
        using var signer = new ECDsaCng(key);
        signer.SignHash(new byte[SHA256.HashSizeInBytes]);
        return certificate.CopyWithPrivateKey(signer);
    }

    private static X509Certificate2 Create(string folder)
    {
        var parameters = new CngKeyCreationParameters
        {
            ExportPolicy = CngExportPolicies.None,
            KeyCreationOptions = CngKeyCreationOptions.OverwriteExistingKey,
            KeyUsage = CngKeyUsages.Signing,
        };
        using var key = CngKey.Create(CngAlgorithm.ECDsaP256, KeyName(folder), parameters);
        using var signer = new ECDsaCng(key);

        var request = new CertificateRequest("CN=OpenSource Phone Webcam", signer, HashAlgorithmName.SHA256);
        var now = DateTimeOffset.UtcNow;
        var certificate = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(50));

        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, FileName), certificate.RawData);
        return certificate;
    }

    public static string KeyName(string folder)
    {
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant();
        return $"OpenSourcePhoneWebcam-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(path)).AsSpan(0, 8))}";
    }
}
