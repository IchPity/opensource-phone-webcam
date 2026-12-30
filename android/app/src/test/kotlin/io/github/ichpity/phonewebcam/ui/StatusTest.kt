package io.github.ichpity.phonewebcam.ui

import io.github.ichpity.phonewebcam.engine.ServerProblem
import io.github.ichpity.phonewebcam.fake.DemoStates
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
    fun onlyAStreamCountsAsLive() {
        for ((name, state) in DemoStates.all) {
            assertEquals(name, state.streaming, statusOf(state).tone == Tone.LIVE)
        }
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
