package io.github.ichpity.phonewebcam.ui

import android.view.Surface
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.AndroidExternalSurface
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.calculateCentroidSize
import androidx.compose.foundation.gestures.calculateRotation
import androidx.compose.foundation.gestures.calculateZoom
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableDoubleStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.PointerInputScope
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.input.pointer.positionChanged
import androidx.compose.ui.layout.layout
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.Constraints
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import kotlinx.coroutines.delay
import kotlin.math.PI
import kotlin.math.abs

/**
 * The live picture, exactly as the PC gets it. Two fingers zoom or turn it.
 *
 * @param onSurface gets the surface to draw to, and again when its size changes
 * @param onSurfaceGone must not return before the drawing has stopped
 * @param tilt only to show lines for comparison while it changes
 */
@Composable
fun Picture(
    onSurface: (Surface, width: Int, height: Int) -> Unit,
    onSurfaceGone: (Surface) -> Unit,
    tilt: Double,
    onZoom: (Float) -> Unit,
    onTurn: ((Float) -> Unit)?,
) {
    val description = stringResource(R.string.picture)
    val zoom by rememberUpdatedState(onZoom)
    val turn by rememberUpdatedState(onTurn)
    Box(
        Modifier
            .fillMaxSize()
            .background(Color.Black)
            .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Start))
            .pointerInput(Unit) { detectZoomOrTurn({ zoom(it) }, { turn?.invoke(it) }) }
            .semantics { contentDescription = description },
        Alignment.Center,
    ) {
        Box(Modifier.widescreen()) {
            AndroidExternalSurface(Modifier.fillMaxSize(), surfaceSize = SURFACE) {
                onSurface { surface, width, height ->
                    onSurface(surface, width, height)
                    surface.onChanged { newWidth, newHeight -> onSurface(this, newWidth, newHeight) }
                    surface.onDestroyed { onSurfaceGone(this) }
                }
            }
            Lines(tilt)
        }
    }
}

/** Has exactly the shape of the picture, which the screen rarely has to the pixel. Android scales it to the screen. */
private val SURFACE = IntSize(1280, 720)

private fun Modifier.widescreen() = layout { measurable, constraints ->
    val size = widescreenIn(constraints.maxWidth, constraints.maxHeight)
    val content = measurable.measure(Constraints.fixed(size.width, size.height))
    layout(size.width, size.height) { content.place(0, 0) }
}

/** The largest 16:9 picture that fits. Rounded up, because rounding down leaves a black line at the edge. */
internal fun widescreenIn(width: Int, height: Int) =
    IntSize(minOf(width, (height * 16 + 8) / 9), minOf(height, (width * 9 + 15) / 16))

/** Straight lines over the picture for a moment after the tilt has changed, to compare with a door or a shelf. */
@Composable
private fun Lines(tilt: Double) {
    var last by remember { mutableDoubleStateOf(tilt) }
    var visible by remember { mutableStateOf(false) }
    LaunchedEffect(tilt) {
        if (tilt == last) return@LaunchedEffect
        last = tilt
        visible = true
        delay(LINES_MILLIS)
        visible = false
    }
    val alpha by animateFloatAsState(if (visible) 1f else 0f, label = "lines")
    Canvas(Modifier.fillMaxSize()) {
        if (alpha == 0f) return@Canvas
        for (i in 1..3) {
            val y = size.height * i / 4
            val x = size.width * i / 4
            // White with a dark edge, so that they can be seen on any picture.
            for ((color, width) in listOf(Color(0x59000000) to 3.dp, Color(0xCCFFFFFF) to 1.dp)) {
                drawLine(color, Offset(0f, y), Offset(size.width, y), width.toPx(), alpha = alpha)
                drawLine(color, Offset(x, 0f), Offset(x, size.height), width.toPx(), alpha = alpha)
            }
        }
    }
}

private const val LINES_MILLIS = 1500L

/** Two fingers either zoom or turn, whatever they do first. Doing both at once would only shake the picture. */
private suspend fun PointerInputScope.detectZoomOrTurn(onZoom: (Float) -> Unit, onTurn: (Float) -> Unit) =
    awaitEachGesture {
        var zoomed = 1f
        var turned = 0f
        var zooming = false
        var turning = false
        awaitFirstDown(requireUnconsumed = false)
        do {
            val event = awaitPointerEvent()
            val zoom = event.calculateZoom()
            val turn = event.calculateRotation()
            if (!zooming && !turning) {
                zoomed *= zoom
                turned += turn
                val radius = event.calculateCentroidSize(useCurrent = false)
                turning = abs(turned) * PI / 180 * radius > viewConfiguration.touchSlop
                zooming = !turning && abs(1 - zoomed) * radius > viewConfiguration.touchSlop
            } else {
                if (zooming && zoom != 1f) onZoom(zoom)
                if (turning && turn != 0f) onTurn(turn)
                event.changes.forEach { if (it.positionChanged()) it.consume() }
            }
        } while (event.changes.any { it.pressed })
    }
