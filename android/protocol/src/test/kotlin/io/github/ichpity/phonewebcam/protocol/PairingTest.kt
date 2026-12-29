package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonPrimitive
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class PairingTest {
    private val vectors = testVectors("pairing")

    private class Case(json: JsonObject) {
        val pc = Fingerprint(json.text("pcFingerprint"))
        val phone = Fingerprint(json.text("phoneFingerprint"))
        val pcNonce = decodeBase64(json.text("pcNonce"))!!
        val phoneNonce = decodeBase64(json.text("phoneNonce"))!!
        val secret = decodeBase64(json.text("secret"))!!
    }

    @Test
    fun `comparing a code works as in the vectors`() {
        for (json in vectors.objects("cases")) with(Case(json)) {
            assertEquals(json.text("commitment"), Pairing.commitment(pc, phone, pcNonce).toBase64())
            assertEquals(json.text("code"), Pairing.code(pc, phone, pcNonce, phoneNonce))
        }
    }

    @Test
    fun `the QR code works as in the vectors`() {
        for (json in vectors.objects("cases")) with(Case(json)) {
            val code = QrCode.parse(json.text("qrText")) as QrCode.Invitation
            assertEquals(json.text("pcName"), code.pcName)
            assertEquals(pc, code.pc)
            assertArrayEquals(secret, code.secret)
            assertEquals(json.text("pairingTag"), Pairing.tag(secret))
            assertEquals(json.text("pcProof"), Pairing.pcProof(secret, pc, phone).toBase64())
            assertEquals(json.text("phoneProof"), Pairing.phoneProof(secret, phone, pc).toBase64())
            assertEquals(json.text("discoveryId"), phone.discoveryId)
        }
    }

    @Test
    fun `invalid QR codes are recognized`() {
        for (text in vectors.list("invalidQrTexts").map { it.jsonPrimitive.content }) {
            val expected = if ("v=2" in text) QrCode.NewerVersion else QrCode.NotOurs
            assertEquals(text, expected, QrCode.parse(text))
        }
        val good = vectors.objects("cases").first().text("qrText")
        for (text in listOf(
            good.replace("v=1", "v=0"),
            good.replace("v=1", "v=x"),
            good.replace("n=OFFICE-PC", "n=%"),
            good.replace("n=OFFICE-PC", "n=%GG"),
            good.replace("pair?", "pair/?"),
            "phonewebcam://pair?",
        )) {
            assertEquals(text, QrCode.NotOurs, QrCode.parse(text))
        }
    }

    @Test
    fun `new fields and plus signs in a QR code do no harm`() {
        val good = vectors.objects("cases").first().text("qrText")
        val code = QrCode.parse(good.replace("n=OFFICE-PC", "n=A+B%2BC&new=1")) as QrCode.Invitation
        assertEquals("A+B+C", code.pcName)
    }

    @Test
    fun `values must be base64url with 32 bytes`() {
        assertNull(decodeBase64(""))
        assertNull(decodeBase64(ByteArray(31).toBase64()))
        assertNull(decodeBase64(ByteArray(33).toBase64()))
        assertNull(decodeBase64("+".repeat(43)))
        assertArrayEquals(ByteArray(32) { -1 }, decodeBase64("_".repeat(42) + "8"))
    }

    @Test
    fun `the fingerprint is the SHA-256 of the certificate`() {
        assertEquals(
            Fingerprint("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"),
            Fingerprint.of("abc".encodeToByteArray()),
        )
    }
}
