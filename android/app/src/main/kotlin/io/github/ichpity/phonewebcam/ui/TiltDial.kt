package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.Orientation
import androidx.compose.foundation.gestures.draggable
import androidx.compose.foundation.gestures.rememberDraggableState
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.dp
import java.util.Locale
import kotlin.math.abs
import kotlin.math.roundToInt

const val MAX_TILT = 45f
const val TILT_STEP = 0.5f

/** So close to 0, the scale snaps: straight is what people want most of the time. */
private const val SNAP = 1f

/**
 * A scale like on the head of a tripod: it moves under a fixed mark. That way one degree is wide enough to hit,
 * which a slider from -45 to 45 on the width of a phone cannot offer.
 */
@Composable
fun TiltDial(
    tilt: Float,
    onTilt: (Float) -> Unit,
    description: String,
    valueText: String,
    modifier: Modifier = Modifier,
) {
    val current by rememberUpdatedState(tilt)
    val haptics = LocalHapticFeedback.current
    val degreeWidth = with(LocalDensity.current) { 9.dp.toPx() }
    var dragged by remember { mutableFloatStateOf(0f) }
    val drag = rememberDraggableState { delta ->
        dragged = (dragged - delta / degreeWidth).coerceIn(-MAX_TILT, MAX_TILT)
        val next = if (abs(dragged) < SNAP) 0f else dragged.toTiltStep()
        if (next != current) {
            haptics.performHapticFeedback(
                if (next == 0f) HapticFeedbackType.SegmentTick else HapticFeedbackType.SegmentFrequentTick,
            )
            onTilt(next)
        }
    }

    val mark = MaterialTheme.colorScheme.primary
    val lines = MaterialTheme.colorScheme.onSurfaceVariant
    val labels = rememberTextMeasurer()
    val labelStyle = MaterialTheme.typography.labelMedium.copy(color = lines)
    Canvas(
        modifier
            .fillMaxWidth()
            .height(68.dp)
            .draggable(drag, Orientation.Horizontal, onDragStarted = { dragged = current })
            .semantics {
                contentDescription = description
                stateDescription = valueText
                progressBarRangeInfo = ProgressBarRangeInfo(tilt, -MAX_TILT..MAX_TILT, steps = 2 * MAX_TILT.toInt() - 1)
                setProgress { wanted ->
                    onTilt(wanted.coerceIn(-MAX_TILT, MAX_TILT).toTiltStep())
                    true
                }
            },
    ) {
        val reach = (center.x / degreeWidth).toInt() + 1
        val middle = tilt.roundToInt()
        // As high as the middle of the buttons next to the scale.
        val base = 24.dp.toPx()
        for (degree in (middle - reach).coerceAtLeast(-45)..(middle + reach).coerceAtMost(45)) {
            val x = center.x + (degree - tilt) * degreeWidth
            // The scale fades out at both ends, so that it is clear that it goes on.
            val alpha = (1.15f - abs(x - center.x) / center.x).coerceIn(0f, 1f)
            val length = when {
                degree % 15 == 0 -> 20.dp
                degree % 5 == 0 -> 14.dp
                else -> 8.dp
            }.toPx()
            val top = Offset(x, base - length / 2)
            drawLine(lines, top, top.copy(y = base + length / 2), 1.5.dp.toPx(), StrokeCap.Round, alpha = alpha)
            if (degree % 15 == 0) {
                val label = labels.measure(degree.toString(), labelStyle)
                val left = x - label.size.width / 2
                if (left >= 0 && left + label.size.width <= size.width) {
                    drawText(label, topLeft = Offset(left, base + 18.dp.toPx()), alpha = alpha)
                }
            }
        }
        drawLine(mark, Offset(center.x, 8.dp.toPx()), Offset(center.x, 40.dp.toPx()), 4.dp.toPx(), StrokeCap.Round)
    }
}

private fun Float.toTiltStep(): Float = (this / TILT_STEP).roundToInt() * TILT_STEP

/** "3" or "3.5", in the way of the language. */
fun Float.shortText(): String = String.format(Locale.getDefault(), if (this % 1f == 0f) "%.0f" else "%.1f", this)
