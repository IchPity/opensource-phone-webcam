package io.github.ichpity.phonewebcam.engine.microphone

import android.os.Process
import android.os.SystemClock
import android.util.Log
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Packet
import java.io.IOException
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.concurrent.thread
import kotlin.math.log10
import kotlin.math.sqrt

/** Where the sound goes. */
internal fun interface SoundLink {
    fun openSound(): SoundChannel
}

/** Takes the finished packets of one recording. Nothing is sent any more once it is closed. */
internal interface SoundChannel : AutoCloseable {
    fun send(packet: ByteArray)
    override fun close()
}

/**
 * Records while somebody wants to hear something, and tries again when the microphone does not work.
 *
 * All functions can be called from any thread, and none waits.
 *
 * @param open opens the microphone, or throws an [IOException]
 * @param onChanged called when [state] has changed
 * @param nanoseconds the clock of the protocol
 */
internal class Microphone(
    private val open: () -> SoundSource,
    private val onChanged: () -> Unit,
    private val nanoseconds: () -> Long = SystemClock::elapsedRealtimeNanos,
) {
    private var recording: Recording? = null

    /** [MicrophoneState.READY] while it does not run. */
    @Volatile
    var state = MicrophoneState.READY
        private set

    /** How loud it is right now, from 0 to 1. */
    @Volatile
    var level = 0f
        private set

    /**
     * Sends the sound to this link from now on, or stops recording.
     *
     * @param side where the camera looks
     */
    @Synchronized
    fun want(link: SoundLink?, side: Facing) {
        val current = recording
        if (current != null && current.link === link) {
            current.side = side
            return
        }
        current?.stop()
        recording = null
        state = MicrophoneState.READY
        level = 0f
        if (link != null) recording = Recording(link, side)
    }

    /** Only counts for the current recording. An old one may still need a moment to notice that it was stopped. */
    @Synchronized
    private fun report(source: Recording, state: MicrophoneState, level: Float) {
        if (source !== recording) return
        this.level = level
        if (state == this.state) return
        this.state = state
        onChanged()
    }

    private inner class Recording(val link: SoundLink, @Volatile var side: Facing) {
        private val channel = link.openSound()
        private val stopped = CountDownLatch(1)
        private val isStopped get() = stopped.count == 0L

        init {
            thread(name = "microphone") {
                Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO)
                while (!isStopped) {
                    try {
                        open().use(::record)
                    } catch (e: IOException) {
                        Log.w(TAG, "Cannot record: ${e.message}")
                        report(this, MicrophoneState.FAILED, 0f)
                        stopped.await(RETRY_MS, TimeUnit.MILLISECONDS)
                    }
                }
            }
        }

        fun stop() {
            channel.close()
            stopped.countDown()
        }

        private fun record(source: SoundSource) {
            val timeline = SoundTimeline()
            val samples = ShortArray(BLOCK)
            var level = 0f
            var turnedTo: Facing? = null
            while (!isStopped) {
                if (turnedTo != side) turnedTo = side.also(source::turnTo)
                source.read(samples)
                val place = timeline.place(samples.size, source.stamp(), nanoseconds()) ?: continue
                channel.send(Packet.audio(place.position, place.timeNs / 1000, samples))
                level = maxOf(loudness(samples), level * LEVEL_FALL)
                report(this, if (source.isSilenced) MicrophoneState.SILENCED else MicrophoneState.ON, level)
            }
        }
    }

    private companion object {
        /** 20 milliseconds. */
        const val BLOCK = SAMPLE_RATE / 50
        const val RETRY_MS = 1000L

        /** Per block, so that a level display does not flicker. */
        const val LEVEL_FALL = 0.85f
    }
}

/** From 0 for a quiet room to 1 for the loudest voice, in steps as the ear hears them. */
internal fun loudness(samples: ShortArray): Float {
    val power = samples.sumOf { it.toDouble() * it } / samples.size
    val decibels = 20 * log10(sqrt(power) / Short.MAX_VALUE)
    return ((decibels - QUIETEST_DB) / (LOUDEST_DB - QUIETEST_DB)).coerceIn(0.0, 1.0).toFloat()
}

private const val QUIETEST_DB = -60.0
private const val LOUDEST_DB = -10.0
