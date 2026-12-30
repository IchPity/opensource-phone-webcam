package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawing
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LocalLifecycleOwner
import androidx.lifecycle.repeatOnLifecycle
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import kotlinx.coroutines.delay

/** The switch of the microphone, with one sentence about what it does right now and how much it hears. */
@Composable
fun MicrophoneRow(state: EngineState, allowed: Boolean, level: () -> Float, onAllow: (Boolean) -> Unit) {
    val status = microphoneStatusOf(state, allowed)
    val colors = MaterialTheme.colorScheme
    val notice = MaterialTheme.stateColors.notice.takeIf { status.isNotice }
    Box(Modifier.fillMaxWidth().background(notice?.background ?: colors.surface), Alignment.Center) {
        Row(
            Modifier
                .windowInsetsPadding(WindowInsets.safeDrawing.only(WindowInsetsSides.Horizontal))
                .widthIn(max = READABLE_WIDTH)
                .toggleable(allowed, role = Role.Switch, onValueChange = onAllow)
                .heightIn(min = 72.dp)
                .padding(horizontal = 16.dp, vertical = 10.dp),
            Arrangement.spacedBy(16.dp),
            Alignment.CenterVertically,
        ) {
            Column(Modifier.weight(1f), Arrangement.spacedBy(2.dp)) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), verticalAlignment = Alignment.CenterVertically) {
                    PlainIcon(if (allowed) R.drawable.ic_microphone else R.drawable.ic_microphone_off)
                    Text(stringResource(R.string.microphone), style = MaterialTheme.typography.titleMedium)
                }
                Text(
                    status.text.get(),
                    Modifier.semantics { liveRegion = LiveRegionMode.Polite },
                    color = notice?.content ?: colors.onSurfaceVariant,
                    style = MaterialTheme.typography.bodyMedium,
                )
                if (allowed && notice == null) LevelMeter(level, Modifier.padding(top = 6.dp))
            }
            Switch(allowed, onCheckedChange = null, colors = notice?.let { switchColors(it) } ?: SwitchDefaults.colors())
        }
    }
}

@Composable
private fun switchColors(colors: ColorPair) = SwitchDefaults.colors(
    checkedThumbColor = colors.background,
    checkedTrackColor = colors.content,
    uncheckedThumbColor = colors.content,
    uncheckedTrackColor = colors.background,
    uncheckedBorderColor = colors.content,
)

/** Rises at once and falls slowly, so that people can also see a short sound. */
@Composable
private fun LevelMeter(level: () -> Float, modifier: Modifier = Modifier) {
    val lifecycle = LocalLifecycleOwner.current.lifecycle
    var shown by remember { mutableFloatStateOf(0f) }
    LaunchedEffect(lifecycle, level) {
        lifecycle.repeatOnLifecycle(Lifecycle.State.STARTED) {
            while (true) {
                shown = maxOf(level(), shown - 0.06f)
                delay(50)
            }
        }
    }
    val loud = MaterialTheme.colorScheme.primary
    val quiet = MaterialTheme.colorScheme.outlineVariant
    Canvas(modifier.fillMaxWidth().height(8.dp)) {
        val gap = 3.dp.toPx()
        val width = (size.width + gap) / SEGMENTS - gap
        for (segment in 0 until SEGMENTS) {
            drawRoundRect(
                if (shown * SEGMENTS > segment) loud else quiet,
                Offset(segment * (width + gap), 0f),
                Size(width, size.height),
                CornerRadius(2.dp.toPx()),
            )
        }
    }
}

private const val SEGMENTS = 20
