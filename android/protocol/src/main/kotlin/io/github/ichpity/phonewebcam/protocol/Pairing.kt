package io.github.ichpity.phonewebcam.protocol

import java.net.URLDecoder
import java.nio.ByteBuffer
import java.security.MessageDigest
import java.util.Base64
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

/** The identity of a device: the SHA-256 of its DER-encoded certificate, as lowercase hex digits. */
@JvmInline
value class Fingerprint(val hex: String) {
    val bytes: ByteArray get() = hex.hexToByteArray()

    /** How the device calls itself in announcements on the network. */
    val discoveryId: String get() = hex.take(16)

    companion object {
        fun of(certificate: ByteArray) = Fingerprint(sha256(certificate).toHexString())
    }
}

/** The calculations behind both ways of pairing, see protocol/PROTOCOL.md. */
object Pairing {
    /** Size of nonces, secrets and proofs in bytes. */
    const val SIZE = 32

    fun commitment(pc: Fingerprint, phone: Fingerprint, pcNonce: ByteArray): ByteArray =
        sha256("pw1 commit".encodeToByteArray(), pc.bytes, phone.bytes, pcNonce)

    /** The six digits that both sides show. */
    fun code(pc: Fingerprint, phone: Fingerprint, pcNonce: ByteArray, phoneNonce: ByteArray): String {
        val hash = sha256("pw1 code".encodeToByteArray(), pc.bytes, phone.bytes, pcNonce, phoneNonce)
        val number = ByteBuffer.wrap(hash).int.toUInt() % 1_000_000u
        return number.toString().padStart(6, '0')
    }

    /** Tells a PC which phone has scanned its QR code. */
    fun tag(secret: ByteArray): String =
        sha256("pw1 tag".encodeToByteArray(), secret).toHexString().take(16)

    fun pcProof(secret: ByteArray, pc: Fingerprint, phone: Fingerprint): ByteArray =
        hmac(secret, "pw1 pc".encodeToByteArray(), pc.bytes, phone.bytes)

    fun phoneProof(secret: ByteArray, phone: Fingerprint, pc: Fingerprint): ByteArray =
        hmac(secret, "pw1 phone".encodeToByteArray(), phone.bytes, pc.bytes)
}

/** The content of a scanned QR code. */
sealed interface QrCode {
    class Invitation(val pcName: String, val pc: Fingerprint, val secret: ByteArray) : QrCode

    data object NotOurs : QrCode

    /** From a PC that needs a newer version of this app. */
    data object NewerVersion : QrCode

    companion object {
        private const val PREFIX = "phonewebcam://pair?"

        fun parse(text: String): QrCode {
            if (!text.startsWith(PREFIX, ignoreCase = true)) return NotOurs
            val values = text.drop(PREFIX.length).split('&').associate {
                it.substringBefore('=') to it.substringAfter('=', "")
            }
            val version = values["v"]?.toIntOrNull() ?: return NotOurs
            if (version > 1) return NewerVersion
            if (version < 1) return NotOurs
            val name = percentDecode(values["n"].orEmpty()) ?: return NotOurs
            val fingerprint = decodeBase64(values["f"].orEmpty()) ?: return NotOurs
            val secret = decodeBase64(values["s"].orEmpty()) ?: return NotOurs
            return Invitation(displayName(name), Fingerprint(fingerprint.toHexString()), secret)
        }

        private fun percentDecode(text: String): String? = try {
            // URLDecoder is made for forms, where a plus sign stands for a space.
            URLDecoder.decode(text.replace("+", "%2B"), "UTF-8")
        } catch (_: IllegalArgumentException) {
            null
        }
    }
}

fun ByteArray.toBase64(): String = Base64.getUrlEncoder().withoutPadding().encodeToString(this)

/** Reads a nonce, secret, hash or proof. Null if it is not base64url or does not have [Pairing.SIZE] bytes. */
fun decodeBase64(text: String): ByteArray? = try {
    Base64.getUrlDecoder().decode(text).takeIf { it.size == Pairing.SIZE }
} catch (_: IllegalArgumentException) {
    null
}

private fun sha256(vararg parts: ByteArray): ByteArray =
    MessageDigest.getInstance("SHA-256").run {
        parts.forEach(::update)
        digest()
    }

private fun hmac(key: ByteArray, vararg parts: ByteArray): ByteArray =
    Mac.getInstance("HmacSHA256").run {
        init(SecretKeySpec(key, algorithm))
        parts.forEach(::update)
        doFinal()
    }
