package io.github.ichpity.phonewebcam.engine

import android.hardware.SensorPrivacyManager
import android.os.Build
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import io.github.ichpity.phonewebcam.engine.microphone.PhoneMicrophone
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
class SoakTest {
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
        (engine as Engine).openMicrophone = ::PhoneMicrophone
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

    @Test
    fun soak() {
        val pc = connect()
        onMain { engine.setMicrophoneAllowed(true) }
        pc.send(Message.Start)
        pc.send(Message.StartAudio)
        val report = StringBuilder("SOAK\n")
        val begin = SystemClock.elapsedRealtime()
        var minute = 0
        val videoAges = mutableListOf<Long>()
        val audioAges = mutableListOf<Long>()
        val pauses = mutableListOf<Long>()
        var lastPicture = 0L
        var next = -1L
        var gaps = 0
        var missing = 0L
        val starts = mutableListOf<Long>()
        var status: Message.Status? = null
        fun List<Long>.at(share: Double) = if (isEmpty()) -1 else sorted()[((size - 1) * share).toInt()] / 1000
        while (minute < 10) {
            val packet = pc.read() ?: break
            val now = SystemClock.elapsedRealtimeNanos() / 1000
            when (packet.type) {
                Packet.VIDEO -> {
                    videoAges += now - io.github.ichpity.phonewebcam.protocol.VideoFrame.parse(packet).captureTime
                    if (lastPicture > 0) pauses += now - lastPicture
                    lastPicture = now
                }
                Packet.AUDIO -> {
                    val sound = io.github.ichpity.phonewebcam.protocol.AudioFrame.parse(packet)
                    audioAges += now - sound.captureTime
                    if (next >= 0 && sound.position != next) { gaps++; missing += sound.position - next }
                    next = sound.position + sound.samples.size
                    starts += sound.captureTime - sound.position * 1_000_000 / 48_000
                }
                else -> Message.parse(packet.payload).let { pc.answerPing(it); if (it is Message.Status) status = it }
            }
            if (SystemClock.elapsedRealtime() - begin >= (minute + 1) * 60_000) {
                minute++
                val memory = File("/proc/self/status").readLines().filter { it.startsWith("VmRSS") }.joinToString().filter(Char::isDigit).toInt() / 1024
                Runtime.getRuntime().gc()
                val heap = Runtime.getRuntime().run { totalMemory() - freeMemory() } / 1_048_576
                val native = android.os.Debug.getNativeHeapAllocatedSize() / 1_048_576
                report.append("min $minute: ${videoAges.size} pictures age ${videoAges.at(0.5)}/${videoAges.at(0.95)} ms, longest pause ${pauses.at(1.0)}, ")
                    .append("${audioAges.size} sounds age ${audioAges.at(0.5)}/${audioAges.at(0.95)} ms, $gaps gaps $missing samples, start moved ${(starts.last() - starts.first())} us range ${starts.max() - starts.min()}, ")
                    .append("rss $memory heap $heap native $native MB, threads ${Thread.activeCount()} files ${File("/proc/self/fd").list()!!.size}, ")
                    .append("dropped ${status?.dropped} ${status?.bitrate} kbit/s mic ${status?.microphone} problem ${status?.problem}\n")
                videoAges.clear(); audioAges.clear(); pauses.clear(); starts.clear()
            }
        }
        throw AssertionError(report.toString())
    }
}
