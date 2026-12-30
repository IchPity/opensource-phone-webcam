package io.github.ichpity.phonewebcam.ui

import androidx.annotation.DrawableRes
import androidx.annotation.StringRes
import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.animateContentSize
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.asPaddingValues
import androidx.compose.foundation.layout.consumeWindowInsets
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.FilledTonalIconButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.PrimaryTabRow
import androidx.compose.material3.Surface
import androidx.compose.material3.Tab
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.layout.Layout
import androidx.compose.ui.layout.MultiContentMeasurePolicy
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import kotlinx.coroutines.launch

/** What the area below or beside the picture shows. */
enum class Page(@DrawableRes val icon: Int, @StringRes val title: Int) {
    POSITION(R.drawable.ic_rotation, R.string.page_position),
    CAMERA(R.drawable.ic_camera, R.string.page_camera),
    PC(R.drawable.ic_computer, R.string.page_pc),
}

/**
 * The webcam is on: a colored band with the state, the live picture, and the controls.
 *
 * On an upright phone they are stacked. On a phone that lies on its side the controls move next to the picture, and the
 * buttons into the band.
 */
@Composable
fun MainScreen(
    status: Status,
    hint: Hint?,
    page: Page,
    onPage: (Page) -> Unit,
    onHelp: (Help) -> Unit,
    onDismissHint: () -> Unit,
    onDim: () -> Unit,
    onSwitchOff: () -> Unit,
    picture: @Composable () -> Unit,
    microphone: @Composable () -> Unit,
    pageContent: @Composable () -> Unit,
) {
    BoxWithConstraints(Modifier.fillMaxSize().background(MaterialTheme.colorScheme.background)) {
        val sideBySide = maxWidth > maxHeight && maxWidth >= 560.dp
        val roomForHint = maxHeight >= (if (sideBySide) 360.dp else 640.dp) && !veryLargeFont()
        Layout(
            // The picture keeps its place in the list, so that turning the phone does not start it anew.
            contents = listOf(
                {
                    StatusBand(status, onHelp, compact = sideBySide) { colors ->
                        if (sideBySide) Buttons(onDim, onSwitchOff, colors.button, colors.content, veryLargeFont())
                    }
                },
                picture,
                { Controls(microphone, hint, roomForHint, page, onPage, onHelp, onDismissHint, sideBySide, pageContent) },
                { if (!sideBySide) BottomBar(onDim, onSwitchOff) },
            ),
            modifier = Modifier.fillMaxSize(),
            measurePolicy = if (sideBySide) SideBySide else Stacked,
        )
    }
}

private val Stacked = MultiContentMeasurePolicy { (band, picture, controls, bar), constraints ->
    val width = constraints.maxWidth
    val height = constraints.maxHeight
    val asNeeded = Constraints(minWidth = width, maxWidth = width, maxHeight = height)
    // Long words in the band scroll, so that there is always room for the rest.
    val bandPart = band.first().measure(asNeeded.copy(maxHeight = height / 2))
    val barPart = bar.first().measure(asNeeded)
    val free = (height - bandPart.height - barPart.height).coerceAtLeast(0)
    // On a small screen or with a large font, the picture leaves some room for the controls.
    val pictureHeight = widescreenIn(width, maxOf(free - 200.dp.roundToPx(), 96.dp.roundToPx()).coerceAtMost(free)).height
    val picturePart = picture.first().measure(Constraints.fixed(width, pictureHeight))
    val controlsPart = controls.first().measure(Constraints.fixed(width, free - pictureHeight))
    layout(width, height) {
        bandPart.place(0, 0)
        picturePart.place(0, bandPart.height)
        controlsPart.place(0, bandPart.height + pictureHeight)
        barPart.place(0, height - barPart.height)
    }
}

private val SideBySide = MultiContentMeasurePolicy { (band, picture, controls, _), constraints ->
    val width = constraints.maxWidth
    val height = constraints.maxHeight
    val bandPart = band.first().measure(Constraints(minWidth = width, maxWidth = width, maxHeight = height * 3 / 5))
    val free = (height - bandPart.height).coerceAtLeast(0)
    val controlsWidth = (width * 2 / 5).coerceIn(300.dp.roundToPx(), 440.dp.roundToPx())
    val picturePart = picture.first().measure(Constraints.fixed(width - controlsWidth, free))
    val controlsPart = controls.first().measure(Constraints.fixed(controlsWidth, free))
    layout(width, height) {
        bandPart.place(0, 0)
        picturePart.placeRelative(0, bandPart.height)
        controlsPart.placeRelative(width - controlsWidth, bandPart.height)
    }
}

