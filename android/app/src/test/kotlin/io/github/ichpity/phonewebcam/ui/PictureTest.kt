package io.github.ichpity.phonewebcam.ui

import androidx.compose.ui.unit.IntSize
import org.junit.Assert.assertEquals
import org.junit.Test

class PictureTest {
    @Test
    fun noLineIsLeftBesideThePicture() {
        // The main screen gives the picture this height, rounded down.
        for (width in 200..4000) {
            val height = width * 9 / 16
            assertEquals(IntSize(width, height), widescreenIn(width, height))
        }
    }

    @Test
    fun thePictureKeepsItsShapeWhereThereIsMoreRoom() {
        assertEquals(IntSize(1600, 900), widescreenIn(1600, 2000))
        assertEquals(IntSize(1600, 900), widescreenIn(3000, 900))
    }
}
