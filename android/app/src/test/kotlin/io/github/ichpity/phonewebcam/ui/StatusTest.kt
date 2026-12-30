package io.github.ichpity.phonewebcam.ui

import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.fake.DemoStates
import io.github.ichpity.phonewebcam.protocol.MicrophoneState
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.StreamProblem
import io.github.ichpity.phonewebcam.protocol.Thermal
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertNull
import org.junit.Test

class StatusTest {
    @Test
    fun pictureAndSoundCountAsLive() {
        val live = DemoStates.all.filterValues { statusOf(it).tone == Tone.LIVE }.keys
        val expected = DemoStates.all.filterValues { it.streaming || it.microphone == MicrophoneState.ON }.keys
        assertEquals(expected, live)
        assertEquals(R.string.live_text, statusOf(DemoStates.live).text.id)
        assertEquals(R.string.live_text_with_sound, statusOf(DemoStates.sound).text.id)
        assertEquals(R.string.live_text_only_sound, statusOf(DemoStates.sound.copy(streaming = false)).text.id)
    }

    @Test
    fun theMicrophoneSaysWhatItDoes() {
        fun says(state: MicrophoneState, allowed: Boolean = true, wanted: Boolean = false) =
            microphoneStatusOf(DemoStates.live.copy(microphone = state, soundWanted = wanted), allowed)

        assertEquals(MicrophoneStatus(Words(R.string.microphone_off)), says(MicrophoneState.OFF, allowed = false))
        assertEquals(
            MicrophoneStatus(Words(R.string.microphone_wanted, DemoStates.PC), isNotice = true),
            says(MicrophoneState.OFF, allowed = false, wanted = true),
        )
        assertEquals(MicrophoneStatus(Words(R.string.microphone_ready)), says(MicrophoneState.READY))
        assertEquals(MicrophoneStatus(Words(R.string.microphone_on, DemoStates.PC)), says(MicrophoneState.ON))
        assertEquals(MicrophoneStatus(Words(R.string.microphone_silenced), true), says(MicrophoneState.SILENCED))
        assertEquals(MicrophoneStatus(Words(R.string.microphone_failed), true), says(MicrophoneState.FAILED))
    }

    @Test
    fun aProblemIsMoreImportantThanTheConnection() {
        for (problem in StreamProblem.entries) {
            assertNotEquals(problem.name, Tone.LIVE, statusOf(DemoStates.live.copy(problem = problem)).tone)
        }
    }

    @Test
    fun problemsThatTheAppCanHelpWithHaveAButton() {
        val withoutButton = StreamProblem.entries.filter { statusOf(DemoStates.live.copy(problem = it)).help == null }
        assertEquals(listOf(StreamProblem.CAMERA_IN_USE, StreamProblem.TOO_HOT), withoutButton)
        assertEquals(Help.RESTART, statusOf(DemoStates.ready.copy(serverProblem = ServerProblem.PORTS_TAKEN)).help)
    }

    @Test
    fun theQualityGoesDownStepByStepAsFarAsTheCameraCan() {
        var state = DemoStates.live.copy(problem = StreamProblem.ENCODER_FAILED)
        state = state.copy(settings = state.settings.copy(width = 1920, height = 1080, fps = 60))
        val steps = generateSequence(state) { now ->
            now.lowerQuality?.let {
                assertEquals(Help.LOWER_QUALITY, statusOf(now).help)
                now.copy(settings = now.settings.copy(width = it.width!!, height = it.height!!, fps = it.fps!!))
            }
        }.map { it.settings.run { Triple(width, height, fps) } }.toList()
        assertEquals(listOf(Triple(1920, 1080, 60), Triple(1920, 1080, 30), Triple(1280, 720, 30)), steps)
    }

    @Test
    fun aButtonForLessQualityIsOnlyThereIfItDoesSomething() {
        val lowest = DemoStates.live.run {
            copy(settings = settings.copy(width = 1280, height = 720, fps = 30), problem = StreamProblem.ENCODER_FAILED)
        }
        assertNull(lowest.lowerQuality)
        assertEquals(Help.RESTART, statusOf(lowest).help)
    }

    @Test
    fun withoutTheNetworkPermissionTheCableStillWorks() {
        val state = DemoStates.wifi.copy(serverProblem = ServerProblem.NO_LOCAL_NETWORK_PERMISSION)
        assertEquals(Tone.READY, statusOf(state).tone)
        assertEquals(Help.ALLOW_NETWORK, hintOf(state, notificationsAllowed = true)?.help)
    }

    @Test
    fun aFlatPhoneOffersToChooseTheSide() {
        assertEquals(Help.CHOOSE_SIDE, positionHint(Orientation.AUTO, Position.FLAT))
        assertEquals(Help.CHOOSE_SIDE, positionHint(Orientation.LEVEL, Position.FLAT))
        assertEquals(Help.CHOOSE_SIDE, positionHint(Orientation.AUTO, Position.UNKNOWN))
        assertNull(positionHint(Orientation.LEFT, Position.FLAT))
    }

    @Test
    fun aFixedPositionThatDoesNotMatchIsPointedOut() {
        assertEquals(Help.AUTOMATIC_POSITION, positionHint(Orientation.UP, Position.LEFT))
        assertNull(positionHint(Orientation.LEFT, Position.LEFT))
        assertNull(positionHint(Orientation.AUTO, Position.LEFT))
    }

    @Test
    fun warmthIsOnlyMentionedWhenItChangesThePicture() {
        val warm = DemoStates.live.copy(thermal = Thermal.WARM)
        assertNull(hintOf(warm, notificationsAllowed = true))
        assertEquals(
            Thermal.WARM.name,
            false,
            hintOf(warm.copy(settings = warm.settings.copy(fps = 60)), notificationsAllowed = true) == null,
        )
    }

    @Test
    fun onlyAPictureThatNobodyStraightenedIsCrooked() {
        val leaning = DemoStates.live.copy(position = Position.UP, angle = 348.0)
        assertEquals(12.0, leaning.lean(), 0.001)
        for (orientation in Orientation.entries - Orientation.AUTO) {
            assertEquals(0.0, leaning.copy(settings = leaning.settings.copy(orientation = orientation)).lean(), 0.0)
        }
        assertEquals(0.0, leaning.copy(settings = leaning.settings.copy(tilt = -12.0)).lean(), 0.0)
        assertEquals(0.0, leaning.copy(position = Position.FLAT, angle = null).lean(), 0.0)
    }

    private fun positionHint(orientation: Orientation, position: Position): Help? {
        val state = DemoStates.live
        val changed = state.copy(settings = state.settings.copy(orientation = orientation), position = position)
        return hintOf(changed, notificationsAllowed = true)?.help
    }
}
