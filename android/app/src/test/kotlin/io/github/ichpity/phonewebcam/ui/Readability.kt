package io.github.ichpity.phonewebcam.ui

import androidx.compose.ui.semantics.SemanticsActions
import androidx.compose.ui.semantics.SemanticsNode
import androidx.compose.ui.semantics.SemanticsProperties
import androidx.compose.ui.semantics.getOrNull
import androidx.compose.ui.test.isRoot
import androidx.compose.ui.test.junit4.ComposeTestRule
import androidx.compose.ui.text.TextLayoutResult

/** What Android recommends for everything that can be tapped. */
private const val MIN_TOUCH_DP = 48f

/** What a picky person would say about the screen: texts that cannot be read, and buttons that are hard to use. */
fun ComposeTestRule.readabilityProblems(): List<String> =
    onAllNodes(isRoot(), useUnmergedTree = true).fetchSemanticsNodes().flatMap { it.withChildren() }.mapNotNull { it.problem() }

private fun SemanticsNode.withChildren(): List<SemanticsNode> = children.flatMap { it.withChildren() } + this

private fun SemanticsNode.problem(): String? {
    textLayout()?.let { layout ->
        val text = layout.layoutInput.text.text
        if (layout.isCutOff()) return "\"$text\" is cut off"
        layout.brokenWord()?.let { return "\"$text\" is broken in the middle of \"$it\"" }
    }
    if (SemanticsActions.OnClick !in config && SemanticsActions.SetProgress !in config) return null
    val name = withChildren().flatMap { it.names() }.firstOrNull() ?: return "something without a name can be tapped"
    val whole = boundsInRoot.width >= size.width && boundsInRoot.height >= size.height
    val area = with(layoutInfo.density) { touchBoundsInRoot.size.toDpSize() }
    val large = area.width.value >= MIN_TOUCH_DP && area.height.value >= MIN_TOUCH_DP
    // What is only half on the screen gets its turn after scrolling.
    return if (whole && !large) "\"$name\" is only $area large" else null
}

private fun SemanticsNode.names(): List<String> =
    config.getOrNull(SemanticsProperties.ContentDescription).orEmpty() +
        config.getOrNull(SemanticsProperties.Text).orEmpty().map { it.text }

private fun SemanticsNode.textLayout(): TextLayoutResult? {
    val results = mutableListOf<TextLayoutResult>()
    config.getOrNull(SemanticsActions.GetTextLayoutResult)?.action?.invoke(results)
    return results.firstOrNull()
}

/**
 * Not [TextLayoutResult.hasVisualOverflow]: Compose makes this result with the largest width that the text might have
 * had, so every text that needs less would count as too wide.
 */
private fun TextLayoutResult.isCutOff(): Boolean = didOverflowHeight ||
    (0 until lineCount).any { isLineEllipsized(it) || getLineRight(it) - getLineLeft(it) > size.width + 1 }

/** The first word that did not fit on a line. */
private fun TextLayoutResult.brokenWord(): String? {
    val text = layoutInput.text.text
    val inWord = (0 until lineCount - 1).map { getLineEnd(it) }
        .find { text[it - 1].isLetterOrDigit() && text[it].isLetterOrDigit() } ?: return null
    return text.substring(text.lastIndexOfAny(charArrayOf(' ', '\n'), inWord) + 1).takeWhile { !it.isWhitespace() }
}
