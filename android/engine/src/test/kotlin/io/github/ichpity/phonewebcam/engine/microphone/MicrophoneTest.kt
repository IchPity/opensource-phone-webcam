package io.github.ichpity.phonewebcam.engine.microphone

import io.github.ichpity.phonewebcam.protocol.AudioFrame
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.PacketReader
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.IOException
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicInteger
import kotlin.math.PI
import kotlin.math.sin

class MicrophoneTest {
    /** Counts up from sample to sample, so that every gap and every repetition shows. */
    private inner class Counter : SoundSource {
        @Volatile
        override var isSilenced = false
        val sides = CopyOnWriteArrayList<Facing>()

        @Volatile
        var isClosed = false
        private var number = 0L

        override fun read(samples: ShortArray) {
            if (isBroken) throw IOException("Broken")
            for (index in samples.indices) samples[index] = number++.toShort()
            time = START + number * 1_000_000_000 / SAMPLE_RATE
            Thread.sleep(1)
        }

        override fun stamp() = SoundStamp(number, time)
        override fun turnTo(side: Facing) { sides += side }
        override fun close() { isClosed = true }
    }

    private class Link : SoundLink {
        val frames = CopyOnWriteArrayList<AudioFrame>()

        @Volatile
        var isClosed = false

        override fun openSound() = object : SoundChannel {
            override fun send(packet: ByteArray) { frames += AudioFrame.parse(PacketReader(packet.inputStream()).read { true }!!) }
            override fun close() { isClosed = true }
        }
    }

    @Volatile
    private var time = START

    @Volatile
    private var isBroken = false
    private val sources = CopyOnWriteArrayList<Counter>()
    private val changes = AtomicInteger()
    private val microphone = Microphone(
        open = { if (isBroken) throw IOException("Broken") else Counter().also { sources += it } },
        onChanged = { changes.incrementAndGet() },
        nanoseconds = { time },
    )
    private val link = Link()

    @After
    fun stop() {
        microphone.want(null, Facing.BACK)
        waitUntil("everything is closed") { sources.all { it.isClosed } }
    }

    private fun waitUntil(what: String, condition: () -> Boolean) {
        val end = System.nanoTime() + 5_000_000_000
        while (!condition()) {
            assertTrue("Timeout: $what", System.nanoTime() < end)
            Thread.sleep(2)
        }
    }

    @Test
    fun `every sample arrives once, in order and with its time`() {
        microphone.want(link, Facing.FRONT)
        waitUntil("sound") { link.frames.size > 100 }
        link.frames.forEachIndexed { index, frame ->
            assertEquals(index * 960L, frame.position)
            assertEquals(List(960) { (frame.position + it).toShort() }, frame.samples.toList())
            assertEquals((START / 1000 + index * 20_000L).toDouble(), frame.captureTime.toDouble(), 1.0)
        }
        assertEquals(MicrophoneState.ON, microphone.state)
        assertTrue(microphone.level > 0)
        assertEquals(1, changes.get())
    }

    @Test
    fun `it stops and starts anew from zero`() {
        microphone.want(link, Facing.BACK)
        waitUntil("sound") { link.frames.isNotEmpty() }
        microphone.want(null, Facing.BACK)
        assertTrue("closed before the function returns", link.isClosed)
        assertEquals(MicrophoneState.READY, microphone.state)
        assertEquals(0f, microphone.level)
        val next = Link()
        microphone.want(next, Facing.BACK)
        waitUntil("new sound") { next.frames.isNotEmpty() }
        assertEquals(0, next.frames.first().position)
        waitUntil("the first one is closed") { sources.first().isClosed }
        assertEquals(2, sources.size)
    }

    @Test
    fun `it follows the camera without a new start`() {
        microphone.want(link, Facing.FRONT)
        waitUntil("sound") { link.frames.isNotEmpty() }
        microphone.want(link, Facing.BACK)
        waitUntil("the other side") { sources.single().sides == listOf(Facing.FRONT, Facing.BACK) }
    }

    @Test
    fun `it says when Android delivers silence, and when that is over`() {
        microphone.want(link, Facing.BACK)
        waitUntil("on") { microphone.state == MicrophoneState.ON }
        sources.single().isSilenced = true
        waitUntil("silenced") { microphone.state == MicrophoneState.SILENCED }
        sources.single().isSilenced = false
        waitUntil("on again") { microphone.state == MicrophoneState.ON }
        assertEquals(3, changes.get())
    }

    @Test
    fun `it tries again when it does not work`() {
        isBroken = true
        microphone.want(link, Facing.BACK)
        waitUntil("failed") { microphone.state == MicrophoneState.FAILED }
        isBroken = false
        waitUntil("on") { microphone.state == MicrophoneState.ON }
        isBroken = true
        waitUntil("failed again") { microphone.state == MicrophoneState.FAILED && sources.single().isClosed }
        assertEquals(0f, microphone.level)
    }

    @Test
    fun `loudness fits a voice`() {
        fun tone(amplitude: Double) = ShortArray(960) { (sin(2 * PI * 440 * it / SAMPLE_RATE) * amplitude * Short.MAX_VALUE).toInt().toShort() }
        assertEquals(0f, loudness(ShortArray(960)))
        assertEquals(0f, loudness(tone(0.001)))
        assertEquals(0.5f, loudness(tone(0.025)), 0.03f)
        assertEquals(1f, loudness(tone(1.0)))
    }

    private companion object {
        const val START = 7_000_000_000L
    }
}
