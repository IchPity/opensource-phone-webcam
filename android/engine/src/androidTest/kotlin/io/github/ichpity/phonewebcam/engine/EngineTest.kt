package io.github.ichpity.phonewebcam.engine

import android.hardware.SensorPrivacyManager
import android.os.Build
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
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
class EngineTest {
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

    /**
     * The status with which the phone answers the last message, and not one that was already on its way.
     *
     * The phone does one thing after the other and answers `set` with `settings`, so the answer is the last one before that.
     */
    private fun TestPc.answer(): Message.Status {
        send(Message.ChangeSettings(JsonObject(emptyMap())))
        var last: Message.Status? = null
        while (true) {
            val message = readMessage()!!
            answerPing(message)
            if (message is Message.Status) last = message
            if (message is Message.Settings) return last!!
        }
    }

    @Test
    fun aPairedPcGetsVideoAndTheCameraIsOnlyOnWhileItIsNeeded() {
        val pc = connect()
        val capabilities = pc.await<Message.Capabilities>()
        assertTrue(capabilities.orientationSensor)
        assertTrue(capabilities.cameras.any { it.facing == Facing.BACK })
        assertEquals(640, pc.await<Message.Settings>().settings.width)
        assertFalse(pc.await<Message.Status>().streaming)
        assertFalse(engine.state.value.cameraActive)

        pc.send(Message.Start)
        assertTrue(pc.answer().streaming)
        val first = pc.awaitVideo()
        assertTrue(first.keyFrame)
        assertEquals(0, first.sequence)
        assertEquals(640 to 360, first.width to first.height)
        val frames = mutableListOf(first)
        val ages = List(60) {
            val frame = pc.awaitVideo()
            assertEquals(frames.last().sequence + 1, frame.sequence)
            assertTrue("capture times grow", frame.captureTime > frames.last().captureTime)
            frames += frame
            SystemClock.elapsedRealtimeNanos() / 1000 - frame.captureTime
        }
        assertTrue("ages in microseconds: $ages", ages.min() >= 0 && ages.sorted()[30] < 500_000)
        waitUntil("the measured rate", 20_000) {
            // Somebody has to take the pictures, otherwise there are soon no new ones.
            pc.awaitVideo()
            engine.state.value.run { streaming && cameraActive && measuredFps > 5 }
        }

        pc.send(Message.Stop)
        assertFalse(pc.answer().streaming)
        await("camera is off") { !it.cameraActive && !it.streaming }
        // At the end, because decoding can take many seconds here, and nobody takes pictures from the phone meanwhile.
        val (times, _) = VideoDecoder(PictureSize(640, 360)).use { it.decode(frames) }
        assertEquals(frames.map { it.captureTime }, times)
    }

    @Test
    fun changesWorkWhileStreaming() {
        val pc = connect()
        pc.await<Message.Settings>()
        pc.send(Message.Start)
        pc.awaitVideo()
        val cameras = engine.state.value.cameras
        for (camera in cameras + cameras) for ((width, height) in listOf(1280 to 720, 640 to 360)) {
            onMain { engine.change(SettingsChange(camera = camera.id, width = width, height = height, fps = 30)) }
            assertEquals(camera.id, pc.await<Message.Settings> { it.settings.width == width }.settings.camera)
            var frame = pc.awaitVideo()
            while (frame.width != width) frame = pc.awaitVideo()
            assertTrue("a new size starts with a key frame", frame.keyFrame)
            repeat(10) { pc.awaitVideo() }
        }
        assertNull(engine.state.value.problem)
    }

    @Test
    fun soundOnlyFlowsWhileItIsAllowedAndWanted() {
        val pc = connect()
        assertEquals(MicrophoneState.OFF, pc.await<Message.Status>().microphone)
        pc.send(Message.Start)
        pc.send(Message.StartAudio)
        await("the wish of the PC") { it.soundWanted }
        assertEquals(MicrophoneState.OFF, engine.state.value.microphone)

        repeat(3) {
            onMain { engine.setMicrophoneAllowed(true) }
            pc.await<Message.Status> { it.microphone == MicrophoneState.ON }
            var next = 0L
            repeat(100) {
                val sound = pc.awaitAudio()
                assertTrue("position ${sound.position} after $next", sound.position >= next)
                assertEquals(Tone.samples(sound.position, sound.samples.size), sound.samples.toList())
                val age = SystemClock.elapsedRealtimeNanos() / 1000 - sound.captureTime
                assertTrue("$age microseconds old", age in 20_000..2_000_000)
                next = sound.position + sound.samples.size
            }
            assertTrue(engine.microphoneLevel > 0)
            assertTrue(engine.state.value.microphoneAllowed)

            onMain { engine.setMicrophoneAllowed(false) }
            pc.await<Message.Status> { it.microphone == MicrophoneState.OFF }
            assertSilence(pc)
            assertEquals(0f, engine.microphoneLevel)
        }

        onMain { engine.setMicrophoneAllowed(true) }
        pc.awaitAudio()
        pc.send(Message.StopAudio)
        pc.await<Message.Status> { it.microphone == MicrophoneState.READY }
        assertSilence(pc)
        assertFalse(engine.state.value.soundWanted)
    }

