package io.github.ichpity.phonewebcam.engine.server

import android.util.Log
import io.github.ichpity.phonewebcam.engine.ConnectedPc
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.engine.microphone.SoundLink
import io.github.ichpity.phonewebcam.engine.video.VideoLink
import io.github.ichpity.phonewebcam.protocol.ByeReason
import io.github.ichpity.phonewebcam.protocol.ErrorCode
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Packet
import io.github.ichpity.phonewebcam.protocol.PacketReader
import io.github.ichpity.phonewebcam.protocol.Pairing
import io.github.ichpity.phonewebcam.protocol.ProtocolException
import io.github.ichpity.phonewebcam.protocol.VersionRange
import io.github.ichpity.phonewebcam.protocol.decodeBase64
import io.github.ichpity.phonewebcam.protocol.displayName
import io.github.ichpity.phonewebcam.protocol.toBase64
import java.net.Socket
import java.security.MessageDigest
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import javax.net.ssl.SSLSocket
import kotlin.concurrent.thread

/**
 * The connection to one PC: first the greeting, then pairing if necessary, then the session.
 *
 * One thread reads, one writes. All decisions are made under the lock of the server, because the connections compete
 * for the one session.
 */
internal class PcConnection(private val socket: Socket, val link: Link, private val server: WebcamServer) : VideoLink, SoundLink {
    private enum class Phase { GREETING, PAIRING, SESSION, ENDED }

    /** Comparing a code: what the PC has committed itself to, and what the phone has answered. */
    private class CodeExchange(val commitment: ByteArray, val phoneNonce: ByteArray)

    private val tls: SSLSocket = server.tls.wrap(socket)
    private val phone = server.tls.fingerprint

    private val outbox = Outbox(tls.outputStream, server.host::microseconds, onOverflow = ::abort)

    @Volatile
    private var phase = Phase.GREETING
    private var timeout: ScheduledFuture<*>? = null
    private var codeExchange: CodeExchange? = null

    /** Known after the TLS handshake. */
    lateinit var fingerprint: Fingerprint
        private set
    private lateinit var name: String

    val pc: ConnectedPc get() = ConnectedPc(fingerprint.hex, name, link)
    val isSession: Boolean get() = phase == Phase.SESSION

    fun belongsTo(pc: Fingerprint) = ::fingerprint.isInitialized && fingerprint == pc

    /** kbit/s that the link can carry right now, at most [bitrateLimit]. */
    override val bitrate: Int get() = outbox.bitrate
    var bitrateLimit: Int by outbox::bitrateLimit

    fun send(message: Message) = outbox.send(message)

    override fun sendVideo(packet: ByteArray) = outbox.sendVideo(packet)

    override fun canTakePicture(): Boolean = outbox.canTakePicture()

    override fun openSound() = outbox.openSound()

    /** Serves the PC until the connection ends. */
    fun run() {
        try {
            expireIn(server.limits.greeting)
            tls.startHandshake()
            synchronized(server.lock) { fingerprint = Fingerprint.of(tls.session.peerCertificates.first().encoded) }
            thread(name = "pc-writer") { write() }
            val reader = PacketReader(tls.inputStream)
            while (true) {
                val packet = reader.read(::isSession) ?: break
                if (packet.type == Packet.CONTROL) handle(packet.payload)
            }
        } catch (e: Exception) {
            // Nothing that arrives here may crash the app. The text of system exceptions can contain addresses.
            val reason = if (e is ProtocolException) e.message else e.javaClass.simpleName
            Log.i(TAG, "Connection over $link ended: $reason")
        } finally {
            close()
        }
    }

    /** Says good-bye with the last message, a [Message.Bye] or fatal [Message.Error]. */
    fun end(last: Message) {
        synchronized(server.lock) {
            if (phase == Phase.ENDED) return
            leavePhase()
            outbox.finish(last)
            // The PC closes the connection as soon as it has read the message.
            expireIn(server.limits.goodbye)
        }
    }

    /** The answer of the user to the code on the screen. */
    fun answerPairing(allow: Boolean) {
        if (allow) {
            pairingSucceeded(proof = null)
        } else {
            server.host.onUnpaired(fingerprint)
            end(Message.PairResult(ok = false, reason = "rejected"))
        }
    }

    /** The user has not answered in time, or the PC has not asked for pairing. */
    fun onPairingTimeout() = end(Message.PairResult(ok = false, reason = "timeout"))

    private fun abort() = socket.close()

    private fun close() {
        synchronized(server.lock) {
            timeout?.cancel(false)
            leavePhase()
            outbox.finish()
            socket.close()
            server.onClosed(this)
        }
        // Frees the memory of TLS. It cannot block any more now that the socket is closed.
        runCatching { tls.close() }
    }

    private fun leavePhase() {
        val wasSession = isSession
        phase = Phase.ENDED
        server.pairing.leave(this)
        if (wasSession) server.onSessionEnded(this)
    }

    private fun expireIn(milliseconds: Long) {
        synchronized(server.lock) {
            timeout?.cancel(false)
            timeout = server.timers.schedule(::onTimeout, milliseconds, TimeUnit.MILLISECONDS)
        }
    }

