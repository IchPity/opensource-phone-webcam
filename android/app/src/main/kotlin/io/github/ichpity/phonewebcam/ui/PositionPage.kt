package io.github.ichpity.phonewebcam.ui

import android.hardware.display.DisplayManager
import android.os.Handler
import android.os.Looper
import androidx.annotation.StringRes
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.graphics.drawscope.clipRect
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.protocol.Framing
import io.github.ichpity.phonewebcam.protocol.Orientation
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import io.github.ichpity.phonewebcam.protocol.angle

/** How the phone lies, and what the picture does with it. */
@Composable
fun PositionPage(state: EngineState, angle: () -> Double?, onChange: (SettingsChange) -> Unit) {
    val settings = state.settings
    Column(verticalArrangement = Arrangement.spacedBy(28.dp)) {
        LiveOptions(state.position, angle, settings.orientation) { onChange(SettingsChange(orientation = it)) }
        Section(stringResource(R.string.position_fixed)) {
            FixedPositions(settings.orientation.position) { onChange(SettingsChange(orientation = it.fixed)) }
        }
        Straighten(settings.seenTilt(settings.tilt).toFloat()) {
            onChange(SettingsChange(tilt = settings.seenTilt(it.toDouble())))
        }
        Section(stringResource(R.string.framing)) {
            FramingOptions(settings.framing) { onChange(SettingsChange(framing = it)) }
        }
    }
}

/**
 * Mirroring comes last, so a mirrored picture turns to the left when the tilt grows. This changes the tilt into what
 * people see, and what they want to see into the tilt.
 */
fun StreamSettings.seenTilt(tilt: Double): Double = if (mirror && tilt != 0.0) -tilt else tilt

/**
 * The two ways to follow the phone. Both drawings show the phone as it lies right now: with "Automatic" the person
 * leans together with the phone, with "Always level" the person stays upright. That explains the difference best.
 */
@Composable
private fun LiveOptions(
    position: Position,
    angle: () -> Double?,
    selected: Orientation,
    onSelect: (Orientation) -> Unit,
) {
    val turned = rememberSmoothAngle { position.angle?.toFloat() ?: 0f }
    val measured = rememberSmoothAngle { (angle() ?: position.angle ?: 0.0).toFloat() }
    Column(Modifier.selectableGroup(), Arrangement.spacedBy(8.dp)) {
        LiveOption(
            R.string.position_auto,
            R.string.position_auto_text,
            position,
            { turned.value },
            selected == Orientation.AUTO,
        ) { onSelect(Orientation.AUTO) }
        LiveOption(
            R.string.position_level,
            R.string.position_level_text,
            position,
            { measured.value },
            selected == Orientation.LEVEL,
            horizon = true,
        ) { onSelect(Orientation.LEVEL) }
    }
}

@Composable
private fun LiveOption(
    @StringRes title: Int,
    @StringRes text: Int,
    position: Position,
    followed: () -> Float,
    selected: Boolean,
    horizon: Boolean = false,
    onSelect: () -> Unit,
) {
    val now = position.description?.let { stringResource(R.string.position_now, stringResource(it)) }.orEmpty()
    OptionBox(
        selected,
        onSelect,
        Modifier.fillMaxWidth(),
        description = "${stringResource(title)}. ${stringResource(text)} $now",
    ) {
        BoxWithConstraints(Modifier.fillMaxWidth().padding(start = 12.dp, top = 10.dp, end = 16.dp, bottom = 10.dp)) {
            val words = @Composable { modifier: Modifier ->
                Column(modifier) {
                    Text(stringResource(title), style = MaterialTheme.typography.titleMedium)
                    Text(stringResource(text), style = MaterialTheme.typography.bodyMedium)
                }
            }
            // Long words would break in the middle if they had to fit next to the drawing with a very large font.
            val roomForWords = maxWidth - 136.dp >= 100.dp * LocalDensity.current.fontScale
            if (!roomForWords) {
                Column(verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                        LivePhone(position, followed, Modifier.size(80.dp), horizon)
                        if (selected) PlainIcon(R.drawable.ic_check_circle)
                    }
                    words(Modifier)
                }
            } else {
                Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(16.dp), Alignment.CenterVertically) {
                    LivePhone(position, followed, Modifier.size(80.dp), horizon)
                    words(Modifier.weight(1f))
                    if (selected) PlainIcon(R.drawable.ic_check_circle)
                }
            }
        }
    }
}

