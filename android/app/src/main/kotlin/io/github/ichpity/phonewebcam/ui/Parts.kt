package io.github.ichpity.phonewebcam.ui

import android.view.Window
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.annotation.DrawableRes
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.ReadOnlyComposable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.luminance
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.offset
import androidx.core.view.WindowCompat
import io.github.ichpity.phonewebcam.R

/** An icon next to words that already say the same, so it stays silent in TalkBack. */
@Composable
fun PlainIcon(@DrawableRes id: Int, modifier: Modifier = Modifier) {
    Icon(painterResource(id), contentDescription = null, modifier)
}

/** Icon and words inside a button. With a very large font, the words need the room of the icon. */
@Composable
fun ButtonLabel(@DrawableRes icon: Int, text: String) {
    if (!veryLargeFont()) {
        PlainIcon(icon, Modifier.size(20.dp))
        Spacer(Modifier.width(8.dp))
    }
    Text(text, textAlign = TextAlign.Center)
}

@Composable
@ReadOnlyComposable
fun veryLargeFont(): Boolean = LocalDensity.current.fontScale >= 1.5f

/**
 * Words with a button beside them. If that leaves too little room for the words, because of a small screen or a large
 * font, the button moves below them.
 */
@Composable
fun WordsWithButton(words: @Composable () -> Unit, button: @Composable () -> Unit, modifier: Modifier = Modifier) {
    val comfortable = 130.dp * LocalDensity.current.fontScale
    Layout(listOf(words, button), modifier) { (words, button), constraints ->
        val gap = 12.dp.roundToPx()
        val below = 6.dp.roundToPx()
        val width = constraints.maxWidth
        val buttonPart = button.first().measure(Constraints(maxWidth = width))
        val beside = width - gap - buttonPart.width
        val needed = maxOf(words.first().minIntrinsicWidth(Constraints.Infinity), comfortable.roundToPx())
        if (beside >= minOf(needed, words.first().maxIntrinsicWidth(Constraints.Infinity))) {
            val wordsPart = words.first().measure(Constraints(maxWidth = beside, maxHeight = constraints.maxHeight))
            val height = maxOf(wordsPart.height, buttonPart.height)
            layout(width, height) {
                wordsPart.placeRelative(0, (height - wordsPart.height) / 2)
                buttonPart.placeRelative(width - buttonPart.width, (height - buttonPart.height) / 2)
            }
        } else {
            val forWords = Constraints(maxWidth = width, maxHeight = constraints.maxHeight)
            val wordsPart = words.first().measure(forWords.offset(vertical = -(buttonPart.height + below)))
            layout(width, wordsPart.height + below + buttonPart.height) {
                wordsPart.placeRelative(0, 0)
                buttonPart.placeRelative(0, wordsPart.height + below)
            }
        }
    }
}

/** A group of controls with a title. */
@Composable
fun Section(title: String, modifier: Modifier = Modifier, content: @Composable ColumnScope.() -> Unit) {
    Column(modifier.fillMaxWidth(), Arrangement.spacedBy(12.dp)) {
        Text(title, Modifier.semantics { heading() }, style = MaterialTheme.typography.titleMedium)
        content()
    }
}

@Composable
fun Explanation(text: String, modifier: Modifier = Modifier) {
    Text(
        text,
        modifier,
        color = MaterialTheme.colorScheme.onSurfaceVariant,
        style = MaterialTheme.typography.bodyMedium,
    )
}

/**
 * One of several choices. Color, a thicker border and a check mark show which one is selected.
 *
 * @param description what TalkBack says instead of the texts inside, null if they are clear on their own
 */
@Composable
fun OptionBox(
    selected: Boolean,
    onSelect: () -> Unit,
    modifier: Modifier = Modifier,
    description: String? = null,
    content: @Composable BoxScope.() -> Unit,
) {
    val colors = MaterialTheme.colorScheme
    val shape = MaterialTheme.shapes.medium
    Box(
        modifier
            .clip(shape)
            .background(if (selected) colors.primaryContainer else colors.surface)
            .border(if (selected) 2.dp else 1.dp, if (selected) colors.primary else colors.outlineVariant, shape)
            .selectable(selected, role = Role.RadioButton, onClick = onSelect)
            .semantics(mergeDescendants = true) { if (description != null) contentDescription = description }
            .heightIn(min = 48.dp),
        contentAlignment = Alignment.Center,
    ) {
        val contentColor = if (selected) colors.onPrimaryContainer else colors.onSurface
        CompositionLocalProvider(LocalContentColor provides contentColor) { content() }
    }
}

/** The check mark of a selected [OptionBox] that shows a drawing. */
@Composable
fun BoxScope.SelectedMark() {
    Box(
        Modifier
            .align(Alignment.TopEnd)
            .padding(6.dp)
            .background(MaterialTheme.colorScheme.primary, CircleShape)
            .padding(3.dp),
    ) {
        Icon(painterResource(R.drawable.ic_check), null, Modifier.size(12.dp), MaterialTheme.colorScheme.onPrimary)
    }
}

/** Several short words to choose from. */
@Composable
fun <T> Choices(
    options: List<T>,
    selected: T?,
    onSelect: (T) -> Unit,
    modifier: Modifier = Modifier,
    minOptionWidth: Dp = 72.dp,
    label: @Composable (T) -> String,
) {
    OptionGrid(minOptionWidth, modifier) {
        for (option in options) {
            val isSelected = option == selected
            OptionBox(isSelected, { onSelect(option) }) {
                Row(
                    Modifier.padding(horizontal = 10.dp, vertical = 8.dp),
                    Arrangement.spacedBy(6.dp),
                    Alignment.CenterVertically,
                ) {
                    if (isSelected) PlainIcon(R.drawable.ic_check, Modifier.size(18.dp))
                    Text(label(option), textAlign = TextAlign.Center, style = MaterialTheme.typography.labelLarge)
                }
            }
        }
    }
}

