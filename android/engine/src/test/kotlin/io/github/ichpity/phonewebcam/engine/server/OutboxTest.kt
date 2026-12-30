package io.github.ichpity.phonewebcam.engine.server

import io.github.ichpity.phonewebcam.protocol.AudioFrame
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.Packet
import io.github.ichpity.phonewebcam.protocol.PacketReader
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Test
import java.io.OutputStream
import java.nio.ByteBuffer
import java.util.concurrent.SynchronousQueue
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread

class OutboxTest {
    /** The link takes one packet whenever the test wants one. */
    private val link = SynchronousQueue<ByteArray>()

    @Volatile
    private var isWriting = false

    @Volatile
    private var time = 10_000L
    private val outbox = Outbox(
        object : OutputStream() {
            override fun write(byte: Int) = throw UnsupportedOperationException()
            override fun write(bytes: ByteArray) {
                isWriting = true
                link.put(bytes)
            }
        },
        microseconds = { time * 1000 },
        onOverflow = {},
    )
    private val writer = thread { runCatching { outbox.run() } }

    @After
    fun end() = writer.interrupt()

    private fun video(number: Long) = Packet.video(false, number, 0, 640, 360, ByteBuffer.allocate(1000))

    private fun sound(position: Long) = Packet.audio(position, 0, ShortArray(960))

    /** What is sent next, in words. Pings may come at any time. */
    private fun next(): String {
        while (true) {
            val packet = PacketReader(checkNotNull(link.poll(5, TimeUnit.SECONDS)) { "Nothing is sent" }.inputStream()).read { true }!!
            when (packet.type) {
                Packet.VIDEO -> return "video ${ByteBuffer.wrap(packet.payload).getInt(0)}"
                Packet.AUDIO -> return "sound ${AudioFrame.parse(packet).position}"
                else -> Message.parse(packet.payload).let { if (it !is Message.Ping) return it.javaClass.simpleName }
            }
        }
    }

    private fun next(count: Int) = List(count) { next() }

    /** From here on, everything has to wait behind this picture until [next] is called. */
    private fun startSendingVideo(number: Long) {
        outbox.sendVideo(video(number))
        while (!isWriting) Thread.sleep(1)
    }

    @Test
    fun `sound waits behind one picture at most`() {
        startSendingVideo(0)
        for (number in 1L..5) outbox.sendVideo(video(number))
        val sound = outbox.openSound()
        sound.send(sound(0))
        sound.send(sound(960))
        outbox.send(Message.Pong(1, 0, 0))
        assertEquals(listOf("video 0", "Pong", "sound 0", "sound 960", "video 1"), next(5))
    }

    @Test
    fun `nothing is sent after switching off, no matter what is waiting`() {
        startSendingVideo(0)
        val sound = outbox.openSound()
        repeat(5) { sound.send(sound(it * 960L)) }
        sound.close()
        sound.send(sound(5 * 960L))
        outbox.sendVideo(video(1))
        assertEquals(listOf("video 0", "video 1"), next(2))
    }

    @Test
    fun `after switching off and on again only the new sound is sent`() {
        startSendingVideo(0)
        val old = outbox.openSound()
        old.send(sound(48_000))
        old.close()
        val new = outbox.openSound()
        old.send(sound(48_960))
        new.send(sound(0))
        old.close()
        new.send(sound(960))
        assertEquals(listOf("video 0", "sound 0", "sound 960"), next(3))
    }

    @Test
    fun `old sound makes way for new sound`() {
        startSendingVideo(0)
        val sound = outbox.openSound()
        for (number in 0L until 100) {
            sound.send(sound(number * 960))
            time += 20
        }
        assertEquals("video 0", next())
        // Half a second is left, and the positions show the gap.
        assertEquals(List(25) { "sound ${(75 + it) * 960}" }, next(25))
    }
}