/** The state in words and as a color that can be recognized from the other end of the desk. */
@Composable
private fun StatusBand(
    status: Status,
    onHelp: (Help) -> Unit,
    compact: Boolean,
    buttons: @Composable RowScope.(ColorPair) -> Unit,
) {
    val state = MaterialTheme.stateColors
    val colors = when (status.tone) {
        Tone.READY -> state.ready
        Tone.LIVE -> state.live
        Tone.WARNING -> state.warning
        Tone.ERROR -> state.error
    }
    val background by animateColorAsState(colors.background, label = "band")
    CompositionLocalProvider(LocalContentColor provides colors.content) {
        Row(
            Modifier
                .fillMaxWidth()
                .background(background)
                .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Top + WindowInsetsSides.Horizontal))
                .padding(horizontal = 16.dp, vertical = if (compact) 8.dp else 14.dp),
            Arrangement.spacedBy(14.dp),
            Alignment.CenterVertically,
        ) {
            val nextToTitle = if (compact) Modifier else Modifier.align(Alignment.Top).padding(top = 3.dp)
            PlainIcon(status.icon, nextToTitle.size(28.dp))
            // The button stays in sight, only the words scroll if there is too little room.
            val words = Modifier
                .verticalScroll(rememberScrollState())
                .semantics(mergeDescendants = true) { liveRegion = LiveRegionMode.Polite }
            if (compact) {
                WordsWithButton(
                    words = {
                        FlowRow(words, Arrangement.spacedBy(14.dp)) {
                            BandTitle(status, Modifier.alignByBaseline(), compact = true)
                            Text(status.text.get(), Modifier.alignByBaseline())
                        }
                    },
                    button = { Box { status.help?.let { BandButton(it, colors, onHelp) } } },
                    Modifier.weight(1f),
                )
            } else {
                Column(Modifier.weight(1f), Arrangement.spacedBy(6.dp)) {
                    Column(Modifier.weight(1f, fill = false).then(words)) {
                        BandTitle(status, compact = false)
                        Text(status.text.get())
                    }
                    status.help?.let { BandButton(it, colors, onHelp) }
                }
            }
            buttons(colors)
        }
    }
}

@Composable
private fun BandTitle(status: Status, modifier: Modifier = Modifier, compact: Boolean) {
    Text(
        status.title.get(),
        modifier.semantics { heading() },
        overflow = TextOverflow.Ellipsis,
        maxLines = 3,
        style = if (compact) MaterialTheme.typography.titleLarge else MaterialTheme.typography.headlineMedium,
    )
}

@Composable
private fun BandButton(help: Help, colors: ColorPair, onHelp: (Help) -> Unit) {
    FilledTonalButton(
        { onHelp(help) },
        colors = ButtonDefaults.filledTonalButtonColors(colors.content, colors.background),
    ) {
        Text(stringResource(help.label))
    }
}

@Composable
private fun BottomBar(onDim: () -> Unit, onSwitchOff: () -> Unit) {
    Surface(color = MaterialTheme.colorScheme.surface, shadowElevation = 8.dp) {
        Row(
            Modifier
                .fillMaxWidth()
                .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Bottom + WindowInsetsSides.Horizontal))
                .padding(horizontal = 16.dp, vertical = 10.dp),
            Arrangement.spacedBy(12.dp, Alignment.CenterHorizontally),
            Alignment.CenterVertically,
        ) {
            val colors = MaterialTheme.colorScheme
            Buttons(
                onDim,
                onSwitchOff,
                colors.surfaceVariant,
                colors.onSurface,
                modifier = Modifier.weight(1f, fill = false),
            )
        }
    }
}

/**
 * Darken the screen, and switch off.
 *
 * @param onlyIcons no words, because there is no room for them
 * @param modifier for the second one, which gives way if the font is large
 */
@Composable
private fun RowScope.Buttons(
    onDim: () -> Unit,
    onSwitchOff: () -> Unit,
    background: Color,
    content: Color,
    onlyIcons: Boolean = false,
    modifier: Modifier = Modifier,
) {
    val iconColors = IconButtonDefaults.filledTonalIconButtonColors(background, content)
    FilledTonalIconButton(onDim, Modifier.size(56.dp), colors = iconColors) {
        Icon(painterResource(R.drawable.ic_dark), stringResource(R.string.dim_screen))
    }
    if (onlyIcons) {
        FilledTonalIconButton(onSwitchOff, Modifier.size(56.dp), colors = iconColors) {
            Icon(painterResource(R.drawable.ic_power), stringResource(R.string.switch_off))
        }
        return
    }
    FilledTonalButton(
        onSwitchOff,
        modifier.widthIn(max = READABLE_WIDTH).heightIn(min = 56.dp),
        colors = ButtonDefaults.filledTonalButtonColors(background, content),
        contentPadding = PaddingValues(horizontal = 20.dp, vertical = 8.dp),
    ) {
        ButtonLabel(R.drawable.ic_power, stringResource(R.string.switch_off))
    }
}

