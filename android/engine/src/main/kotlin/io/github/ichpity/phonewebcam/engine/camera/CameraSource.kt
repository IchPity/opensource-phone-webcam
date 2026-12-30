package io.github.ichpity.phonewebcam.engine.camera

import android.Manifest
import android.app.AppOpsManager
import android.content.Context
import android.content.pm.PackageManager
import android.hardware.camera2.CameraAccessException
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CameraMetadata
import android.hardware.camera2.CaptureRequest
import android.hardware.camera2.CaptureResult
import android.hardware.camera2.TotalCaptureResult
import android.hardware.camera2.params.OutputConfiguration
import android.hardware.camera2.params.SessionConfiguration
import android.os.Build
import android.os.Handler
import android.os.HandlerThread
import android.os.Process
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import io.github.ichpity.phonewebcam.engine.picture.CameraInput
import io.github.ichpity.phonewebcam.engine.picture.CameraView
import io.github.ichpity.phonewebcam.engine.picture.PictureStage
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.Focus
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.StreamProblem

/** A camera and what it has to deliver. */
internal data class CameraWish(val lens: Lens, val size: PictureSize, val controls: CameraControls)

/**
 * Keeps the wanted camera open and lets it put its pictures into the stage. When something goes wrong, it reports the
 * problem and tries again until it works or the camera is not wanted any more.
 *
 * It has a thread of its own, where [onChanged] is called as well.
 */
