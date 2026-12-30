package io.github.ichpity.phonewebcam.engine

import android.hardware.SensorPrivacyManager
import android.os.Build
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import io.github.ichpity.phonewebcam.engine.microphone.PhoneMicrophone
import io.github.ichpity.phonewebcam.engine.microphone.Tone
import io.github.ichpity.phonewebcam.engine.picture.PictureCatcher
import io.github.ichpity.phonewebcam.engine.picture.waitUntil
import io.github.ichpity.phonewebcam.engine.video.VideoDecoder
import io.github.ichpity.phonewebcam.protocol.ByeReason
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Message
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Packet
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import io.github.ichpity.phonewebcam.protocol.TestIdentity
import io.github.ichpity.phonewebcam.protocol.TestPc
import io.github.ichpity.phonewebcam.protocol.Thermal
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Before
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File
import java.io.IOException

/** The whole engine with the camera of the phone, and a PC that connects the way it does over USB. */
@RunWith(AndroidJUnit4::class)
class DiagnosisTest {
    private val instrumentation = InstrumentationRegistry.getInstrumentation()
    private val engine = WebcamEngine.get(instrumentation.targetContext)
    private val identity = TestIdentity()
    private var pc: TestPc? = null

    private fun onMain(action: () -> Unit) = instrumentation.runOnMainSync(action)

    /** Waits for a state of the engine and returns it. */
    private fun await(what: String, condition: (EngineState) -> Boolean): EngineState {
        waitUntil(what, 20_000) { condition(engine.state.value) }
        return engine.state.value
    }

    @Before
    fun switchOn() {
        (engine as Engine).openMicrophone = ::Tone
        onMain {
            engine.setAppVisible(true)
            engine.switchOn()
            engine.change(SettingsChange(width = 640, height = 360, fps = 30))
        }
        await("listening") { it.on && it.port != null && it.cameras.isNotEmpty() }
    }

    @After
    fun switchOff() {
        onMain {
            engine.switchOff()
            engine.setMicrophoneAllowed(false)
            engine.forgetPc(identity.fingerprint.hex)
            engine.setAppVisible(false)
        }
        await("everything is off") { !it.on && !it.cameraActive && it.pc == null }
        pc?.close()
    }

    /** Pairs like a user does, who allows the PC on the phone. */
    private fun connect(): TestPc = TestPc(engine.state.value.port!!, identity).also { pc = it }.apply {
        if (greet().paired != true) {
            val code = requestCode()
            val request = await("code is shown") { it.pairing != null }.pairing!!
            assertEquals(code, request.code)
            onMain { engine.answerPairing(request, allow = true) }
            assertTrue(await<Message.PairResult>().ok)
        }
        pingRegularly()
    }


    private fun kinds(): Map<String, Int> = File("/proc/self/fd").listFiles()!!
        .mapNotNull { runCatching { android.system.Os.readlink(it.path) }.getOrNull() }
        .groupingBy { it.replace(Regex("[0-9]+"), "#").take(70) }.eachCount()

    private fun changes(a: Map<String, Int>, b: Map<String, Int>) =
        (a.keys + b.keys).associateWith { (b[it] ?: 0) - (a[it] ?: 0) }.filterValues { it != 0 }.toString()

    @Test
    fun a_openFiles() {
        val pc = connect()
        fun once() {
            pc.send(Message.Start)
            pc.awaitVideo()
            pc.send(Message.Stop)
            await("camera is off") { !it.cameraActive }
        }
        repeat(3) { once() }
        val first = kinds()
        val report = StringBuilder("FILES at first ${first.values.sum()} $first\n")
        repeat(5) { round ->
            repeat(12) { once() }
            SystemClock.sleep(1000)
            val before = kinds()
            Runtime.getRuntime().gc()
            SystemClock.sleep(1500)
            val after = kinds()
            report.append("after ${(round + 1) * 12}: ${changes(first, before)} and after gc ${changes(first, after)}\n")
        }
        throw AssertionError(report.toString())
    }