/**
 * The phone as it lies right now, as if you looked at it from the front. The drawing is always parallel to the real
 * phone, whatever the screen does, and the person turns by the angle that the picture follows.
 */
@Composable
fun LivePhone(
    position: Position,
    followed: () -> Float,
    modifier: Modifier = Modifier,
    horizon: Boolean = false,
    colors: PhoneDrawingColors = phoneDrawingColors(),
) {
    val screen = displayRotation()
    val lying by animateFloatAsState(if (position == Position.FLAT) 1f else 0f, label = "lying")
    PhoneDrawing(
        phone = { -screen },
        person = { if (position == Position.FLAT) null else -followed() - screen },
        modifier = modifier.graphicsLayer {
            rotationX = lying * 65f
            cameraDistance = 6f * density
        },
        colors = colors,
        horizon = horizon,
    )
}

/** Clockwise rotation of what the screen shows, compared to the phone, in degrees. */
@Composable
fun displayRotation(): Float {
    val view = LocalView.current
    var rotation by remember { mutableIntStateOf(view.display?.rotation ?: 0) }
    DisposableEffect(view) {
        val displays = view.context.getSystemService(DisplayManager::class.java)
        val listener = object : DisplayManager.DisplayListener {
            override fun onDisplayAdded(id: Int) = Unit
            override fun onDisplayRemoved(id: Int) = Unit
            override fun onDisplayChanged(id: Int) {
                rotation = view.display?.rotation ?: 0
            }
        }
        rotation = view.display?.rotation ?: 0
        displays.registerDisplayListener(listener, Handler(Looper.getMainLooper()))
        onDispose { displays.unregisterDisplayListener(listener) }
    }
    return rotation * 90f
}

@Composable
private fun FixedPositions(selected: Position?, onSelect: (Position) -> Unit) {
    OptionGrid(60.dp) {
        FixedPosition(Position.UP, R.string.port_bottom, selected, onSelect)
        FixedPosition(Position.RIGHT, R.string.port_left, selected, onSelect)
        FixedPosition(Position.DOWN, R.string.port_top, selected, onSelect)
        FixedPosition(Position.LEFT, R.string.port_right, selected, onSelect)
    }
}

@Composable
private fun FixedPosition(
    position: Position,
    @StringRes port: Int,
    selected: Position?,
    onSelect: (Position) -> Unit,
) {
    OptionBox(
        position == selected,
        { onSelect(position) },
        description = position.description?.let { stringResource(it) },
    ) {
        Column(
            Modifier.align(Alignment.TopCenter).padding(horizontal = 4.dp, vertical = 10.dp),
            Arrangement.spacedBy(8.dp),
            Alignment.CenterHorizontally,
        ) {
            PhoneDrawing({ position.angle?.toFloat() ?: 0f }, { 0f }, Modifier.size(60.dp))
            Text(stringResource(port), textAlign = TextAlign.Center, style = MaterialTheme.typography.labelLarge)
        }
        if (position == selected) SelectedMark()
    }
}

@Composable
private fun Straighten(tilt: Float, onTilt: (Float) -> Unit) {
    val value = stringResource(R.string.degrees, tilt.shortText())
    Column {
        ValueHeader(stringResource(R.string.straighten), value, { onTilt(0f) }.takeIf { tilt != 0f })
        Row {
            TurnButton(R.drawable.ic_turn_left, R.string.straighten_less, tilt > -MAX_TILT) { onTilt(tilt - TILT_STEP) }
            TiltDial(tilt, onTilt, stringResource(R.string.straighten), value, Modifier.weight(1f))
            TurnButton(R.drawable.ic_turn_right, R.string.straighten_more, tilt < MAX_TILT) { onTilt(tilt + TILT_STEP) }
        }
    }
}

