using System.Buffers.Text;
using System.Text.Json;
using PhoneWebcam.Core.Protocol;

namespace PhoneWebcam.Core.Tests.Protocol;

public class PairingCryptoTests
{
    private static readonly JsonElement Pairing = Vectors.Load("pairing.json");

    public static TheoryData<int> Cases => [.. Enumerable.Range(0, Pairing.GetProperty("cases").GetArrayLength())];

    public static TheoryData<string> InvalidQrTexts =>
        [.. Pairing.GetProperty("invalidQrTexts").EnumerateArray().Select(text => text.GetString()!)];

    [Theory]
    [MemberData(nameof(Cases))]
    public void Formulas_match_the_vectors(int index)
    {
        var vector = Pairing.GetProperty("cases")[index];
        var pc = vector.Hex("pcFingerprint");
        var phone = vector.Hex("phoneFingerprint");
        var pcNonce = Secret(vector, "pcNonce");
        var phoneNonce = Secret(vector, "phoneNonce");
        var secret = Secret(vector, "secret");

        Assert.Equal(Secret(vector, "commitment"), PairingCrypto.Commitment(pc, phone, pcNonce));
        Assert.Equal(vector.Text("code"), PairingCrypto.Code(pc, phone, pcNonce, phoneNonce));
        Assert.Equal(vector.Text("pairingTag"), PairingCrypto.PairingTag(secret));
        Assert.Equal(Secret(vector, "pcProof"), PairingCrypto.PcProof(secret, pc, phone));
        Assert.Equal(Secret(vector, "phoneProof"), PairingCrypto.PhoneProof(secret, pc, phone));
        Assert.Equal(vector.Text("discoveryId"), PairingCrypto.DiscoveryId(phone));

        Assert.Equal(vector.Text("qrText"), new QrInvitation(vector.Text("pcName"), pc, secret).ToString());
        var scanned = QrInvitation.Parse(vector.Text("qrText"));
        Assert.NotNull(scanned);
        Assert.Equal(vector.Text("pcName"), scanned.PcName);
        Assert.Equal(pc, scanned.PcFingerprint);
        Assert.Equal(secret, scanned.Secret);
    }

    [Theory]
    [MemberData(nameof(InvalidQrTexts))]
    public void Refuses_other_qr_codes(string text) => Assert.Null(QrInvitation.Parse(text));

    private static byte[] Secret(JsonElement vector, string property) => Base64Url.DecodeFromChars(vector.Text(property));
}
