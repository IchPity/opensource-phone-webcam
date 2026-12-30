package io.github.ichpity.phonewebcam.ui

import androidx.compose.material3.ColorScheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.test.junit4.v2.createComposeRule
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner

/** The contrast that the guidelines for accessibility (WCAG 2.2, level AA) ask for. */
@RunWith(RobolectricTestRunner::class)
class ThemeTest {
    @get:Rule
    val compose = createComposeRule()

    @Test
    fun theLightColorsAreReadable() = checkColors(dark = false)

    @Test
    fun theDarkColorsAreReadable() = checkColors(dark = true)

    private fun checkColors(dark: Boolean) {
        lateinit var colors: ColorScheme
        lateinit var states: StateColors
        compose.setContent {
            PhoneWebcamTheme(dark) {
                colors = MaterialTheme.colorScheme
                states = MaterialTheme.stateColors
            }
        }
        compose.waitForIdle()

        for (page in listOf(colors.background, colors.surface)) {
            check("text", colors.onSurface, page, TEXT)
            check("explanation", colors.onSurfaceVariant, page, TEXT)
            check("selected page", colors.primary, page, TEXT)
            check("outline", colors.outline, page, SHAPE)
        }
        check("button", colors.onPrimary, colors.primary, TEXT)
        check("selected option", colors.onPrimaryContainer, colors.primaryContainer, TEXT)
        check("bottom button", colors.onSurface, colors.surfaceVariant, TEXT)
        check("quiet button", colors.onSecondaryContainer, colors.secondaryContainer, TEXT)
        for (state in listOf(states.ready, states.live, states.warning, states.error, states.notice)) {
            check("state", state.content, state.background, TEXT)
            check("button of a state", state.content, state.button, TEXT)
        }
    }

    private fun check(name: String, content: Color, background: Color, atLeast: Double) {
        val (dark, light) = listOf(content.luminance(), background.luminance()).sorted()
        val contrast = (light + 0.05) / (dark + 0.05)
        assertTrue("$name has a contrast of only $contrast", contrast >= atLeast)
    }

    private companion object {
        const val TEXT = 4.5
        const val SHAPE = 3.0
    }
}
