package io.github.ichpity.phonewebcam.ui

import android.content.pm.ActivityInfo
import io.github.ichpity.phonewebcam.protocol.Position
import org.junit.Assert.assertEquals
import org.junit.Test

class SideTest {
    @Test
    fun theSideWithTheChargingPortMeansUpright() {
        assertEquals(Position.UP, Side.BOTTOM.toPosition(displayRotation = 0f))
        assertEquals(Position.UP, Side.RIGHT.toPosition(displayRotation = 90f))
        assertEquals(Position.UP, Side.TOP.toPosition(displayRotation = 180f))
        assertEquals(Position.UP, Side.LEFT.toPosition(displayRotation = 270f))
    }

    @Test
    fun theChosenSideBecomesTheLowerOneOfTheScreen() {
        for (rotation in listOf(0f, 90f, 180f, 270f)) {
            for (side in Side.entries) {
                val chosen = side.toPosition(rotation)
                val newRotation = PHONE_ROTATIONS.getValue(chosen.screenOrientation(naturallyWide = false))
                assertEquals("$side at $rotation", chosen, Side.BOTTOM.toPosition(newRotation))
            }
        }
    }

    @Test
    fun aTabletThatIsWideByNatureTurnsTheSameWay() {
        for (position in listOf(Position.UP, Position.RIGHT, Position.DOWN, Position.LEFT)) {
            val rotation = TABLET_ROTATIONS.getValue(position.screenOrientation(naturallyWide = true))
            assertEquals(position, Side.BOTTOM.toPosition(rotation))
        }
    }

    private companion object {
        // What Android makes of these values, see DisplayRotation in its source code.
        val PHONE_ROTATIONS = mapOf(
            ActivityInfo.SCREEN_ORIENTATION_PORTRAIT to 0f,
            ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE to 90f,
            ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT to 180f,
            ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE to 270f,
        )
        val TABLET_ROTATIONS = mapOf(
            ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE to 0f,
            ActivityInfo.SCREEN_ORIENTATION_REVERSE_PORTRAIT to 90f,
            ActivityInfo.SCREEN_ORIENTATION_REVERSE_LANDSCAPE to 180f,
            ActivityInfo.SCREEN_ORIENTATION_PORTRAIT to 270f,
        )
    }
}
