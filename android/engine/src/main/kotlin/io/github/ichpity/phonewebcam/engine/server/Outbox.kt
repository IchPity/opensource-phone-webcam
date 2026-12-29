package io.github.ichpity.phonewebcam.engine.server

import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Packet
import java.io.OutputStream
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

/**
 * Everything that is on its way to the PC. Any thread can add something and none has to wait: [run] writes it on a
 * thread of its own. Control messages overtake waiting video.
 *
 * @param microseconds the clock of the protocol
 * @param onOverflow called when the PC does not read its messages
 */
internal class Outbox(
    private val output: OutputStream,
    private val microseconds: () -> Long,
    private val onOverflow: () -> Unit,
) {
    private class Video(val packet: ByteArray, val queuedAt: Long)

    private val lock = ReentrantLock()
    private val changed = lock.newCondition()
    private val control = ArrayDeque<ByteArray>()
    private val video = ArrayDeque<Video>()
    private var writing: Video? = null
    private var videoBytes = 0L
    private var finished = false
    private val link = LinkControl(DEFAULT_BITRATE)

    /** kbit/s that the link can carry right now, at most [bitrateLimit]. */
    val bitrate: Int get() = lock.withLock { link.bitrate }

    var bitrateLimit: Int
        get() = lock.withLock { link.limit }
        set(value) = lock.withLock { link.limit = value }

    fun send(message: Message) = lock.withLock {
        if (finished) return
        if (control.size >= MAX_WAITING_MESSAGES) return onOverflow()
        control += Packet.control(message)
        changed.signal()
    }

    fun sendVideo(packet: ByteArray) = lock.withLock {
        if (finished) return
        video += Video(packet, milliseconds())
        changed.signal()
    }

    /** Has to be asked for every picture before it is encoded. */
    fun canTakePicture(): Boolean = lock.withLock {
        val now = milliseconds()
        link.nextPing(now, videoBytes)?.let { send(Message.Ping(it, microseconds())) }
        link.canTakePicture(now, (writing ?: video.firstOrNull())?.queuedAt)
    }

    fun onPong(id: Long) = lock.withLock { link.onPong(id, milliseconds()) }

    fun discardVideo() = lock.withLock { video.clear() }

    /** Lets [run] return after it has sent the waiting control messages and [last]. */
    fun finish(last: Message? = null) = lock.withLock {
        last?.let(::send)
        finished = true
        video.clear()
        changed.signal()
    }

    /** Writes until [finish] is called. */
    fun run() {
        while (true) output.write(next() ?: return)
    }

    private fun next(): ByteArray? = lock.withLock {
        writing = null
        while (control.isEmpty() && video.isEmpty() && !finished) changed.await()
        control.removeFirstOrNull() ?: video.removeFirstOrNull()?.let {
            writing = it
            videoBytes += it.packet.size
            it.packet
        }
    }

    private fun milliseconds() = System.nanoTime() / 1_000_000

    private companion object {
        const val DEFAULT_BITRATE = 6000
        const val MAX_WAITING_MESSAGES = 200
    }
}