    @Test
    fun b_cameraPauses() {
        org.junit.Assume.assumeTrue(Build.VERSION.SDK_INT < 28)
        val report = StringBuilder("PAUSES\n")
        val pc = connect()
        pc.send(Message.Start)
        pc.awaitVideo()
        fun note(name: String, seconds: Int, next: () -> Unit) {
            val begin = SystemClock.elapsedRealtime()
            var last = begin
            var count = 0
            while (SystemClock.elapsedRealtime() - begin < seconds * 1000) {
                next()
                val now = SystemClock.elapsedRealtime()
                count++
                if (now - last > 700) report.append("$name at ${(now - begin) / 1000} s: ${now - last} ms\n")
                last = now
            }
            report.append("$name: $count pictures in $seconds s\n")
        }
        note("engine", 150) { pc.awaitVideo() }
        pc.send(Message.Stop)
        await("camera is off") { !it.cameraActive }

        val context = instrumentation.targetContext
        val manager = context.getSystemService(android.hardware.camera2.CameraManager::class.java)
        val thread = android.os.HandlerThread("plain").apply { start() }
        val handler = android.os.Handler(thread.looper)
        val arrived = java.util.concurrent.LinkedBlockingQueue<Unit>()
        val reader = android.media.ImageReader.newInstance(640, 480, android.graphics.ImageFormat.YUV_420_888, 3)
        reader.setOnImageAvailableListener({ it.acquireLatestImage()?.close(); arrived.put(Unit) }, handler)
        val opened = java.util.concurrent.LinkedBlockingQueue<android.hardware.camera2.CameraDevice>()
        @Suppress("MissingPermission")
        manager.openCamera(engine.state.value.settings.camera, object : android.hardware.camera2.CameraDevice.StateCallback() {
            override fun onOpened(camera: android.hardware.camera2.CameraDevice) { opened.put(camera) }
            override fun onDisconnected(camera: android.hardware.camera2.CameraDevice) = camera.close()
            override fun onError(camera: android.hardware.camera2.CameraDevice, error: Int) = camera.close()
        }, handler)
        val device = opened.take()
        val configured = java.util.concurrent.LinkedBlockingQueue<android.hardware.camera2.CameraCaptureSession>()
        @Suppress("DEPRECATION")
        device.createCaptureSession(listOf(reader.surface), object : android.hardware.camera2.CameraCaptureSession.StateCallback() {
            override fun onConfigured(session: android.hardware.camera2.CameraCaptureSession) { configured.put(session) }
            override fun onConfigureFailed(session: android.hardware.camera2.CameraCaptureSession) = Unit
        }, handler)
        val request = device.createCaptureRequest(android.hardware.camera2.CameraDevice.TEMPLATE_PREVIEW).apply { addTarget(reader.surface) }.build()
        configured.take().setRepeatingRequest(request, null, handler)
        note("plain camera", 150) { arrived.take() }
        device.close()
        thread.quitSafely()
        throw AssertionError(report.toString())
    }

    @Test
    fun c_microphoneSpeed() {
        org.junit.Assume.assumeTrue(Build.VERSION.SDK_INT >= 31)
        val report = StringBuilder("MICROPHONE\n")
        val samples = ShortArray(960)
        PhoneMicrophone().use { microphone ->
            val timeline = io.github.ichpity.phonewebcam.engine.microphone.SoundTimeline()
            val begin = SystemClock.elapsedRealtime()
            var second = 0
            var read = 0
            var placed = 0
            while (second < 300) {
                microphone.read(samples)
                read++
                val stamp = microphone.stamp()
                if (timeline.place(960, stamp, SystemClock.elapsedRealtimeNanos()) != null) placed++
                if (SystemClock.elapsedRealtime() - begin > (second + 20) * 1000) {
                    second += 20
                    report.append("$second s: read $read, used $placed, stamp ${stamp?.number}\n")
                    read = 0
                    placed = 0
                }
            }
        }
        throw AssertionError(report.toString())
    }
}
