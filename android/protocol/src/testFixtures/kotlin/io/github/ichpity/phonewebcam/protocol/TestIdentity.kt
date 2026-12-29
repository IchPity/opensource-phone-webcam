package io.github.ichpity.phonewebcam.protocol

import java.io.ByteArrayOutputStream
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.Signature
import java.security.cert.CertificateFactory
import java.security.spec.ECGenParameterSpec

/** A self-signed certificate with an EC P-256 key, as both sides have one. Built by hand, because Java has no API for it. */
class TestIdentity(name: String = "Test") {
    val keyStore: KeyStore = KeyStore.getInstance(KeyStore.getDefaultType())
    val password = "test".toCharArray()
    val fingerprint: Fingerprint

    init {
        val keys = KeyPairGenerator.getInstance("EC").run {
            initialize(ECGenParameterSpec("secp256r1"))
            generateKeyPair()
        }
        val ecdsaWithSha256 = der(0x30, der(0x06, "2a8648ce3d040302".hexToByteArray()))
        val commonName = der(0x30, der(0x06, "550403".hexToByteArray()), der(0x0C, name.encodeToByteArray()))
        val subject = der(0x30, der(0x31, commonName))
        val validity = der(0x30, der(0x17, "200101000000Z".encodeToByteArray()), der(0x17, "490101000000Z".encodeToByteArray()))
        val content = der(
            0x30,
            der(0xA0, der(0x02, byteArrayOf(2))),
            der(0x02, byteArrayOf(1)),
            ecdsaWithSha256,
            subject,
            validity,
            subject,
            keys.public.encoded,
        )
        val signature = Signature.getInstance("SHA256withECDSA").run {
            initSign(keys.private)
            update(content)
            sign()
        }
        val encoded = der(0x30, content, ecdsaWithSha256, der(0x03, byteArrayOf(0) + signature))
        val certificate = CertificateFactory.getInstance("X.509").generateCertificate(encoded.inputStream())
        fingerprint = Fingerprint.of(certificate.encoded)
        keyStore.load(null)
        keyStore.setKeyEntry("key", keys.private, password, arrayOf(certificate))
    }

    private fun der(tag: Int, vararg parts: ByteArray): ByteArray = ByteArrayOutputStream().run {
        val size = parts.sumOf { it.size }
        write(tag)
        if (size >= 0x80) {
            val length = size.toBigInteger().toByteArray().dropWhile { it == 0.toByte() }.toByteArray()
            write(0x80 or length.size)
            write(length)
        } else {
            write(size)
        }
        parts.forEach(::write)
        toByteArray()
    }
}
