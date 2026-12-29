package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.jsonObject
import org.junit.Assert.assertEquals
import org.junit.Test

class SettingsRulesTest {
    private val back = CameraInfo(
        "0", Facing.BACK, CameraKind.MAIN, 26, ZoomRange(0.6, 8.0), ExposureRange(-2.0, 2.0, 0.5), true,
        listOf(VideoMode(1280, 720, listOf(24, 30, 60)), VideoMode(1920, 1080, listOf(24, 30))),
    )
    private val front = CameraInfo(
        "1", Facing.FRONT, CameraKind.FRONT, 24, ZoomRange(1.0, 4.0), ExposureRange(0.0, 0.0, 0.0), false,
        listOf(VideoMode(640, 360, listOf(30)), VideoMode(1280, 720, listOf(24, 30))),
    )
    private val cameras = listOf(back, front)
    private val settings = StreamSettings()

    private fun change(json: String): AppliedChange {
        val (change, unknown) = readChange(Json.parseToJsonElement(json).jsonObject)
        return settings.apply(change, cameras).let { it.copy(unsupported = unknown + it.unsupported) }
    }

    @Test
    fun `only the named settings change`() {
        assertEquals(
            AppliedChange(settings.copy(orientation = Orientation.LEFT, framing = Framing.BLUR), emptyList()),
            change("""{"orientation":"left","framing":"blur"}"""),
        )
        assertEquals(AppliedChange(settings, emptyList()), change("""{"camera":null,"zoom":null,"future":7}"""))
    }

    @Test
    fun `an unknown word is not applied, the other settings are`() {
        assertEquals(
            AppliedChange(settings.copy(zoom = 2.0, mirror = true), listOf("framing", "orientation", "camera")),
            change("""{"zoom":2,"framing":"stretch","orientation":7,"mirror":true,"camera":"9"}"""),
        )
    }

    @Test
    fun `numbers out of range are moved to the nearest allowed value`() {
        val low = change("""{"zoom":-1e300,"exposure":-9,"tilt":-46,"bitrate":1}""").settings
        assertEquals(listOf(0.6, -2.0, -45.0, 500), listOf(low.zoom, low.exposure, low.tilt, low.bitrate))
        val high = change("""{"zoom":99,"exposure":1e300,"tilt":1000,"bitrate":99999999999}""").settings
        assertEquals(listOf(8.0, 2.0, 45.0, 50_000), listOf(high.zoom, high.exposure, high.tilt, high.bitrate))
        assertEquals(0, change("""{"bitrate":-5}""").settings.bitrate)
        assertEquals(listOf("zoom"), change("""{"zoom":NaN,"tilt":1e999}""").unsupported)
    }

    @Test
    fun `exposure is what the camera can really do`() {
        assertEquals(1.5, change("""{"exposure":1.3}""").settings.exposure, 1e-9)
        assertEquals(0.0, change("""{"camera":"1","exposure":1}""").settings.exposure, 0.0)
    }

    @Test
    fun `only modes of the camera are accepted`() {
        assertEquals(settings.copy(fps = 60), change("""{"fps":60}""").settings)
        assertEquals(settings.copy(width = 1920, height = 1080, fps = 24), change("""{"width":1920,"height":1080,"fps":24}""").settings)
        for (mode in listOf("""{"width":1920,"height":1080,"fps":60}""", """{"width":1920}""", """{"fps":31}""", """{"width":0,"height":0}""")) {
            assertEquals(mode, AppliedChange(settings, listOf("mode")), change(mode))
        }
    }

    @Test
    fun `a new size keeps the closest frame rate`() {
        val fast = settings.copy(fps = 60)
        assertEquals(
            settings.copy(width = 1920, height = 1080, fps = 30),
            fast.apply(SettingsChange(width = 1920, height = 1080), cameras).settings,
        )
    }

    @Test
    fun `a new camera gets the closest mode and starts without zoom`() {
        val old = settings.copy(width = 1920, height = 1080, fps = 30, zoom = 5.0, exposure = 1.0, torch = true, mirror = true)
        assertEquals(
            AppliedChange(settings.copy(camera = "1", mirror = true), emptyList()),
            old.apply(SettingsChange(camera = "1"), cameras),
        )
        assertEquals(
            settings.copy(camera = "1", width = 640, height = 360, zoom = 2.0),
            settings.apply(SettingsChange(camera = "1", width = 640, height = 360, zoom = 2.0), cameras).settings,
        )
    }

    @Test
    fun `torch needs a lamp`() {
        assertEquals(true, change("""{"torch":true}""").settings.torch)
        assertEquals(AppliedChange(settings.copy(camera = "1"), listOf("torch")), change("""{"camera":"1","torch":true}"""))
    }

    @Test
    fun `stored settings are adapted to the cameras of the phone`() {
        val stored = settings.copy(camera = "7", width = 3840, height = 2160, fps = 60, zoom = 20.0)
        assertEquals(settings.copy(width = 1920, height = 1080), stored.fitTo(cameras))
        assertEquals(stored.copy(camera = "0", zoom = 8.0, width = 1920, height = 1080, fps = 30), stored.copy(camera = "0").fitTo(cameras))
        assertEquals(stored, stored.fitTo(emptyList()))
    }
}
