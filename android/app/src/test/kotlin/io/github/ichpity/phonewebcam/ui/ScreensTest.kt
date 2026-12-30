package io.github.ichpity.phonewebcam.ui

import android.Manifest
import android.app.Application
import android.graphics.Bitmap
import android.graphics.Canvas
import android.hardware.display.DisplayManager
import android.view.Display
import android.view.View
import androidx.activity.ComponentActivity
import androidx.annotation.StringRes
import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.hasClickAction
import androidx.compose.ui.test.hasContentDescription
import androidx.compose.ui.test.hasScrollAction
import androidx.compose.ui.test.hasScrollToNodeAction
import androidx.compose.ui.test.hasText
import androidx.compose.ui.test.junit4.v2.createEmptyComposeRule
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performScrollTo
import androidx.compose.ui.test.performScrollToNode
import androidx.core.graphics.createBitmap
import androidx.test.core.app.ActivityScenario
import androidx.test.core.app.ApplicationProvider
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.fake.DemoStates
import io.github.ichpity.phonewebcam.fake.FakeWebcamEngine
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.angle
import io.github.ichpity.phonewebcam.showApp
import org.junit.Assert.assertEquals
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.ParameterizedRobolectricTestRunner
import org.robolectric.RuntimeEnvironment
import org.robolectric.Shadows.shadowOf
import org.robolectric.shadows.ShadowDialog
import java.io.File

/**
 * Looks at every screen the way a picky person would: no text is cut off or broken in the middle of a word, everything
 * that can be tapped is large enough and has a name for TalkBack. The pictures are in `build/reports/screens`.
 */
@RunWith(ParameterizedRobolectricTestRunner::class)
class ScreensTest(private val device: String, private val qualifiers: String, private val fontScale: Float) {
    @get:Rule
    val compose = createEmptyComposeRule()

    private val app: Application = ApplicationProvider.getApplicationContext()
    private val display = app.getSystemService(DisplayManager::class.java).getDisplay(Display.DEFAULT_DISPLAY)
    private val pictures = File("build/reports/screens/$device")
    private val findings = sortedSetOf<String>()
    private lateinit var window: View

    @Before
    fun setUp() {
        RuntimeEnvironment.setQualifiers(qualifiers)
        RuntimeEnvironment.setFontScale(fontScale)
        shadowOf(app).grantPermissions(
            Manifest.permission.CAMERA,
            Manifest.permission.RECORD_AUDIO,
            Manifest.permission.POST_NOTIFICATIONS,
            Manifest.permission.HIDE_OVERLAY_WINDOWS,
        )
    }

    @Test
    fun everythingCanBeReadAndTapped() {
        screen("welcome", DemoStates.off, firstStart = true)
        screen("off", DemoStates.off)
        for ((name, state) in DemoStates.all) if (state.on && state.pairing == null) screen(name, state)
        screen("camera", DemoStates.live) { tap(R.string.page_camera) }
        screen("flat", DemoStates.live.copy(position = Position.FLAT, angle = null)) { waitForHint() }
        screen("choose_side", DemoStates.live.copy(position = Position.FLAT, angle = null)) {
            waitForHint()
            tap(R.string.hint_choose_side)
        }
        screen("leaning", DemoStates.live.copy(angle = 15.0)) { waitForHint() }
        screen("usb_steps", DemoStates.ready) { tap(R.string.usb_show_steps) }
        screen("about", DemoStates.off) { tap(R.string.about) }
        screen("remove_pc", DemoStates.live) {
            tap(R.string.page_pc)
            tap(app.getString(R.string.paired_remove_named, DemoStates.PC))
        }
        screen("pairing", DemoStates.pairing)
        screen("dimmed", DemoStates.live) { tap(R.string.dim_screen) }
        // Upside down, or on its other side.
        shadowOf(display).setRotation((display.rotation + 2) % 4)
        screen("turned_around", DemoStates.live)
        screen("turned_around_leaning", DemoStates.live.copy(angle = 345.0)) { waitForHint() }
        assertEquals("", findings.joinToString("\n"))
    }