    /** The picture goes on, but there is not a single piece of sound any more. */
    private fun assertSilence(pc: TestPc) {
        val end = SystemClock.elapsedRealtime() + 500
        while (SystemClock.elapsedRealtime() < end) {
            val packet = pc.read()!!
            assertTrue("sound after switching off", packet.type != Packet.AUDIO)
            if (packet.type == Packet.CONTROL) pc.answerPing(Message.parse(packet.payload))
        }
    }

    private fun shell(command: String) = instrumentation.uiAutomation.executeShellCommand(command).close()

    @Test
    fun aBlockedCameraIsReportedAndContinuesByItself() {
        assumeTrue(Build.VERSION.SDK_INT >= 31)
        val privacy = instrumentation.targetContext.getSystemService(SensorPrivacyManager::class.java)
        assumeTrue(privacy.supportsSensorToggle(SensorPrivacyManager.Sensors.CAMERA))
        val pc = connect()
        pc.send(Message.Start)
        pc.awaitVideo()
        try {
            shell("cmd sensor_privacy enable 0 camera")
            val blocked = pc.await<Message.Status> { it.problem != null }
            assertEquals(StreamProblem.CAMERA_DISABLED, blocked.problem)
            assertFalse(blocked.streaming)
        } finally {
            shell("cmd sensor_privacy disable 0 camera")
        }
        assertTrue(pc.await<Message.Status> { it.problem == null }.streaming)
        pc.awaitVideo()
    }

    @Test
    fun aHotPhoneDoesLessAndThenPauses() {
        assumeTrue(Build.VERSION.SDK_INT >= 29)
        val pc = connect()
        pc.send(Message.Start)
        pc.awaitVideo()
        try {
            shell("cmd thermalservice override-status $SEVERE")
            assertEquals(15, pc.await<Message.Status> { it.thermal == Thermal.HOT }.fps)
            pc.awaitVideo()
            shell("cmd thermalservice override-status $CRITICAL")
            assertFalse(pc.await<Message.Status> { it.problem == StreamProblem.TOO_HOT }.streaming)
            await("camera is off") { !it.cameraActive }
        } finally {
            shell("cmd thermalservice reset")
        }
        assertEquals(30, pc.await<Message.Status> { it.problem == null && it.thermal == Thermal.NORMAL }.fps)
        pc.awaitVideo()
    }

    @Test
    fun aFloodOfRequestsOnlyEndsTheSession() {
        val flooding = connect()
        val request = Packet.control(Message.ChangeSettings(JsonObject(mapOf("zoom" to JsonPrimitive("x".repeat(20_000))))))
        try {
            repeat(5000) { flooding.send(request) }
            throw AssertionError("Nobody stops the flood")
        } catch (_: IOException) {
            // The phone has closed the connection.
        }
        await("the session has ended") { it.pc == null }
        connect().await<Message.Capabilities>()
        assertTrue(engine.state.value.on)
    }

    @Test
    fun thePreviewEndsWithTheApp() {
        PictureCatcher(PictureSize(320, 180)).use { preview ->
            onMain { engine.attachPreview(preview.surface, 320, 180) }
            preview.next()
            onMain { engine.setAppVisible(false) }
            await("camera is off, although the surface is still there") { !it.cameraActive }
            onMain { engine.setAppVisible(true) }
            await("camera is on again") { it.cameraActive }
            onMain { engine.detachPreview(preview.surface) }
        }
    }

    @Test
    fun thePreviewWorksWithoutAPc() {
        PictureCatcher(PictureSize(320, 180)).use { preview ->
            onMain { engine.attachPreview(preview.surface, 320, 180) }
            repeat(5) { preview.next() }
            assertTrue(engine.state.value.cameraActive)
            onMain { engine.detachPreview(preview.surface) }
            await("camera is off") { !it.cameraActive }
        }
    }

    @Test
    fun switchingOffEndsEverything() {
        val pc = connect()
        pc.send(Message.Start)
        pc.awaitVideo()
        onMain { engine.switchOff() }
        assertEquals(ByeReason.OFF, pc.await<Message.Bye>().reason)
        await("everything is off") { !it.on && !it.cameraActive && !it.streaming && it.pc == null && it.port == null }
        try {
            TestPc(47653, identity).close()
            throw AssertionError("The phone still listens")
        } catch (_: IOException) {
            // Nobody is there any more.
        }
    }

    @Test
    fun manyStartsAndStopsLeaveNothingBehind() {
        val pc = connect()
        fun once() {
            pc.send(Message.Start)
            pc.awaitVideo()
            pc.send(Message.Stop)
            await("camera is off") { !it.cameraActive }
        }
        repeat(3) { once() }
        fun openFiles() = File("/proc/self/fd").list()!!.size
        // The system keeps a pool of its own for calls from other processes.
        fun threads() = Thread.getAllStackTraces().keys.map { it.name }.filterNot { it.startsWith("binder", ignoreCase = true) }.sorted()
        val files = openFiles()
        val threads = threads()
        repeat(15) { once() }
        waitUntil("open files go back from ${openFiles()} to about $files") { openFiles() <= files + 5 }
        waitUntil("threads go back from ${threads()} to about $threads") { threads().size <= threads.size + 2 }
    }

    private companion object {
        /** From PowerManager.THERMAL_STATUS_... */
        const val SEVERE = 3
        const val CRITICAL = 4
    }
}
