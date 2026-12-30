package io.github.ichpity.phonewebcam.engine.video

import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import io.github.ichpity.phonewebcam.engine.picture.PictureSink
import io.github.ichpity.phonewebcam.engine.picture.PictureStage
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.Packet
import java.nio.ByteBuffer
import kotlin.math.abs

/** Carries encoded pictures to the PC. */
internal interface VideoLink {
    /** kbit/s that it can carry right now. */
    val bitrate: Int

    /** Asked for every picture before it is encoded. */
    fun canTakePicture(): Boolean

    /** Takes a complete video packet. */
    fun sendVideo(packet: ByteArray)
}

/**
 * One stream from `start` to `stop`: takes the finished pictures of the stage, encodes them and hands them to the link.
 *
 * Pictures that would only wait somewhere are left out before they are encoded. That keeps the delay short, and the
 * stream stays complete for the decoder.
 *
 * All functions can be called from any thread. The work is done on a thread of its own.
 *
 * @param onFailing called with true when a restart of the encoder has not helped, and with false when it works again
 */
internal class VideoStream(
    private val stage: PictureStage,
    private val link: VideoLink,
    private val onFailing: (Boolean) -> Unit,
) {
    /** What the stream looks like now, null while there is no encoder. */
    @Volatile
    var format: VideoFormat? = null
        private set

    /** How many pictures were left out so far because encoder or link were behind. */
    @Volatile
    var dropped = 0L
        private set

    /** Pictures per second that leave the encoder. */
    val measuredFps: Double get() = meter.rate(SystemClock.elapsedRealtime())

    private val meter = RateMeter()
    private val thread = HandlerThread("encoder", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    private val handler = Handler(thread.looper)

    // Everything below belongs to the thread.
    private var wanted: Wanted? = null
    private var running: Running? = null
    private var sequence = 0L
    private var failures = 0
    private var isFailing = false
    private var retryDelay = RETRY_MS
    private var lastKeyFrameMs = 0L

    private data class Wanted(val format: VideoFormat, val maxFps: Int)

    /**
     * Encodes in this format from now on, or not at all.
     *
     * @param maxFps lets fewer pictures through than the format says
     */
    fun use(format: VideoFormat?, maxFps: Int = Int.MAX_VALUE) {
        handler.post {
            val old = wanted
            wanted = format?.let { Wanted(it, maxFps) }
            running?.maxFps = maxFps
            if (old?.format != format) {
                failures = 0
                restart()
            }
        }
    }

    fun requestKeyFrame() {
        handler.post {
            // Many requests in a row must not fill the link with key frames.
            handler.removeCallbacks(keyFrame)
            handler.postDelayed(keyFrame, maxOf(0, lastKeyFrameMs + KEY_FRAME_PAUSE_MS - SystemClock.elapsedRealtime()))
        }
    }

    private val keyFrame = Runnable { running?.encoder?.requestKeyFrame() }

    /** Returns at once. The encoder is released as soon as possible. */
    fun close() {
        handler.post {
            wanted = null
            stop()
            thread.quitSafely()
        }
    }

    private val retry = Runnable(::restart)

    private fun restart() {
        stop()
        val format = wanted?.format ?: return
        try {
            running = Running(format, wanted!!.maxFps)
        } catch (e: IllegalStateException) {
            Log.w(TAG, "Cannot encode: ${e.message}")
            fail()
        }
    }

    private fun stop() {
        handler.removeCallbacks(retry)
        running?.close()
        running = null
        format = null
    }

    private fun fail() {
        stop()
        failures++
        // A single restart is over before anybody could do something about it.
        if (isFailing) onFailing(true)
        isFailing = true
        handler.postDelayed(retry, retryDelay)
        retryDelay = minOf(retryDelay * 2, LONGEST_RETRY_MS)
    }

    private fun onWorking() {
        if (!isFailing) return
        isFailing = false
        retryDelay = RETRY_MS
        onFailing(false)
    }

    /** An encoder at work. */
    private inner class Running(private val format: VideoFormat, @Volatile var maxFps: Int) : PictureSink, VideoEncoder.Output {
        private val backlog = EncoderBacklog()
        private val rateLimit = RateLimit()
        private var bitrate = link.bitrate
        val encoder = VideoEncoder(format, bitrate, failures, handler, this)
        override val surface: Surface = encoder.surface
        override val usesBt601: Boolean get() = encoder.usesBt601

        init {
            this@VideoStream.format = format
            stage.setSink(this)
        }

        /** Called on the thread of the stage. */
        override fun wants(captureTimeNs: Long, missed: Int): Boolean {
            if (maxFps < format.fps && !rateLimit.allows(captureTimeNs, maxFps)) return false
            val now = SystemClock.elapsedRealtime()
            val wanted = link.canTakePicture() && backlog.hasRoom(now)
            dropped += if (wanted) missed else missed + 1
            if (wanted) backlog.add(captureTimeNs / 1000, now)
            if (backlog.isStuck) handler.post(::onEncoderFailed)
            return wanted
        }

        override fun onEncoded(captureTimeUs: Long, keyFrame: Boolean, vararg parts: ByteBuffer) {
            if (running !== this) return
            val now = SystemClock.elapsedRealtime()
            backlog.remove(captureTimeUs, now)
            meter.count(now)
            if (keyFrame) lastKeyFrameMs = now
            link.sendVideo(Packet.video(keyFrame, sequence++, captureTimeUs, format.size.width, format.size.height, *parts))
            onWorking()
            val possible = link.bitrate
            if (abs(possible - bitrate) > bitrate * SMALLEST_CHANGE) {
                bitrate = possible
                encoder.changeBitrate(possible)
            }
        }

        override fun onEncoderFailed() {
            if (running === this) fail()
        }

        fun close() {
            stage.removeSink(this)
            encoder.close()
        }
    }

    private companion object {
        const val RETRY_MS = 300L
        const val LONGEST_RETRY_MS = 8000L
        const val KEY_FRAME_PAUSE_MS = 300
        const val SMALLEST_CHANGE = 0.03
    }
}