/**
 * The microphone, a hint if there is one, the names of the pages, and the page itself. Everything scrolls, the names
 * stay on top.
 *
 * @param roomForHint the hint stays on top as well. Otherwise it would leave too little of a small screen
 */
@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun Controls(
    microphone: @Composable () -> Unit,
    hint: Hint?,
    roomForHint: Boolean,
    page: Page,
    onPage: (Page) -> Unit,
    onHelp: (Help) -> Unit,
    onDismissHint: () -> Unit,
    sideBySide: Boolean,
    content: @Composable () -> Unit,
) {
    // The colors reach the edges of the screen, so the contents of the list keep clear of the camera cutout themselves.
    // Next to the picture nothing is in the way at the start, but the list goes down to the bottom of the screen.
    val insets = WindowInsets.safeDrawing
    val clearOfPicture = if (sideBySide) insets.only(WindowInsetsSides.Start) else WindowInsets()
    val bottom = if (sideBySide) insets.asPaddingValues().calculateBottomPadding() else 0.dp
    val list = rememberLazyListState()
    val scope = rememberCoroutineScope()
    val hintScrolls = hint != null && !roomForHint
    LazyColumn(
        Modifier.fillMaxSize().consumeWindowInsets(clearOfPicture),
        list,
        contentPadding = PaddingValues(bottom = 24.dp + bottom),
        horizontalAlignment = Alignment.CenterHorizontally,
    ) {
        item("microphone") { microphone() }
        if (hint != null && hintScrolls) item("hint") { HintBar(hint, onHelp, onDismissHint) }
        stickyHeader("pages") {
            Column(Modifier.animateContentSize()) {
                if (hint != null && !hintScrolls) HintBar(hint, onHelp, onDismissHint)
                PageNames(page) {
                    onPage(it)
                    // Every page starts at its top, also if the last one was scrolled.
                    val top = if (hintScrolls) 2 else 1
                    if (list.firstVisibleItemIndex >= top) scope.launch { list.scrollToItem(top) }
                }
            }
        }
        item("page") {
            Box(
                Modifier
                    .windowInsetsPadding(insets.only(WindowInsetsSides.Horizontal))
                    .widthIn(max = READABLE_WIDTH)
                    .fillMaxWidth()
                    .padding(16.dp),
            ) { content() }
        }
    }
}

@Composable
private fun HintBar(hint: Hint, onHelp: (Help) -> Unit, onDismiss: () -> Unit) {
    val colors = MaterialTheme.stateColors.notice
    CompositionLocalProvider(LocalContentColor provides colors.content) {
        Row(
            Modifier
                .fillMaxWidth()
                .background(colors.background)
                .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal))
                .padding(start = 16.dp, end = 8.dp)
                .heightIn(min = 56.dp)
                .semantics { liveRegion = LiveRegionMode.Polite },
            Arrangement.spacedBy(12.dp),
            Alignment.CenterVertically,
        ) {
            PlainIcon(hint.icon)
            WordsWithButton(
                words = {
                    Text(
                        stringResource(hint.text),
                        Modifier.padding(vertical = 8.dp),
                        style = MaterialTheme.typography.bodyMedium,
                    )
                },
                button = {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        hint.help?.let { BandButton(it, colors, onHelp) }
                        if (hint.canBeDismissed) {
                            IconButton(onDismiss) {
                                Icon(painterResource(R.drawable.ic_close), stringResource(R.string.close))
                            }
                        }
                    }
                },
                Modifier.weight(1f),
            )
        }
    }
}

@Composable
private fun PageNames(selected: Page, onSelect: (Page) -> Unit) {
    val roomForIcons = !veryLargeFont()
    val background = MaterialTheme.colorScheme.background
    PrimaryTabRow(
        selected.ordinal,
        Modifier
            .background(background)
            .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal)),
        containerColor = background,
        divider = {},
    ) {
        for (page in Page.entries) {
            Tab(
                page == selected,
                { onSelect(page) },
                Modifier.heightIn(min = 52.dp),
                unselectedContentColor = MaterialTheme.colorScheme.onSurfaceVariant,
            ) {
                Row(
                    Modifier.padding(vertical = 14.dp),
                    Arrangement.spacedBy(8.dp),
                    Alignment.CenterVertically,
                ) {
                    if (roomForIcons) PlainIcon(page.icon, Modifier.size(20.dp))
                    Text(stringResource(page.title), maxLines = 1, style = MaterialTheme.typography.labelLarge)
                }
            }
        }
    }
    // The own line of the tab row would stop at the camera cutout.
    HorizontalDivider()
}
