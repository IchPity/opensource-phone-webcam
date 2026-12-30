package io.github.ichpity.phonewebcam.ui

import androidx.compose.ui.unit.IntSize
import org.junit.Assert.assertEquals
import org.junit.Test

class PictureTest {
    @Test
    fun noLineIsLeftBesideThePicture() {
        for (pixels in 200..4000) {
            val asWide = widescreenIn(pixels, 9999)
            assertEquals(pixels, asWide.width)
            assertEquals(asWide, widescreenIn(asWide.width, asWide.height))
            val asHigh = widescreenIn(9999, pixels)
            assertEquals(pixels, asHigh.height)
            assertEquals(asHigh, widescreenIn(asHigh.width, asHigh.height))
        }
    }

    @Test
    fun thePictureKeepsItsShapeWhereThereIsMoreRoom() {
        assertEquals(IntSize(1600, 900), widescreenIn(1600, 2000))
        assertEquals(IntSize(1600, 900), widescreenIn(3000, 900))
    }
}
