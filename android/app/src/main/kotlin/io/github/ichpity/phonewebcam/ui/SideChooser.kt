package io.github.ichpity.phonewebcam.ui

import androidx.activity.compose.BackHandler
import androidx.annotation.StringRes
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.GenericShape
import androidx.compose.material3.FilledIconButton
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButtonDefaults
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.compositeOver
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.layout
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.onClick
import androidx.compose.ui.semantics.role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.protocol.Position

/** A side of the screen as you see it, counted clockwise from the lower one. */
enum class Side { BOTTOM, LEFT, TOP, RIGHT }

/**
 * How the phone lies for somebody who sits at this side of it.
 *
 * @param displayRotation clockwise rotation of what the screen shows, compared to the phone, in degrees
 */
fun Side.toPosition(displayRotation: Float): Position {
    val quarterTurns = (displayRotation / 90f).toInt()
    // The side of the phone itself, because the screen may be turned.
    return when (Side.entries[(ordinal + quarterTurns).mod(4)]) {
        Side.BOTTOM -> Position.UP
        Side.LEFT -> Position.LEFT
        Side.TOP -> Position.DOWN
        Side.RIGHT -> Position.RIGHT
    }
}

/**
 * For a phone that lies flat: gravity does not tell which way is up, and the screen may be turned the wrong way for the
 * person in front of it. So all four sides say the same, each readable from its side, and one tap on the words that
 * you can read turns the picture and the screen the right way.
 */
@Composable
fun SideChooser(onChoose: (Position) -> Unit, onClose: () -> Unit) {
    BackHandler(onBack = onClose)
    val rotation = displayRotation()
    val colors = MaterialTheme.stateColors.ready
    val lighter = colors.content.copy(alpha = 0.12f).compositeOver(colors.background)
    Box(Modifier.fillMaxSize().background(colors.background)) {
        for (side in Side.entries) {
            val background = if (side == Side.LEFT || side == Side.RIGHT) lighter else colors.background
            SideArea(side, side.toPosition(rotation), background, colors.content, onChoose)
        }
        FilledIconButton(
            onClose,
            Modifier.align(Alignment.Center).size(56.dp),
            colors = IconButtonDefaults.filledIconButtonColors(colors.content, colors.background),
        ) {
            Icon(painterResource(R.drawable.ic_close), stringResource(R.string.cancel))
        }
    }
}

/** A quarter of the screen, a triangle from one side to the middle. All of it can be tapped. */
@Composable
private fun SideArea(
    side: Side,
    position: Position,
    background: Color,
    content: Color,
    onChoose: (Position) -> Unit,
) {
    val description = stringResource(position.nearSide)
    val shape = remember(side) { side.triangle() }
    Box(
        Modifier
            .fillMaxSize()
            .clip(shape)
            .background(background)
            .pointerInput(position, onChoose) { detectTapGestures { onChoose(position) } }
            .safeDrawingPadding()
            .padding(20.dp),
    ) {
        Column(
            Modifier
                .align(side.alignment)
                .quarterTurns(side.ordinal)
                .clearAndSetSemantics {
                    contentDescription = description
                    role = Role.Button
                    onClick {
                        onChoose(position)
                        true
                    }
                },
            Arrangement.spacedBy(4.dp),
            Alignment.CenterHorizontally,
        ) {
            Text(
                stringResource(R.string.side_faces_me),
                color = content,
                textAlign = TextAlign.Center,
                style = MaterialTheme.typography.titleLarge,
            )
            Icon(painterResource(R.drawable.ic_chevron), null, Modifier.rotate(90f).size(32.dp), content)
        }
    }
}

private val Side.alignment: Alignment
    get() = when (this) {
        Side.BOTTOM -> Alignment.BottomCenter
        Side.LEFT -> Alignment.CenterStart
        Side.TOP -> Alignment.TopCenter
        Side.RIGHT -> Alignment.CenterEnd
    }

/** The side of the phone that is closest to the person. */
private val Position.nearSide: Int
    @StringRes get() = when (this) {
        Position.RIGHT -> R.string.side_right
        Position.DOWN -> R.string.side_top
        Position.LEFT -> R.string.side_left
        else -> R.string.side_bottom
    }

private fun Side.triangle() = GenericShape { size, _ ->
    val (from, to) = corners(size)
    moveTo(from.x, from.y)
    lineTo(to.x, to.y)
    lineTo(size.width / 2, size.height / 2)
    close()
}

private fun Side.corners(size: Size): Pair<Offset, Offset> {
    val topRight = Offset(size.width, 0f)
    val bottomLeft = Offset(0f, size.height)
    val bottomRight = Offset(size.width, size.height)
    return when (this) {
        Side.BOTTOM -> bottomLeft to bottomRight
        Side.LEFT -> Offset.Zero to bottomLeft
        Side.TOP -> Offset.Zero to topRight
        Side.RIGHT -> topRight to bottomRight
    }
}

/** Turns the content clockwise by quarter turns and takes as much room as the turned content needs. */
private fun Modifier.quarterTurns(turns: Int) = layout { measurable, constraints ->
    val sideways = turns % 2 != 0
    val turned = measurable.measure(
        if (sideways) Constraints(maxWidth = constraints.maxHeight, maxHeight = constraints.maxWidth)
        else constraints.copy(minWidth = 0, minHeight = 0),
    )
    val width = if (sideways) turned.height else turned.width
    val height = if (sideways) turned.width else turned.height
    layout(width, height) {
        turned.placeWithLayer((width - turned.width) / 2, (height - turned.height) / 2) { rotationZ = turns * 90f }
    }
}