    private fun onTimeout() {
        synchronized(server.lock) {
            if (phase == Phase.PAIRING) onPairingTimeout() else abort()
        }
    }

    private fun write() {
        try {
            outbox.run()
            // Ends the stream for the PC. Closing the socket now could destroy what it has not read yet.
            socket.shutdownOutput()
        } catch (_: Exception) {
            abort()
        }
    }

    private fun startSession() {
        phase = Phase.SESSION
        expireIn(server.limits.silence)
        server.onSessionStarted(this)
    }

    private fun handle(payload: ByteArray) = synchronized(server.lock) {
        // The end is final, for example after switching off: nothing gets past this line any more.
        if (phase == Phase.ENDED) return
        if (isSession) expireIn(server.limits.silence)
        val message = try {
            Message.parse(payload)
        } catch (e: ProtocolException) {
            val error = Message.Error(ErrorCode.BAD_MESSAGE, e.message.orEmpty(), fatal = !isSession)
            return if (isSession) send(error) else end(error)
        }
        if (phase == Phase.GREETING) return greet(message)
        when (message) {
            is Message.Ping -> send(Message.Pong(message.id, message.time, server.host.microseconds()))
            is Message.Pong -> outbox.onPong(message.id)
            is Message.Bye -> {
                if (message.reason == ByeReason.UNPAIRED) server.host.onUnpaired(fingerprint)
                leavePhase()
                abort()
            }
            is Message.PairRequest -> requestPairing(message)
            is Message.PairReveal -> revealNonce(message)
            is Message.Unknown, is Message.Error -> Unit
            else -> if (isSession) server.host.onRequest(this, message) else fail(ErrorCode.NOT_PAIRED, "Pair this PC first")
        }
    }

    private fun greet(message: Message) {
        if (message is Message.Unknown) return
        if (message !is Message.Hello) return fail(ErrorCode.BAD_MESSAGE, "hello has to come first")
        name = displayName(message.name).ifEmpty { "PC" }
        val paired = server.host.isPaired(fingerprint)
        send(server.host.hello.copy(paired = paired))
        when {
            VersionRange.SUPPORTED.common(message.protocol) == null ->
                fail(ErrorCode.INCOMPATIBLE_VERSION, "This phone supports ${VersionRange.SUPPORTED}")
            server.isBusy(fingerprint) -> fail(ErrorCode.BUSY, "Another PC is connected")
            paired -> startSession()
            else -> {
                phase = Phase.PAIRING
                expireIn(server.limits.pairing)
            }
        }
    }

    private fun fail(code: String, text: String) = end(Message.Error(code, text, fatal = true))

    private fun requestPairing(request: Message.PairRequest) {
        if (!server.pairing.enter(this)) return fail(ErrorCode.NOT_PAIRED, "Open the app on the phone for pairing")
        val commitment = request.commitment?.let(::decodeBase64)
        val proof = request.proof?.let(::decodeBase64)
        when {
            request.method == "code" && commitment != null -> {
                val exchange = CodeExchange(commitment, server.newNonce())
                codeExchange = exchange
                send(Message.PairChallenge(exchange.phoneNonce.toBase64()))
            }
            request.method == "qr" && proof != null -> checkProof(proof)
            else -> fail(ErrorCode.BAD_MESSAGE, "Malformed pair_request")
        }
    }

    private fun revealNonce(reveal: Message.PairReveal) {
        val exchange = codeExchange ?: return fail(ErrorCode.BAD_MESSAGE, "pair_reveal without pair_request")
        codeExchange = null
        val pcNonce = decodeBase64(reveal.nonce) ?: return fail(ErrorCode.BAD_MESSAGE, "Malformed pair_reveal")
        if (!MessageDigest.isEqual(exchange.commitment, Pairing.commitment(fingerprint, phone, pcNonce))) {
            return fail(ErrorCode.PAIRING_FAILED, "The nonce does not match the commitment")
        }
        val code = Pairing.code(fingerprint, phone, pcNonce, exchange.phoneNonce)
        server.pairing.ask(this, PairingRequest(name, code, link))
    }

    private fun checkProof(proof: ByteArray) {
        val invitation = server.pairing.takeInvitation(fingerprint) {
            MessageDigest.isEqual(proof, Pairing.pcProof(it.secret, fingerprint, phone))
        }
        if (invitation == null) {
            server.pairing.leave(this)
            val reason = if (server.pairing.hasInvitation) "mismatch" else "expired"
            send(Message.PairResult(ok = false, reason = reason))
        } else {
            pairingSucceeded(Pairing.phoneProof(invitation.secret, phone, fingerprint).toBase64())
        }
    }

    private fun pairingSucceeded(proof: String?) {
        server.pairing.leave(this)
        server.host.onPaired(fingerprint, name)
        send(Message.PairResult(ok = true, proof = proof))
        if (server.isBusy(fingerprint)) fail(ErrorCode.BUSY, "Another PC is connected") else startSession()
    }

    /** How long each phase may take, in milliseconds. */
    data class TimeLimits(
        val greeting: Long = 10_000,
        val pairing: Long = 90_000,
        /** For a session without any message from the PC. */
        val silence: Long = 6_000,
        /** For the PC to read the last message. */
        val goodbye: Long = 2_000,
    )
}
