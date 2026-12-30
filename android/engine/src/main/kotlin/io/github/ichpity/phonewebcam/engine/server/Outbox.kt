package io.github.ichpity.phonewebcam.engine.server

import io.github.ichpity.phonewebcam.engine.microphone.SoundChannel
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Packet
import java.io.OutputStream
import java.util.concurrent.locks.ReentrantLock
import kotlin.concurrent.withLock

/**
 * Everything that is on its way to the PC. Any thread can add something and none has to wait: [run] writes it on a
 * thread of its own. The few small control messages go first, then the sound, then the video.
 *
 * @param microseconds the clock of the protocol
 * @param onOverflow called when the PC does not read its messages
 */
internal class Outbox(
    private val output: OutputStream,
    private val microseconds: () -> Long,
    private val onOverflow: () -> Unit,
) {
    private class Waiting(val packet: ByteArray, val queuedAt: Long)

    /** Closing it takes effect at once: what is still waiting is thrown away, and nothing more comes in. */
    private inner class Sound : SoundChannel {
        val waiting = ArrayDeque<Waiting>()

        override fun send(packet: ByteArray) = lock.withLock {
            if (sound !== this || finished) return
            val now = milliseconds()
            while (waiting.isNotEmpty() && now - waiting.first().queuedAt >= OLDEST_SOUND_MS) waiting.removeFirst()
            sendPing(now)
            if (!link.canTakeSound(now)) return
            waiting += Waiting(packet, now)
            changed.signal()
        }

        override fun close() = lock.withLock {
            if (sound === this) endSound()
        }
    }

    private val lock = ReentrantLock()
    private val changed = lock.newCondition()
    private val control = ArrayDeque<ByteArray>()
    private var sound: Sound? = null
    private val video = ArrayDeque<Waiting>()
    private var writing: Waiting? = null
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
        video += Waiting(packet, milliseconds())
        changed.signal()
    }

    /** Only the sound of the latest channel is sent. */
    fun openSound(): SoundChannel = lock.withLock {
        link.hasSound = true
        Sound().also { sound = it }
    }

    private fun endSound() {
        sound = null
        link.hasSound = false
    }

    private fun sendPing(now: Long) {
        link.nextPing(now, videoBytes)?.let { send(Message.Ping(it, microseconds())) }
    }

    /** Has to be asked for every picture before it is encoded. */
    fun canTakePicture(): Boolean = lock.withLock {
        val now = milliseconds()
        sendPing(now)
        link.canTakePicture(now, (writing ?: video.firstOrNull())?.queuedAt)
    }

    fun onPong(id: Long) = lock.withLock { link.onPong(id, milliseconds()) }

    /** Lets [run] return after it has sent the waiting control messages and [last]. */
    fun finish(last: Message? = null) = lock.withLock {
        last?.let(::send)
        finished = true
        endSound()
        video.clear()
        changed.signal()
    }

    /** Writes until [finish] is called. */
    fun run() {
        while (true) output.write(next() ?: return)
    }

    private fun next(): ByteArray? = lock.withLock {
        writing = null
        while (control.isEmpty() && sound?.waiting.isNullOrEmpty() && video.isEmpty() && !finished) changed.await()
        control.removeFirstOrNull() ?: sound?.waiting?.removeFirstOrNull()?.packet ?: video.removeFirstOrNull()?.let {
            writing = it
            videoBytes += it.packet.size
            it.packet
        }
    }

    private fun milliseconds() = microseconds() / 1000

    private companion object {
        const val DEFAULT_BITRATE = 6000
        const val MAX_WAITING_MESSAGES = 200
        const val OLDEST_SOUND_MS = 500
    }
}