    private fun screen(name: String, state: EngineState, firstStart: Boolean = false, action: () -> Unit = {}) {
        ActivityScenario.launch(ComponentActivity::class.java).use { scenario ->
            scenario.onActivity { activity ->
                activity.showApp(FakeWebcamEngine(state.heldLikeTheScreen()), Memory(activity).apply { welcomed = !firstStart })
                window = activity.window.decorView
            }
            compose.waitForIdle()
            action()
            compose.waitForIdle()
            save(name)
            checkEverything(name)
        }
        ShadowDialog.reset()
    }

    /** The phone lies in the way in which its screen can be read. The [DemoStates] are all upright. */
    private fun EngineState.heldLikeTheScreen(): EngineState {
        val measured = angle ?: return this
        val upright = (4 - display.rotation) % 4 * 90.0
        val held = Position.entries.first { it.angle == upright }
        return copy(position = held, angle = (measured + upright) % 360)
    }

    /** Checks what is on the screen, scrolls on, and checks again until the end. */
    private fun checkEverything(screen: String) {
        while (true) {
            compose.readabilityProblems().forEach { findings += "$device, $screen: $it" }
            val list = compose.onAllNodes(hasScrollAction()).fetchSemanticsNodes().lastOrNull() ?: return
            val position = list.config.getOrNull(SemanticsProperties.VerticalScrollAxisRange) ?: return
            val before = position.value()
            compose.runOnUiThread {
                list.config[SemanticsActions.ScrollBy].action!!(0f, list.boundsInRoot.height * 0.7f)
            }
            compose.waitForIdle()
            if (position.value() == before) return
        }
    }

    private fun save(name: String) {
        val view = ShadowDialog.getLatestDialog()?.takeIf { it.isShowing }?.window?.decorView ?: window
        val picture = createBitmap(view.width, view.height)
        view.draw(Canvas(picture))
        pictures.mkdirs()
        File(pictures, "$name.png").outputStream().use { picture.compress(Bitmap.CompressFormat.PNG, 100, it) }
    }

    private fun waitForHint() = compose.mainClock.advanceTimeBy(HINT_DELAY_MILLIS + 500)

    private fun tap(@StringRes text: Int) = tap(app.getString(text))

    private fun tap(text: String) {
        val element = (hasText(text) or hasContentDescription(text)) and hasClickAction()
        val node = compose.onNode(element)
        if (compose.onAllNodes(element).fetchSemanticsNodes().isEmpty()) {
            // On a small screen with a large font it may be further down.
            compose.onNode(hasScrollToNodeAction()).performScrollToNode(element)
        }
        runCatching { node.performScrollTo() }
        node.performClick()
        compose.waitForIdle()
    }

    companion object {
        @JvmStatic
        @ParameterizedRobolectricTestRunner.Parameters(name = "{0}")
        fun devices() = listOf(
            arrayOf<Any>("phone", "en-w411dp-h891dp-mdpi", 1f),
            arrayOf<Any>("phone-de-night", "de-w411dp-h891dp-night-mdpi", 1f),
            arrayOf<Any>("sideways-de", "de-w891dp-h411dp-land-mdpi", 1f),
            arrayOf<Any>("small-largest-font", "en-w320dp-h569dp-mdpi", 2f),
            arrayOf<Any>("small-largest-font-de", "de-w320dp-h569dp-mdpi", 2f),
            arrayOf<Any>("small-sideways-largest-font-de", "de-w569dp-h320dp-land-mdpi", 2f),
            arrayOf<Any>("split-screen-de", "de-w411dp-h400dp-mdpi", 1f),
            arrayOf<Any>("tablet-de", "de-sw800dp-w1280dp-h800dp-land-mdpi", 1f),
        )
    }
}
