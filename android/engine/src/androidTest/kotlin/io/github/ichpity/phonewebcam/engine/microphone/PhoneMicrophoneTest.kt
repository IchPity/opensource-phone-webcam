package io.github.ichpity.phonewebcam.engine.microphone

import android.hardware.SensorPrivacyManager
import android.hardware.SensorPrivacyManager.Sensors
import android.os.Build
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import io.github.ichpity.phonewebcam.engine.picture.waitUntil
import io.github.ichpity.phonewebcam.protocol.Facing
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Test
import org.junit.runner.RunWith
import java.io.File

/** Only looks at how much sound comes and when, never at what is in it. */
@RunWith(AndroidJUnit4::class)
class PhoneMicrophoneTest {
    private val instrumentation = InstrumentationRegistry.getInstrumentation()
    private val samples = ShortArray(960)

    @Test
    fun soundComesInTimeAndKnowsWhenItWasRecorded() {
        val timeline = SoundTimeline()
        val places = PhoneMicrophone().use { microphone ->
            List(100) {
                if (it == 50) microphone.turnTo(Facing.FRONT)
                microphone.read(samples)
                val now = SystemClock.elapsedRealtimeNanos()
                timeline.place(samples.size, microphone.stamp(), now)?.also { place ->
                    val age = (now - place.timeNs) / 1_000_000
                    assertTrue("block $it is $age ms old", age in 15..2000)
                }
            }.filterNotNull()
        }
        assertTrue("${places.size} blocks", places.size > 90)
        for ((a, b) in places.zipWithNext()) assertTrue("$a, $b", b.position >= a.position + 960 && b.timeNs > a.timeNs)
    }

    @Test
    fun itCanBeOpenedAgainAndAgain() {
        fun once() = PhoneMicrophone().use { it.read(samples) }
        fun openFiles() = File("/proc/self/fd").list()!!.size
        repeat(3) { once() }
        val files = openFiles()
        repeat(20) { once() }
        waitUntil("open files go back from ${openFiles()} to about $files") { openFiles() <= files + 5 }
    }

    @Test
    fun itNoticesWhenTheUserBlocksTheMicrophone() {
        assumeTrue(Build.VERSION.SDK_INT >= 31)
        val privacy = instrumentation.targetContext.getSystemService(SensorPrivacyManager::class.java)
        assumeTrue(privacy.supportsSensorToggle(Sensors.MICROPHONE))
        fun block(isBlocked: Boolean) {
            val command = "cmd sensor_privacy ${if (isBlocked) "enable" else "disable"} 0 microphone"
            instrumentation.uiAutomation.executeShellCommand(command).close()
        }
        PhoneMicrophone().use { microphone ->
            fun awaitSilenced(isSilenced: Boolean) = waitUntil("silenced: $isSilenced") {
                microphone.read(samples)
                microphone.isSilenced == isSilenced
            }
            try {
                awaitSilenced(false)
                block(true)
                awaitSilenced(true)
            } finally {
                block(false)
            }
            awaitSilenced(false)
        }
    }
}
