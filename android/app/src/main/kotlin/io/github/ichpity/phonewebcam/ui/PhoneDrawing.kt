package io.github.ichpity.phonewebcam.ui

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.Spring
import androidx.compose.animation.core.spring
import androidx.compose.foundation.Canvas
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.State
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.snapshotFlow
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.graphics.drawscope.withTransform
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.shortestTurn
import kotlinx.coroutines.flow.collectLatest

/** The position that a fixed setting stands for, null if the phone finds out by itself. */
val Orientation.position: Position?
    get() = when (this) {
        Orientation.AUTO, Orientation.LEVEL -> null
        Orientation.UP -> Position.UP
        Orientation.RIGHT -> Position.RIGHT
        Orientation.DOWN -> Position.DOWN
        Orientation.LEFT -> Position.LEFT
    }

@Immutable
class PhoneDrawingColors(val outline: Color, val body: Color, val accent: Color, val horizon: Color)

@Composable
fun phoneDrawingColors() = PhoneDrawingColors(
    outline = MaterialTheme.colorScheme.onSurface,
    body = MaterialTheme.colorScheme.surface,
    accent = MaterialTheme.colorScheme.primary,
    horizon = MaterialTheme.colorScheme.outline,
)

/**
 * A phone as you see it when you look at its screen, with the charging port and a person on the screen.
 * The phone turns and the person stays upright, just like the picture.
 *
 * Both angles are clockwise with 0 as upright. They are only read while drawing, so a live value is cheap.
 */
@Composable
fun PhoneDrawing(
    phone: () -> Float,
    person: () -> Float?,
    modifier: Modifier = Modifier,
    colors: PhoneDrawingColors = phoneDrawingColors(),
    horizon: Boolean = false,
) {
    val figure = remember { personPath() }
    Canvas(modifier) {
        val scale = size.minDimension / BOX
        withTransform({
            translate((size.width - BOX * scale) / 2, (size.height - BOX * scale) / 2)
            scale(scale, scale, Offset.Zero)
        }) {
            val personAngle = person()
            if (horizon && personAngle != null) {
                rotate(personAngle, CENTER) { drawHorizon(colors.horizon) }
            }
            rotate(phone(), CENTER) { drawPhone(colors) }
            if (personAngle != null) {
                rotate(personAngle, CENTER) { drawPath(figure, colors.accent) }
            }
        }
    }
}

/** The drawing lives in a square of this size, the same numbers as in the Windows app. */
private const val BOX = 100f
private val CENTER = Offset(50f, 50f)

private fun DrawScope.drawPhone(colors: PhoneDrawingColors) {
    drawRoundRect(colors.body, Offset(26f, 4f), Size(48f, 92f), CornerRadius(9f))
    drawRoundRect(colors.outline, Offset(26f, 4f), Size(48f, 92f), CornerRadius(9f), Stroke(4f))
    // The charging port, with a piece of cable: that is how people find it on their own phone.
    drawRoundRect(colors.accent, Offset(41f, 91f), Size(18f, 9f), CornerRadius(4f))
    drawRoundRect(colors.accent, Offset(47f, 96f), Size(6f, 11f), CornerRadius(2f))
}

private fun DrawScope.drawHorizon(color: Color) {
    drawLine(color, Offset(-6f, 66f), Offset(106f, 66f), strokeWidth = 3f)
}

private fun personPath() = Path().apply {
    val bend = CornerRadius(16f, 11f)
    val corner = CornerRadius(2f)
    addOval(Rect(Offset(50f, 41f), 8.5f))
    addRoundRect(RoundRect(Rect(34f, 52f, 66f, 66f), bend, bend, corner, corner))
}

/** Follows [target] smoothly and always turns the short way around. */
@Composable
fun rememberSmoothAngle(target: () -> Float): State<Float> {
    val current = rememberUpdatedState(target)
    val angle = remember { Animatable(target()) }
    LaunchedEffect(angle) {
        snapshotFlow { current.value() }.collectLatest { wanted ->
            angle.animateTo(
                angle.value + shortestTurn(angle.value.toDouble(), wanted.toDouble()).toFloat(),
                spring(stiffness = Spring.StiffnessMedium),
            )
        }
    }
    return angle.asState()
}