/** An [EqualGrid] of which one option is selected. */
@Composable
fun OptionGrid(minOptionWidth: Dp, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    EqualGrid(minOptionWidth, modifier.selectableGroup(), content)
}

/**
 * Elements of the same size, side by side. If they become too narrow, because of a small screen or a large font,
 * they move to two columns or below each other.
 */
@Composable
fun EqualGrid(minElementWidth: Dp, modifier: Modifier = Modifier, content: @Composable () -> Unit) {
    val minWidth = minElementWidth * LocalDensity.current.fontScale.coerceAtLeast(1f)
    Layout(content, modifier.fillMaxWidth()) { measurables, constraints ->
        val gap = 8.dp.roundToPx()
        val fitting = ((constraints.maxWidth + gap) / (minWidth.roundToPx() + gap)).coerceAtLeast(1)
        val count = measurables.size
        if (count == 0) return@Layout layout(constraints.maxWidth, 0) {}
        // Only full rows, a single element in the last row would look lost.
        val columns = (minOf(count, fitting) downTo 1).first { count % it == 0 }
        val width = (constraints.maxWidth - gap * (columns - 1)) / columns
        val rows = measurables.chunked(columns).map { row ->
            val height = row.maxOf { it.maxIntrinsicHeight(width) }
            row.map { it.measure(Constraints.fixed(width, height)) }
        }
        layout(constraints.maxWidth, rows.sumOf { it.first().height } + gap * (rows.size - 1)) {
            var y = 0
            for (row in rows) {
                row.forEachIndexed { column, element -> element.placeRelative(column * (width + gap), y) }
                y += row.first().height + gap
            }
        }
    }
}

/** A setting that is on or off. The whole row can be tapped. */
@Composable
fun SwitchRow(
    title: String,
    text: String?,
    checked: Boolean,
    onChange: (Boolean) -> Unit,
    modifier: Modifier = Modifier,
) {
    Row(
        modifier
            .fillMaxWidth()
            .toggleable(checked, role = Role.Switch, onValueChange = onChange)
            .heightIn(min = 56.dp)
            .padding(vertical = 4.dp),
        Arrangement.spacedBy(16.dp),
        Alignment.CenterVertically,
    ) {
        Column(Modifier.weight(1f)) {
            Text(title, style = MaterialTheme.typography.titleMedium)
            if (text != null) Explanation(text)
        }
        Switch(checked, onCheckedChange = null)
    }
}

/** A slider with its name, its value in words, and a way back to the normal value. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun ValueSlider(
    title: String,
    valueText: String,
    value: Float,
    range: ClosedFloatingPointRange<Float>,
    onChange: (Float) -> Unit,
    onReset: (() -> Unit)?,
    modifier: Modifier = Modifier,
    steps: Int = 0,
) {
    Column(modifier.fillMaxWidth()) {
        ValueHeader(title, valueText, onReset)
        val touches = remember { MutableInteractionSource() }
        Slider(
            value,
            onChange,
            Modifier.semantics {
                contentDescription = title
                stateDescription = valueText
            },
            interactionSource = touches,
            steps = steps,
            // The usual one is 44 dp high, which is a little too small for a finger.
            thumb = { SliderDefaults.Thumb(touches, thumbSize = DpSize(4.dp, 48.dp)) },
            valueRange = range,
        )
    }
}

@Composable
fun ValueHeader(title: String, valueText: String, onReset: (() -> Unit)?) {
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
        Text(title, Modifier.weight(1f).semantics { heading() }, style = MaterialTheme.typography.titleMedium)
        if (onReset != null) {
            TextButton(onReset, Modifier.offset(x = 4.dp)) { Text(stringResource(R.string.reset)) }
        }
        Text(valueText, style = MaterialTheme.typography.titleMedium.copy(fontFeatureSettings = "tnum"))
    }
}

/**
 * The app draws a dark color behind the status bar almost everywhere, so its icons are light. This makes them dark for
 * a screen that starts with the plain background, unless that is dark as well.
 */
@Composable
fun StatusBarOnBackground(window: Window) {
    val light = MaterialTheme.colorScheme.background.luminance() > 0.5f
    DisposableEffect(window, light) {
        val bars = WindowCompat.getInsetsController(window, window.decorView)
        bars.isAppearanceLightStatusBars = light
        onDispose { bars.isAppearanceLightStatusBars = false }
    }
}

/** Lines longer than this are hard to read on a tablet. */
val READABLE_WIDTH = 640.dp

/** A page of its own with a title and a way back. */
@Composable
fun SubScreen(title: String, onBack: () -> Unit, content: @Composable ColumnScope.() -> Unit) {
    BackHandler(onBack = onBack)
    StatusBarOnBackground(checkNotNull(LocalActivity.current).window)
    Box(
        Modifier
            .fillMaxSize()
            .background(MaterialTheme.colorScheme.background)
            .verticalScroll(rememberScrollState())
            .windowInsetsPadding(WindowInsets.safeDrawing),
        Alignment.TopCenter,
    ) {
        Column(Modifier.widthIn(max = READABLE_WIDTH).padding(horizontal = 16.dp, vertical = 8.dp)) {
            IconButton(onBack, Modifier.offset(x = (-12).dp)) {
                Icon(painterResource(R.drawable.ic_back), stringResource(R.string.back))
            }
            Text(
                title,
                Modifier.padding(top = 8.dp, bottom = 20.dp).semantics { heading() },
                style = MaterialTheme.typography.headlineMedium,
            )
            Column(verticalArrangement = Arrangement.spacedBy(24.dp), content = content)
        }
    }
}
