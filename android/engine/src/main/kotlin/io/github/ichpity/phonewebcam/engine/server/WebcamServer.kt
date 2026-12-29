package io.github.ichpity.phonewebcam.engine.server

import android.util.Log
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairingRequest
import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.protocol.ByeReason
import io.github.ichpity.phonewebcam.protocol.Fingerprint
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Pairing
import io.github.ichpity.phonewebcam.protocol.QrCode
import java.io.IOException
import java.net.BindException
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.ServerSocket
import java.net.Socket
import java.security.SecureRandom
import java.util.concurrent.ScheduledThreadPoolExecutor
import kotlin.concurrent.thread

/** What the server needs from the engine and what it reports. The calls come from many threads and must not block. */
internal interface ServerHost {
    /** What the phone says about itself. */
    val hello: Message.Hello

    /** The clock of `ping` and of the capture times. */
    fun microseconds(): Long

    fun isPaired(pc: Fingerprint): Boolean
    fun onPaired(pc: Fingerprint, name: String)
    fun onUnpaired(pc: Fingerprint)

    /** @param invitation the scanned QR code whose PC has not come yet */
    fun onPairingChanged(request: PairingRequest?, invitation: QrCode.Invitation?)

    /** Has to be answered with capabilities, settings and status. */
    fun onSessionStarted(session: PcConnection)
    fun onRequest(session: PcConnection, message: Message)
    fun onSessionEnded(session: PcConnection)
}

/** Waits for PCs and lets one of them at a time use the phone. See protocol/PROTOCOL.md. */
internal class WebcamServer(
    val tls: TlsServer,
    val host: ServerHost,
    private val ports: IntRange = 47653..47657,
    val limits: PcConnection.TimeLimits = PcConnection.TimeLimits(),
    private val linkOf: (InetAddress) -> Link = { if (it.isLoopbackAddress) Link.USB else Link.WIFI },
    private val tune: (Socket) -> Unit = {},
) {
    /** The outcome of [listen]. */
    data class Listening(val port: Int?, val problem: ServerProblem?)

    val lock = Any()
    val timers = ScheduledThreadPoolExecutor(1) { thread(start = false, isDaemon = true, name = "pc-timers", block = it::run) }
        .apply { removeOnCancelPolicy = true }
    val pairing = PairingDesk(lock, timers, limits.pairing, host::onPairingChanged)

    private val random = SecureRandom()
    private val connections = mutableSetOf<PcConnection>()
    private var session: PcConnection? = null
    private var listener: ServerSocket? = null

    /** Starts to accept connections, only from this device (that is where USB arrives) or from the whole network as well. */
    fun listen(network: Boolean): Listening = synchronized(lock) {
        val lastPort = listener?.localPort
        listener?.close()
        listener = null
        for (port in listOfNotNull(lastPort) + ports) {
            val socket = ServerSocket()
            try {
                socket.reuseAddress = true
                socket.bind(InetSocketAddress(if (network) null else InetAddress.getByAddress(LOOPBACK), port))
            } catch (_: BindException) {
                socket.close()
                continue
            } catch (e: IOException) {
                socket.close()
                Log.w(TAG, "Cannot listen: ${e.javaClass.simpleName}")
                return Listening(null, ServerProblem.FAILED)
            }
            listener = socket
            thread(name = "pc-listener") { accept(socket) }
            return Listening(socket.localPort, null)
        }
        Listening(null, ServerProblem.PORTS_TAKEN)
    }

    /** Says good-bye and stops listening. */
    fun stop() = synchronized(lock) {
        listener?.close()
        listener = null
        pairing.expect(null)
        connections.toList().forEach { it.end(Message.Bye(ByeReason.OFF)) }
    }

    /** Disconnects a PC if it is connected. */
    fun disconnect(pc: Fingerprint, reason: String) = synchronized(lock) {
        connections.filter { it.belongsTo(pc) }.forEach { it.end(Message.Bye(reason)) }
    }

    fun newNonce() = ByteArray(Pairing.SIZE).also(random::nextBytes)

    /** Whether another PC than this one is using the phone. */
    fun isBusy(pc: Fingerprint): Boolean = session.let { it != null && it.fingerprint != pc }

    fun onSessionStarted(connection: PcConnection) {
        if (session !== connection) session?.end(Message.Bye(ByeReason.REPLACED))
        session = connection
        host.onSessionStarted(connection)
    }

    fun onSessionEnded(connection: PcConnection) {
        if (session === connection) session = null
        host.onSessionEnded(connection)
    }

    fun onClosed(connection: PcConnection) {
        connections -= connection
    }

    private fun accept(listener: ServerSocket) {
        while (!listener.isClosed) {
            try {
                open(listener.accept())
            } catch (e: IOException) {
                if (listener.isClosed) return
                // For example too many open files. Trying again at once would not help.
                Log.w(TAG, "Cannot accept a connection: ${e.javaClass.simpleName}")
                Thread.sleep(ACCEPT_PAUSE_MS)
            }
        }
    }

    private fun open(socket: Socket) {
        synchronized(lock) {
            // Counted for each link, so that nobody in the network can block the cable.
            val link = linkOf(socket.inetAddress)
            if (listener == null || connections.count { it.link == link && !it.isSession } >= MAX_WAITING) return socket.close()
            try {
                socket.tcpNoDelay = true
                socket.sendBufferSize = SEND_BUFFER
                tune(socket)
                val connection = PcConnection(socket, link, this)
                connections += connection
                thread(name = "pc-reader") { connection.run() }
            } catch (e: IOException) {
                socket.close()
                throw e
            }
        }
    }

    private companion object {
        val LOOPBACK = byteArrayOf(127, 0, 0, 1)
        const val MAX_WAITING = 4
        const val SEND_BUFFER = 256 * 1024
        const val ACCEPT_PAUSE_MS = 200L
    }
}

internal const val TAG = "PhoneWebcam"