@Composable
private fun TurnButton(icon: Int, @StringRes description: Int, enabled: Boolean, onClick: () -> Unit) {
    IconButton(onClick, enabled = enabled) { Icon(painterResource(icon), stringResource(description)) }
}

@Composable
private fun FramingOptions(selected: Framing, onSelect: (Framing) -> Unit) {
    OptionGrid(96.dp) {
        for (framing in Framing.entries) FramingOption(framing, framing == selected) { onSelect(framing) }
    }
    Explanation(stringResource(selected.explanation))
}

private val Framing.title: Int
    @StringRes get() = when (this) {
        Framing.FILL -> R.string.framing_fill
        Framing.FIT -> R.string.framing_fit
        Framing.BLUR -> R.string.framing_blur
    }

private val Framing.explanation: Int
    @StringRes get() = when (this) {
        Framing.FILL -> R.string.framing_fill_text
        Framing.FIT -> R.string.framing_fit_text
        Framing.BLUR -> R.string.framing_blur_text
    }

@Composable
private fun FramingOption(framing: Framing, selected: Boolean, onSelect: () -> Unit) {
    val title = stringResource(framing.title)
    OptionBox(selected, onSelect, description = "$title. ${stringResource(framing.explanation)}") {
        Column(
            Modifier.align(Alignment.TopCenter).padding(8.dp),
            Arrangement.spacedBy(6.dp),
            Alignment.CenterHorizontally,
        ) {
            FramingDrawing(framing, Modifier.fillMaxWidth().aspectRatio(16f / 9f))
            Text(title, textAlign = TextAlign.Center, style = MaterialTheme.typography.labelLarge)
        }
        if (selected) SelectedMark()
    }
}

/** What becomes of the picture of an upright phone in the wide frame that the PC gets. */
@Composable
private fun FramingDrawing(framing: Framing, modifier: Modifier) {
    val room = MaterialTheme.colorScheme.outlineVariant
    val person = MaterialTheme.colorScheme.primary
    val frame = remember { Path() }
    Canvas(modifier) {
        frame.reset()
        frame.addRoundRect(
            RoundRect(0f, 0f, size.width, size.height, CornerRadius(6.dp.toPx())),
        )
        clipPath(frame) {
            val upright = Size(size.height * 3 / 4, size.height)
            when (framing) {
                Framing.FILL -> {
                    drawRect(room)
                    drawPerson(person, size.width * 0.62f)
                }
                Framing.FIT -> {
                    drawRect(Color.Black)
                    drawUprightPicture(room, person, upright)
                }
                Framing.BLUR -> {
                    drawRect(room)
                    // Three layers are enough to look blurred at this size.
                    for (i in 1..3) drawPerson(person.copy(alpha = 0.16f), size.width * (0.5f + i * 0.12f))
                    drawRect(Color.Black.copy(alpha = 0.25f))
                    drawUprightPicture(room, person, upright)
                }
            }
        }
    }
}

private fun DrawScope.drawUprightPicture(room: Color, person: Color, picture: Size) {
    val left = (size.width - picture.width) / 2
    clipRect(left, 0f, left + picture.width, size.height) {
        drawRect(room, Offset(left, 0f), picture)
        drawPerson(person, picture.width * 0.72f)
    }
}

/** Head and shoulders, standing on the lower edge. */
private fun DrawScope.drawPerson(color: Color, width: Float) {
    val head = width * 0.27f
    val shoulders = size.height * 0.98f - width * 0.36f
    drawCircle(color, head, Offset(center.x, shoulders - head * 1.12f))
    drawRoundRect(
        color,
        Offset(center.x - width / 2, shoulders),
        Size(width, size.height),
        CornerRadius(width / 2, width * 0.42f),
    )
}