internal class CameraSource(
    private val context: Context,
    private val stage: PictureStage,
    private val onChanged: (State) -> Unit,
) {
    /** @property isOpen the camera is in use, or about to be */
    data class State(val isOpen: Boolean = false, val problem: StreamProblem? = null)

    private val manager = context.getSystemService(CameraManager::class.java)
    private val permissions = context.getSystemService(AppOpsManager::class.java)
    private val thread = HandlerThread("camera", Process.THREAD_PRIORITY_DISPLAY).apply { start() }
    private val handler = Handler(thread.looper)

    /** When the last picture arrived, or before the first one, when the camera got a step further. */
    @Volatile
    private var lastProgressMs = 0L

    // Everything below belongs to the thread.
    private var wish: CameraWish? = null
    private var opened: Opened? = null
    private var state = State()
    private var failures = 0
    private var failedAtMs = 0L

    /** There was a failure, and the next attempt has to wait. */
    private var isWaiting = false

    /** Closes the camera with null. Returns at once, [onChanged] tells about the progress. */
    fun want(wish: CameraWish?) {
        handler.post {
            val old = this.wish
            this.wish = wish
            if (old == null && wish != null) watchOthers(true)
            if (old != null && wish == null) watchOthers(false)
            if (old?.lens != wish?.lens) {
                failures = 0
                stopWaiting()
                if (wish == null) report(problem = null)
            }
            update()
        }
    }

    /** Has to be called for every picture of the camera, from any thread. */
    fun onPicture() = madeProgress()

    private fun madeProgress() {
        lastProgressMs = SystemClock.elapsedRealtime()
    }

    private fun update() {
        val wish = wish
        val opened = opened
        when {
            opened == null -> if (wish != null && !isWaiting) open(wish)
            wish == null || wish.lens.id != opened.id -> opened.close()
            else -> opened.show(wish)
        }
    }

    private fun open(wish: CameraWish) {
        val attempt = Opened(wish.lens.id)
        opened = attempt
        report(state.problem)
        try {
            manager.openCamera(wish.lens.id, attempt, handler)
            attempt.watch()
        } catch (e: SecurityException) {
            attempt.giveUp(StreamProblem.CAMERA_PERMISSION, e)
        } catch (e: CameraAccessException) {
            attempt.giveUp(problemOf(e), e)
        } catch (e: IllegalArgumentException) {
            attempt.giveUp(StreamProblem.CAMERA_FAILED, e)
        }
    }

    private fun report(problem: StreamProblem?) {
        val new = State(opened != null, problem)
        if (new == state) return
        state = new
        onChanged(new)
    }

    /** Sees to it that there is a next attempt, sooner or later. */
    private fun failed(problem: StreamProblem) {
        failures++
        failedAtMs = SystemClock.elapsedRealtime()
        report(problem)
        waitForRetry()
    }

    private fun waitForRetry() {
        stopWaiting()
        isWaiting = true
        handler.postDelayed(retry, minOf(FIRST_RETRY_MS shl (failures - 1).coerceAtMost(5), LONGEST_RETRY_MS))
    }

    private fun stopWaiting() {
        isWaiting = false
        handler.removeCallbacks(retry)
    }

    private val retry = Runnable {
        // While the cameras are blocked, every attempt would make the system ask the user to allow them.
        if (state.problem == StreamProblem.CAMERA_DISABLED && isBlocked()) {
            waitForRetry()
        } else {
            stopWaiting()
            update()
        }
    }

    /** Something has changed that could be the reason for a failure. */
    private fun retrySoon() {
        // Closing the camera after a failure looks like that as well, and must not lead to attempts without a pause.
        if (isWaiting && SystemClock.elapsedRealtime() - failedAtMs >= FIRST_RETRY_MS) retry.run()
    }

    private val availability = object : CameraManager.AvailabilityCallback() {
        override fun onCameraAvailable(cameraId: String) {
            if (cameraId == wish?.lens?.id) retrySoon()
        }

        override fun onCameraAccessPrioritiesChanged() = retrySoon()
    }

    private val permissionWatcher = AppOpsManager.OnOpChangedListener { _, _ ->
        handler.post { if (isBlocked()) opened?.fail(StreamProblem.CAMERA_DISABLED) else retrySoon() }
    }

    private fun watchOthers(watch: Boolean) {
        if (watch) {
            manager.registerAvailabilityCallback(availability, handler)
            permissions.startWatchingMode(AppOpsManager.OPSTR_CAMERA, context.packageName, permissionWatcher)
        } else {
            manager.unregisterAvailabilityCallback(availability)
            permissions.stopWatchingMode(permissionWatcher)
        }
    }

    /** The user can block all cameras in the quick settings. Then there are only black pictures. */
    private fun isBlocked(): Boolean = Build.VERSION.SDK_INT >= 29 &&
        permissions.unsafeCheckOpNoThrow(AppOpsManager.OPSTR_CAMERA, Process.myUid(), context.packageName) == AppOpsManager.MODE_IGNORED &&
        context.checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED

    /** A camera from the request to open it until it is closed. */
    private inner class Opened(val id: String) : CameraDevice.StateCallback() {
        private var device: CameraDevice? = null
        private var isClosing = false
        private var shooting: Shooting? = null

        /** Those that the camera may still be using. */
        private val inputs = mutableListOf<CameraInput>()

        override fun onOpened(camera: CameraDevice) {
            device = camera
            madeProgress()
            when {
                isClosing || opened !== this -> camera.close()
                isBlocked() -> fail(StreamProblem.CAMERA_DISABLED)
                else -> update()
            }
        }

        override fun onDisconnected(camera: CameraDevice) {
            device = camera
            fail(if (isBlocked()) StreamProblem.CAMERA_DISABLED else StreamProblem.CAMERA_IN_USE)
        }

        override fun onError(camera: CameraDevice, error: Int) {
            device = camera
            Log.w(TAG, "Camera error $error")
            fail(
                when (error) {
                    ERROR_CAMERA_IN_USE, ERROR_MAX_CAMERAS_IN_USE -> StreamProblem.CAMERA_IN_USE
                    ERROR_CAMERA_DISABLED -> StreamProblem.CAMERA_DISABLED
                    else -> StreamProblem.CAMERA_FAILED
                },
            )
        }

        override fun onClosed(camera: CameraDevice) = finish()

        fun show(wish: CameraWish) {
            val device = device
            if (device == null || isClosing) return
            val shooting = shooting
            if (shooting != null && shooting.lens == wish.lens && shooting.size == wish.size) return shooting.adjust(wish.controls)
            try {
                this.shooting = Shooting(device, wish)
                // This has blocked the thread, sometimes for seconds.
                madeProgress()
            } catch (e: CameraAccessException) {
                fail(problemOf(e))
            } catch (e: RuntimeException) {
                // Many things can throw here when the camera has just been taken away or the phone does not keep its promises.
                Log.w(TAG, "Cannot take pictures: ${e.message}")
                fail(StreamProblem.CAMERA_FAILED)
            }
        }

        fun fail(problem: StreamProblem) {
            if (isClosing) return
            failed(problem)
            close()
        }

        /** For failures before there is anything to close. */
        fun giveUp(problem: StreamProblem, reason: Exception) {
            Log.w(TAG, "Cannot open the camera: ${reason.message}")
            opened = null
            failed(problem)
        }

        fun close() {
            if (isClosing) return
            isClosing = true
            handler.removeCallbacks(watchdog)
            handler.postDelayed(abandon, LONGEST_CLOSING_MS)
            device?.close()
        }

        /** Notices a camera that says nothing any more. */
        fun watch() {
            madeProgress()
            handler.postDelayed(watchdog, WATCH_INTERVAL_MS)
        }

        private val watchdog = object : Runnable {
            override fun run() {
                // After each failure it gets more time, in case it is only slow.
                if (SystemClock.elapsedRealtime() - lastProgressMs > LONGEST_SILENCE_MS shl failures.coerceAtMost(2)) {
                    Log.w(TAG, "The camera does not deliver any pictures")
                    fail(StreamProblem.CAMERA_FAILED)
                } else {
                    handler.postDelayed(this, WATCH_INTERVAL_MS)
                }
            }
        }

        /** Does not wait forever for a camera that cannot be closed. */
        private val abandon = Runnable(::finish)

        private fun finish() {
            handler.removeCallbacks(watchdog)
            handler.removeCallbacks(abandon)
            inputs.forEach(stage::closeInput)
            inputs.clear()
            if (opened !== this) return
            opened = null
            report(state.problem)
            update()
        }

        /** Takes one picture after the other. */
        private inner class Shooting(private val device: CameraDevice, wish: CameraWish) : CameraCaptureSession.StateCallback() {
            val lens = wish.lens
            val size = wish.size
            private var controls = wish.controls
            private val requests = CameraRequests(manager.getCameraCharacteristics(lens.id))
            private val input = stage.openInput(CameraView(size, lens.facing, currentOrientation(), lens.usesBootTime))
            private var session: CameraCaptureSession? = null
            private var isWorking = false
            private var isFocusLocked = false
            private var focusSinceMs = 0L

            init {
                inputs += input
                createSession(input.surface)
            }

            /** It depends on the state of a folding phone. */
            private fun currentOrientation() =
                manager.getCameraCharacteristics(lens.physicalId ?: lens.id)[CameraCharacteristics.SENSOR_ORIENTATION] ?: lens.sensorOrientation

            private fun createSession(surface: Surface) {
                if (Build.VERSION.SDK_INT >= 28) {
                    val output = OutputConfiguration(surface)
                    lens.physicalId?.let(output::setPhysicalCameraId)
                    // Otherwise the system holds pictures back to deliver them more evenly.
                    if (Build.VERSION.SDK_INT >= 33) output.timestampBase = OutputConfiguration.TIMESTAMP_BASE_SENSOR
                    val configuration = SessionConfiguration(SessionConfiguration.SESSION_REGULAR, listOf(output), handler::post, this)
                    configuration.sessionParameters = request().build()
                    device.createCaptureSession(configuration)
                } else {
                    @Suppress("DEPRECATION")
                    device.createCaptureSession(listOf(surface), this, handler)
                }
            }

            private fun request() = device.createCaptureRequest(CameraDevice.TEMPLATE_RECORD).apply {
                addTarget(input.surface)
                requests.fill(this, controls)
            }

            override fun onConfigured(session: CameraCaptureSession) {
                if (shooting !== this || isClosing) return
                madeProgress()
                this.session = session
                // The surface of the session before this one is not in use any more.
                inputs.filter { it !== input }.forEach(stage::closeInput)
                inputs.retainAll { it === input }
                repeat()
            }

            override fun onConfigureFailed(session: CameraCaptureSession) {
                if (shooting === this) fail(StreamProblem.CAMERA_FAILED)
            }

            fun adjust(controls: CameraControls) {
                if (controls == this.controls) return
                this.controls = controls
                if (session != null) repeat()
            }

            private fun repeat() {
                focusSinceMs = SystemClock.elapsedRealtime()
                send { session, request ->
                    if (isFocusLocked && controls.focus == Focus.AUTO) {
                        isFocusLocked = false
                        request.trigger(CameraMetadata.CONTROL_AF_TRIGGER_CANCEL, session)
                    }
                    session.setRepeatingRequest(request.build(), results, handler)
                }
            }

            private fun CaptureRequest.Builder.trigger(trigger: Int, session: CameraCaptureSession) {
                set(CaptureRequest.CONTROL_AF_TRIGGER, trigger)
                session.capture(build(), null, null)
                set(CaptureRequest.CONTROL_AF_TRIGGER, CameraMetadata.CONTROL_AF_TRIGGER_IDLE)
            }

            private fun send(action: (CameraCaptureSession, CaptureRequest.Builder) -> Unit) {
                try {
                    action(session ?: return, request())
                } catch (e: CameraAccessException) {
                    fail(problemOf(e))
                } catch (e: IllegalStateException) {
                    // The camera was taken away a moment ago, which is reported as well.
                    Log.w(TAG, "Cannot reach the camera: ${e.message}")
                } catch (e: IllegalArgumentException) {
                    Log.w(TAG, "The camera does not accept the settings: ${e.message}")
                    fail(StreamProblem.CAMERA_FAILED)
                }
            }

            private val results = object : CameraCaptureSession.CaptureCallback() {
                override fun onCaptureCompleted(session: CameraCaptureSession, request: CaptureRequest, result: TotalCaptureResult) {
                    if (shooting !== this@Shooting || isClosing) return
                    if (!isWorking) {
                        isWorking = true
                        failures = 0
                        report(problem = null)
                    }
                    if (controls.focus == Focus.LOCKED && !isFocusLocked && requests.focusesByItself) lockFocus(result)
                }
            }

            /** Locks as soon as the picture is sharp, or when that takes too long. */
            private fun lockFocus(result: CaptureResult) {
                val isSharp = result[CaptureResult.CONTROL_AF_STATE] == CameraMetadata.CONTROL_AF_STATE_PASSIVE_FOCUSED
                if (!isSharp && SystemClock.elapsedRealtime() - focusSinceMs < LONGEST_FOCUSING_MS) return
                isFocusLocked = true
                send { session, request -> request.trigger(CameraMetadata.CONTROL_AF_TRIGGER_START, session) }
            }
        }
    }

    private fun problemOf(e: CameraAccessException): StreamProblem = when (e.reason) {
        CameraAccessException.CAMERA_IN_USE, CameraAccessException.MAX_CAMERAS_IN_USE -> StreamProblem.CAMERA_IN_USE
        CameraAccessException.CAMERA_DISABLED -> StreamProblem.CAMERA_DISABLED
        else -> StreamProblem.CAMERA_FAILED
    }

    private companion object {
        const val FIRST_RETRY_MS = 500L
        const val LONGEST_RETRY_MS = 5000L
        const val WATCH_INTERVAL_MS = 1000L
        const val LONGEST_SILENCE_MS = 6000L
        const val LONGEST_CLOSING_MS = 5000L
        const val LONGEST_FOCUSING_MS = 2000L
    }
}
