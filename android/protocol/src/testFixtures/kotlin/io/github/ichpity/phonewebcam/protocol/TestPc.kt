package io.github.ichpity.phonewebcam.protocol

import java.io.Closeable
import java.io.IOException
import java.net.Socket
import java.security.SecureRandom
import java.security.cert.X509Certificate
import javax.net.ssl.KeyManagerFactory
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager
import kotlin.concurrent.thread

/** The PC side of the protocol, reduced to what tests need. Every wait ends after [timeoutMs]. */
class TestPc(port: Int, val identity: TestIdentity = TestIdentity(), host: String = "127.0.0.1", timeoutMs: Int = 10_000) : Closeable {
    val socket: SSLSocket
    val phone: Fingerprint
    private val reader: PacketReader

    init {
        val keys = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm())
        keys.init(identity.keyStore, identity.password)
        val context = SSLContext.getInstance("TLS")
        context.init(keys.keyManagers, arrayOf(AnyPhone), null)
        socket = context.socketFactory.createSocket(Socket(host, port), host, port, true) as SSLSocket
        socket.soTimeout = timeoutMs
        socket.tcpNoDelay = true
        socket.startHandshake()
        phone = Fingerprint.of(socket.session.peerCertificates.first().encoded)
        reader = PacketReader(socket.inputStream)
    }

    fun send(message: Message) = send(Packet.control(message))

    @Synchronized
    fun send(bytes: ByteArray) = socket.outputStream.write(bytes)

    /** Sends a ping every second from now on, like every PC in a session, so that a test can take its time. */
    fun pingRegularly() {
        thread(isDaemon = true, name = "test-pc-ping") {
            try {
                while (true) {
                    send(Message.Ping(0, System.nanoTime() / 1000))
                    Thread.sleep(1000)
                }
            } catch (_: IOException) {
                // The connection has ended.
            }
        }
    }

    /** The next packet, or null at the end of the connection. */
    fun read(): Packet? = reader.read { true }

    /** The next control message, or null at the end of the connection. Pictures and sound in between are skipped. */
    fun readMessage(): Message? {
        while (true) {
            val packet = read() ?: return null
            if (packet.type == Packet.CONTROL) return Message.parse(packet.payload)
        }
    }

    /** Waits for a message of this type and skips everything else. Pings from the phone are answered. */
    inline fun <reified T : Message> await(condition: (T) -> Boolean = { true }): T {
        while (true) {
            val message = checkNotNull(readMessage()) { "The phone closed the connection instead of sending ${T::class.simpleName}" }
            answerPing(message)
            if (message is T && condition(message)) return message
        }
    }

    /** Waits for the next picture. Pings from the phone are answered. */
    fun awaitVideo(): VideoFrame {
        while (true) {
            val packet = checkNotNull(read()) { "The phone closed the connection instead of sending video" }
            if (packet.type == Packet.VIDEO) return VideoFrame.parse(packet)
            if (packet.type == Packet.CONTROL) answerPing(Message.parse(packet.payload))
        }
    }

    /** Waits for the next piece of sound. Pings from the phone are answered. */
    fun awaitAudio(): AudioFrame {
        while (true) {
            val packet = checkNotNull(read()) { "The phone closed the connection instead of sending sound" }
            if (packet.type == Packet.AUDIO) return AudioFrame.parse(packet)
            if (packet.type == Packet.CONTROL) answerPing(Message.parse(packet.payload))
        }
    }

    fun answerPing(message: Message) {
        if (message is Message.Ping) send(Message.Pong(message.id, message.time, System.nanoTime() / 1000))
    }

    fun greet(versions: VersionRange = VersionRange.SUPPORTED, name: String = "TEST-PC"): Message.Hello {
        send(Message.Hello(versions, name, "1.0.0"))
        return await()
    }

    /** Runs the pairing up to the point where both sides show the code, and returns it. */
    fun requestCode(): String {
        val nonce = ByteArray(Pairing.SIZE).also(SecureRandom()::nextBytes)
        send(Message.PairRequest("code", commitment = Pairing.commitment(identity.fingerprint, phone, nonce).toBase64()))
        val phoneNonce = checkNotNull(decodeBase64(await<Message.PairChallenge>().nonce))
        send(Message.PairReveal(nonce.toBase64()))
        return Pairing.code(identity.fingerprint, phone, nonce, phoneNonce)
    }

    fun qrCode(secret: ByteArray): String =
        "phonewebcam://pair?v=1&n=TEST-PC&f=${identity.fingerprint.bytes.toBase64()}&s=${secret.toBase64()}"

    fun requestWithProof(secret: ByteArray): Message.PairResult {
        send(Message.PairRequest("qr", proof = Pairing.pcProof(secret, identity.fingerprint, phone).toBase64()))
        return await()
    }

    override fun close() = socket.close()

    private object AnyPhone : X509TrustManager {
        override fun checkClientTrusted(chain: Array<X509Certificate>, authType: String) = Unit
        override fun checkServerTrusted(chain: Array<X509Certificate>, authType: String) = Unit
        override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
    }
}
