package io.github.ichpity.phonewebcam.engine.camera

import io.github.ichpity.phonewebcam.engine.video.VideoFormat
import io.github.ichpity.phonewebcam.protocol.CameraKind
import io.github.ichpity.phonewebcam.protocol.ExposureRange
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.ZoomRange
import io.github.ichpity.phonewebcam.protocol.fillScale
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

class CameraCatalogTest {
    private val ms = 1_000_000L

    private fun lens(
        id: String,
        facing: Facing = Facing.BACK,
        focalLength: Double = 26.0,
        physicalId: String? = null,
        zoom: ZoomRange = ZoomRange(1.0, 8.0),
        sizes: Map<PictureSize, Long> = usualSizes,
        fpsRanges: List<IntRange> = listOf(15..15, 15..30, 24..24, 30..30, 60..60),
    ) = Lens(
        id, physicalId, facing, sensorOrientation = 90, usesBootTime = true, sensor = PictureSize(4000, 3000), focalLength,
        zoom, ExposureRange(-2.0, 2.0, 0.5), torch = true, sizes, fpsRanges,
    )

    private val usualSizes = listOf(
        4000 to 3000, 3840 to 2160, 2560 to 1920, 2560 to 1440, 1920 to 1440, 1920 to 1080, 1440 to 1080, 1280 to 960, 1280 to 720, 640 to 480, 640 to 360,
    ).associate { (width, height) -> PictureSize(width, height) to if (width > 1920) 33 * ms else 16 * ms }

    private val format = VideoFormat(PictureSize(1280, 720), 30)

    @Test
    fun `nothing has to be enlarged, no matter how the phone is held`() {
        val camera = catalog(listOf(lens("0"))) { true }.single()
        for ((output, size) in mapOf(
            PictureSize(640, 360) to PictureSize(1280, 960),
            PictureSize(1280, 720) to PictureSize(1920, 1440),
            PictureSize(1920, 1080) to PictureSize(2560, 1920),
        )) {
            assertEquals(size, camera.capture(VideoFormat(output, 30))!!.size)
            for (rotation in listOf(0.0, 90.0)) assertTrue(fillScale(size, output, rotation) <= 1)
        }
    }

    @Test
    fun `the whole height of the sensor counts more than a few pixels`() {
        val lens = lens("0")
        val sizes = listOf(PictureSize(2560, 1440), PictureSize(1920, 1440), PictureSize(1440, 1440))
        assertEquals(PictureSize(1920, 1440), lens.captureSize(sizes, PictureSize(1280, 720)))
    }

    @Test
    fun `without a large enough size the picture is enlarged as little as possible`() {
        val sizes = listOf(PictureSize(640, 480), PictureSize(1280, 720), PictureSize(1280, 960), PictureSize(1600, 720))
        assertEquals(PictureSize(1280, 960), lens("0").captureSize(sizes, PictureSize(1920, 1080)))
        assertNull(lens("0").captureSize(emptyList(), PictureSize(1920, 1080)))
    }

    @Test
    fun `only frame rates that are really reached are offered`() {
        val slow = lens("0", sizes = mapOf(PictureSize(1920, 1440) to 41 * ms), fpsRanges = listOf(7..24, 24..24, 30..30, 15..30, 60..60))
        assertEquals(listOf(24), catalog(listOf(slow)) { true }.single().info.modes.first().fps)

        val noFixedRate = lens("0", fpsRanges = listOf(7..30, 15..30, 15..24))
        val camera = catalog(listOf(noFixedRate)) { true }.single()
        assertEquals(15..30, camera.capture(format)!!.fps)
        assertEquals(listOf(24, 30), camera.info.modes.first().fps)
    }

    @Test
    fun `the encoder has a say as well`() {
        val camera = catalog(listOf(lens("0"))) { it.size.width <= 1280 && it.fps <= 30 }.single()
        assertEquals(listOf(640 to 360, 1280 to 720), camera.info.modes.map { it.width to it.height })
        assertTrue(camera.info.modes.all { it.fps == listOf(24, 30) })
        assertNull(camera.capture(VideoFormat(PictureSize(1920, 1080), 30)))
        assertTrue(catalog(listOf(lens("0"))) { false }.isEmpty())
    }

    @Test
    fun `cameras are sorted by use and named by what they see`() {
        val cameras = catalog(
            listOf(
                lens("0"), lens("1", Facing.FRONT, 24.0), lens("2", focalLength = 13.0), lens("3", focalLength = 78.0), lens("4", Facing.EXTERNAL, 0.0),
            ),
        ) { true }
        assertEquals(
            listOf("0" to CameraKind.MAIN, "2" to CameraKind.ULTRAWIDE, "3" to CameraKind.TELE, "1" to CameraKind.FRONT, "4" to CameraKind.OTHER),
            cameras.map { it.info.id to it.info.kind },
        )
        assertEquals(26, cameras.first().info.focalLength)
    }

    @Test
    fun `the same lens is listed only once`() {
        val cameras = catalog(
            listOf(lens("0"), lens("5", focalLength = 26.5), lens("1", Facing.FRONT, 26.0), lens("6", Facing.FRONT, 26.0)),
        ) { true }
        assertEquals(listOf("0", "1"), cameras.map { it.info.id })
    }

    @Test
    fun `a single lens of a group is only listed if zooming does not reach it`() {
        fun ids(zoom: ZoomRange) = catalog(
            listOf(
                lens("0", zoom = zoom), lens("0", physicalId = "2", focalLength = 26.0), lens("0", physicalId = "3", focalLength = 13.0),
                lens("0", physicalId = "4", focalLength = 78.0),
            ),
        ) { true }.map { it.info.id }
        assertEquals(listOf("0"), ids(ZoomRange(0.5, 10.0)))
        assertEquals(listOf("0", "3"), ids(ZoomRange(1.0, 10.0)))
    }

    @Test
    fun `a slower rate spares the phone`() {
        assertEquals(30..30, lens("0").slowerFps(30))
        assertEquals(15..15, lens("0").slowerFps(20))
        assertNull(lens("0").slowerFps(10))
    }
}
