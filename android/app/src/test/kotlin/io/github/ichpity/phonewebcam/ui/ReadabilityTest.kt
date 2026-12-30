package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.material3.Button
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.test.junit4.v2.createComposeRule
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner

/** [ScreensTest] is only worth something if [readabilityProblems] finds what is wrong, and nothing else. */
@RunWith(RobolectricTestRunner::class)
class ReadabilityTest {
    @get:Rule
    val compose = createComposeRule()

    @Test
    fun saysNothingAboutGoodElements() {
        compose.setContent {
            Column(Modifier.width(300.dp)) {
                Text("Short")
                Text("A text that is so long that it needs more than one line, which is fine")
                Button({}) { Text("Allow") }
            }
        }
        assertEquals(emptyList<String>(), compose.readabilityProblems())
    }

    @Test
    fun findsATextWithDots() = finds("cut off") {
        Text("Too long for one line", Modifier.width(60.dp), overflow = TextOverflow.Ellipsis, maxLines = 1)
    }

    @Test
    fun findsATextThatIsTooWide() = finds("cut off") {
        Text("Too long for one line", Modifier.width(60.dp), softWrap = false)
    }

    @Test
    fun findsATextThatIsTooHigh() = finds("cut off") {
        Text("Too long for the height of this box", Modifier.width(100.dp).height(20.dp))
    }

    @Test
    fun findsABrokenWord() = finds("in the middle of \"Unbreakable\"") { Text("Unbreakable", Modifier.width(40.dp)) }

    @Test
    fun findsASliderThatIsHardToHit() = finds("only 48.0.dp x 20.0.dp") {
        Box(
            Modifier.size(48.dp, 20.dp).semantics {
                contentDescription = "Zoom"
                progressBarRangeInfo = ProgressBarRangeInfo(0f, 0f..1f)
                setProgress { true }
            },
        )
    }

    @Test
    fun findsAButtonWithoutAName() = finds("without a name") { Box(Modifier.size(48.dp).clickable {}) }

    private fun finds(problem: String, content: @Composable () -> Unit) {
        compose.setContent(content)
        val found = compose.readabilityProblems()
        assertTrue("$found", found.size == 1 && problem in found.single())
    }
}
