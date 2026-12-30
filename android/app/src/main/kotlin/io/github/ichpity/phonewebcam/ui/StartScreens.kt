package io.github.ichpity.phonewebcam.ui

import androidx.annotation.StringRes
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.protocol.Position
import io.github.ichpity.phonewebcam.protocol.angle

/** The webcam is off: like a closed shutter, with the one button that opens it. */
@Composable
fun OffScreen(
    state: EngineState,
    angle: () -> Double?,
    onSwitchOn: () -> Unit,
    onHelp: (Help) -> Unit,
    onAbout: () -> Unit,
) {
    val problem = state.problem?.let { statusOf(state) }
    Poster(state.position, angle, corner = {
        IconButton(onAbout) { Icon(painterResource(R.drawable.ic_info), stringResource(R.string.about)) }
    }) {
        Title(problem?.title?.get() ?: stringResource(R.string.off_title))
        Text(problem?.text?.get() ?: stringResource(R.string.off_text))
        val help = problem?.help
        if (help == null) {
            BigButton(R.drawable.ic_power, R.string.switch_on, onSwitchOn)
        } else {
            BigButton(R.drawable.ic_camera, help.label) { onHelp(help) }
        }
    }
}

/** The very first screen: what the app does, and what Android is going to ask. */
@Composable
fun WelcomeScreen(state: EngineState, angle: () -> Double?, onContinue: () -> Unit) {
    Poster(state.position, angle) {
        Title(stringResource(R.string.welcome_title))
        Text(stringResource(R.string.welcome_privacy))
        Text(stringResource(R.string.welcome_permissions))
        Reason(R.drawable.ic_camera, R.string.welcome_camera, R.string.welcome_camera_reason)
        if (Permission.NOTIFICATIONS.exists) {
            Reason(R.drawable.ic_notifications, R.string.welcome_notifications, R.string.welcome_notifications_reason)
        }
        BigButton(null, R.string.welcome_continue, onContinue)
    }
}

/**
 * The deep color of the band over the whole screen, a large drawing of the phone as it lies right now, and below or
 * beside it a few words with one button.
 */
@Composable
private fun Poster(
    position: Position,
    angle: () -> Double?,
    corner: @Composable () -> Unit = {},
    words: @Composable ColumnScope.() -> Unit,
) {
    val colors = MaterialTheme.stateColors.ready
    val measured = rememberSmoothAngle { (angle() ?: position.angle ?: 0.0).toFloat() }
    val drawing = PhoneDrawingColors(
        outline = colors.content,
        body = colors.background,
        accent = Color(0xFF8FE3EC),
        horizon = colors.content.copy(alpha = 0.4f),
    )
    CompositionLocalProvider(LocalContentColor provides colors.content) {
        BoxWithConstraints(Modifier.fillMaxSize().background(colors.background).safeDrawingPadding()) {
            val sideBySide = maxWidth > maxHeight && maxWidth >= 480.dp
            val size = if (sideBySide) minOf(maxHeight * 0.7f, maxWidth * 0.36f) else minOf(maxHeight * 0.36f, 280.dp)
            val phone = @Composable { modifier: Modifier ->
                Box(modifier, Alignment.Center) {
                    LivePhone(position, { measured.value }, Modifier.size(size), horizon = true, colors = drawing)
                }
            }
            if (sideBySide) {
                Row(Modifier.fillMaxSize().padding(horizontal = 24.dp), Arrangement.spacedBy(24.dp)) {
                    phone(Modifier.weight(0.8f).fillMaxHeight())
                    Column(
                        Modifier
                            .weight(1f)
                            .fillMaxHeight()
                            .verticalScroll(rememberScrollState())
                            .padding(vertical = 16.dp),
                        Arrangement.spacedBy(12.dp, Alignment.CenterVertically),
                        content = words,
                    )
                }
            } else {
                val room = maxHeight
                Column(
                    Modifier
                        .align(Alignment.Center)
                        .widthIn(max = 480.dp)
                        .fillMaxHeight()
                        .verticalScroll(rememberScrollState())
                        .heightIn(min = room)
                        .padding(24.dp),
                    Arrangement.SpaceBetween,
                ) {
                    // The words are at the bottom, where the thumb is, and the phone in the middle of what is left.
                    Spacer(Modifier)
                    phone(Modifier.fillMaxWidth().padding(vertical = 24.dp))
                    Column(verticalArrangement = Arrangement.spacedBy(12.dp), content = words)
                }
            }
            // Always above the drawing, never above the words.
            Box(Modifier.align(if (sideBySide) Alignment.TopStart else Alignment.TopEnd).padding(8.dp)) { corner() }
        }
    }
}

@Composable
private fun Title(text: String) {
    Text(text, Modifier.semantics { heading() }, style = MaterialTheme.typography.headlineMedium)
}

@Composable
private fun Reason(icon: Int, @StringRes title: Int, @StringRes text: Int) {
    Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        PlainIcon(icon)
        Column {
            Text(stringResource(title), style = MaterialTheme.typography.titleMedium)
            Text(stringResource(text), style = MaterialTheme.typography.bodyMedium)
        }
    }
}

@Composable
private fun BigButton(icon: Int?, @StringRes label: Int, onClick: () -> Unit) {
    val colors = MaterialTheme.stateColors.ready
    Button(
        onClick,
        Modifier.padding(top = 12.dp).fillMaxWidth().heightIn(min = 64.dp),
        colors = ButtonDefaults.buttonColors(colors.content, colors.background),
    ) {
        if (icon != null) PlainIcon(icon, Modifier.padding(end = 12.dp))
        Text(stringResource(label), style = MaterialTheme.typography.titleLarge)
    }
}
