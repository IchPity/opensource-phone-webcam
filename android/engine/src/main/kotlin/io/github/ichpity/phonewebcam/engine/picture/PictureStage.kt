package io.github.ichpity.phonewebcam.engine.picture

import android.opengl.EGLSurface
import android.opengl.GLES20
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.PhoneOrientation
import io.github.ichpity.phonewebcam.protocol.PictureLayout
import io.github.ichpity.phonewebcam.protocol.PictureSetup
import io.github.ichpity.phonewebcam.protocol.PictureSize
import java.util.concurrent.CountDownLatch
import java.util.concurrent.ExecutionException
import java.util.concurrent.FutureTask
import java.util.concurrent.TimeUnit

/** How the finished picture is supposed to look. */
internal data class Look(
    val output: PictureSize = PictureSize(1280, 720),
    val orientation: Orientation = Orientation.AUTO,
    val tilt: Double = 0.0,
    val framing: Framing = Framing.FILL,
    val mirror: Boolean = false,
)

/** Takes the finished pictures. Called on the picture thread. */
internal interface PictureSink {
    val surface: Surface

    /** The pictures are converted with BT.601 afterwards, although everybody else takes them for BT.709. */
    val usesBt601: Boolean get() = false

    /**
     * Called for every picture of the camera. Returns whether it is wanted, and only then it is drawn.
     *
     * @param missed how many pictures before this one came too fast to be looked at
     */
    fun wants(captureTimeNs: Long, missed: Int): Boolean
}

/**
 * Turns the pictures of the camera into finished ones, and draws them to a [PictureSink] and to the preview.
 *
 * It has a thread of its own, and OpenGL is only in use while there is a camera. All functions can be called from any
 * other thread.
 */
internal class PictureStage(private val phone: PhoneOrientation, private val onPicture: () -> Unit) {
    @Volatile
    var look = Look()

    /** Clockwise rotation that was applied to the last picture. */
    @Volatile
    var rotation = 0.0
        private set

    private val thread = HandlerThread("picture", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    private val handler = Handler(thread.looper)

    // Everything below belongs to the thread.
    private var gl: Gl? = null
    private val inputs = mutableListOf<CameraInput>()
    private var layout = PictureLayout(phone)
    private var clock = CaptureClock(saysBootTime = true)
    private var sink: PictureSink? = null
    private var sinkOutput: Output? = null
    private var preview: Output? = null

    /**
     * Prepares for the pictures of a camera, which has to put them into the surface of the result. The camera that was
     * opened last is the one that is shown.
     *
     * @throws IllegalStateException if OpenGL does not work
     */
    fun openInput(view: CameraView): CameraInput {
        val task = FutureTask {
            if (gl == null) gl = Gl()
            layout = PictureLayout(phone)
            clock = CaptureClock(view.usesBootTime)
            CameraInput(view, handler, ::process).also { inputs += it }
        }
        handler.post(task)
        return try {
            task.get()
        } catch (e: ExecutionException) {
            throw IllegalStateException("OpenGL does not work", e.cause)
        }
    }

    /** Has to be called after the camera has stopped using the surface. */
    fun closeInput(input: CameraInput) {
        handler.post {
            input.close()
            inputs -= input
            if (inputs.isEmpty()) stopDrawing()
        }
    }

    fun setSink(sink: PictureSink) {
        handler.post {
            sinkOutput?.release()
            this.sink = sink
            sinkOutput = Output(sink.surface)
        }
    }

    /** Returns after the last access to the surface, unless something is stuck. */
    fun removeSink(sink: PictureSink) = runAndWait {
        if (this.sink === sink) {
            sinkOutput?.release()
            sinkOutput = null
            this.sink = null
        }
    }

    fun attachPreview(surface: Surface) {
        handler.post {
            if (preview?.surface === surface) return@post
            preview?.release()
            preview = Output(surface, isPreview = true)
        }
    }

    /** Returns after the last access to the surface. */
    fun detachPreview(surface: Surface) = runAndWait {
        if (preview?.surface === surface) {
            preview?.release()
            preview = null
        }
    }

    private fun runAndWait(action: () -> Unit) {
        val done = CountDownLatch(1)
        handler.post {
            action()
            done.countDown()
        }
        if (!done.await(LONGEST_WAIT_MS, TimeUnit.MILLISECONDS)) Log.w(TAG, "The picture stage is stuck")
    }

    private fun process(input: CameraInput) {
        val gl = gl
        if (gl == null || input !== inputs.lastOrNull()) return
        val missed = input.takeNewest() ?: return
        val time = clock.captureTime(input.timestampNs, SystemClock.elapsedRealtimeNanos(), System.nanoTime())
        onPicture()

        val look = look
        val view = input.view
        val setup = PictureSetup(view.facing, view.sensorOrientation, view.size, look.output, look.orientation, look.tilt, look.framing)
        val placement = layout.place(setup, SystemClock.elapsedRealtime())
        rotation = placement.rotation

        val outputs = listOfNotNull(sinkOutput?.takeIf { sink?.wants(time, missed) == true }, preview)
        if (outputs.isEmpty()) return
        gl.renderer.prepare(input, placement, look.mirror, look.output)
        for (output in outputs) {
            val forBt601 = output !== preview && sink?.usesBt601 == true
            output.draw(gl.egl, time) { size -> gl.renderer.draw(input, placement, look.mirror, look.output, size, forBt601) }
        }
    }

    private fun stopDrawing() {
        val gl = gl ?: return
        preview?.draw(gl.egl, SystemClock.elapsedRealtimeNanos()) { gl.renderer.drawNothing() }
        sinkOutput?.release()
        preview?.release()
        gl.egl.close()
        this.gl = null
    }

    private class Gl {
        val egl = Egl()
        val renderer = PictureRenderer()
    }

    private inner class Output(val surface: Surface, private val isPreview: Boolean = false) {
        private var target: EGLSurface? = null
        private var isBroken = false

        fun draw(egl: Egl, timeNs: Long, content: (PictureSize) -> Unit) {
            if (isBroken) return
            try {
                val target = target ?: egl.createSurface(surface).also { target = it }
                check(egl.use(target)) { "The surface is gone" }
                if (isPreview) egl.doNotWaitForDisplay()
                content(egl.size(target))
                check(egl.finishPicture(target, timeNs)) { "The surface is gone" }
            } catch (e: IllegalStateException) {
                // Whoever owns the surface notices that as well and brings a new one.
                Log.w(TAG, "Cannot draw to the ${if (isPreview) "preview" else "encoder"}: ${e.message}")
                release()
                isBroken = true
            }
        }

        fun release() {
            target?.let { gl?.egl?.destroy(it) }
            target = null
        }
    }

    private companion object {
        const val LONGEST_WAIT_MS = 1000L
    }
}
