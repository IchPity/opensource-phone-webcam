package io.github.ichpity.phonewebcam.ui

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.runtime.Composable
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.protocol.CameraInfo
import io.github.ichpity.phonewebcam.protocol.CameraKind
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.Focus
import io.github.ichpity.phonewebcam.protocol.SettingsChange
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import io.github.ichpity.phonewebcam.protocol.VideoMode
import kotlin.math.abs
import kotlin.math.exp
import kotlin.math.ln
import kotlin.math.roundToInt

/** Everything about the camera. Shows only what the selected camera can do. */
@Composable
fun CameraPage(state: EngineState, onChange: (SettingsChange) -> Unit) {
    val settings = state.settings
    val camera = state.cameras.find { it.id == settings.camera } ?: return
    Column(verticalArrangement = Arrangement.spacedBy(28.dp)) {
        CameraChoice(state.cameras, camera) { onChange(SettingsChange(camera = it.id)) }
        Column(verticalArrangement = Arrangement.spacedBy(12.dp)) {
            if (camera.zoom.max > camera.zoom.min) Zoom(camera, settings.zoom, onChange)
            if (camera.exposure.max > camera.exposure.min) Brightness(camera, settings.exposure, onChange)
        }
        Column {
            if (camera.torch) {
                SwitchRow(
                    stringResource(R.string.light),
                    stringResource(R.string.light_text),
                    settings.torch,
                    { onChange(SettingsChange(torch = it)) },
                )
            }
            SwitchRow(
                stringResource(R.string.mirror),
                stringResource(R.string.mirror_text),
                settings.mirror,
                { onChange(SettingsChange(mirror = it)) },
            )
        }
        Section(stringResource(R.string.focus)) {
            Choices(Focus.entries, settings.focus, { onChange(SettingsChange(focus = it)) }) {
                stringResource(if (it == Focus.AUTO) R.string.focus_auto else R.string.focus_locked)
            }
            Explanation(stringResource(R.string.focus_text))
        }
        Quality(camera, settings, onChange)
    }
}

/** First the direction, then the lens, if there is more than one. */
@Composable
private fun CameraChoice(cameras: List<CameraInfo>, selected: CameraInfo, onSelect: (CameraInfo) -> Unit) {
    val facings = cameras.map { it.facing }.distinct()
    val lenses = cameras.filter { it.facing == selected.facing }
    Column(verticalArrangement = Arrangement.spacedBy(20.dp)) {
        if (facings.size > 1) {
            Choices(facings, selected.facing, { facing -> onSelect(cameras.mainOne(facing)) }, minOptionWidth = 120.dp) {
                stringResource(it.label)
            }
        }
        if (lenses.size > 1) {
            Section(stringResource(R.string.lens)) {
                Choices(lenses, selected, onSelect, minOptionWidth = 96.dp) { it.lensLabel(lenses) }
            }
        }
    }
}

private fun List<CameraInfo>.mainOne(facing: Facing): CameraInfo {
    val candidates = filter { it.facing == facing }
    return candidates.find { it.kind == CameraKind.MAIN } ?: candidates.first()
}

private val Facing.label: Int
    get() = when (this) {
        Facing.BACK -> R.string.camera_back
        Facing.FRONT -> R.string.camera_front
        Facing.EXTERNAL -> R.string.camera_external
    }

@Composable
private fun CameraInfo.lensLabel(lenses: List<CameraInfo>): String {
    val name = stringResource(
        when (kind) {
            CameraKind.MAIN, CameraKind.FRONT -> R.string.lens_main
            CameraKind.ULTRAWIDE -> R.string.lens_ultrawide
            CameraKind.TELE -> R.string.lens_tele
            CameraKind.OTHER -> R.string.lens_other
        },
    )
    val ambiguous = lenses.count { it.kind == kind } > 1
    return if (ambiguous && focalLength > 0) stringResource(R.string.lens_with_length, name, focalLength) else name
}

/** Every step of the slider enlarges by the same factor, so that small and large values are equally easy to hit. */
@Composable
private fun Zoom(camera: CameraInfo, zoom: Double, onChange: (SettingsChange) -> Unit) {
    val normal = 1.0.coerceIn(camera.zoom.min, camera.zoom.max)
    ValueSlider(
        stringResource(R.string.zoom),
        stringResource(R.string.zoom_value, ((zoom * 10).roundToInt() / 10f).shortText()),
        ln(zoom).toFloat(),
        ln(camera.zoom.min).toFloat()..ln(camera.zoom.max).toFloat(),
        { onChange(SettingsChange(zoom = exp(it.toDouble()))) },
        { onChange(SettingsChange(zoom = normal)) }.takeIf { abs(zoom - normal) > 0.04 },
    )
    Explanation(stringResource(R.string.zoom_hint))
}

@Composable
private fun Brightness(camera: CameraInfo, exposure: Double, onChange: (SettingsChange) -> Unit) {
    val range = camera.exposure
    val value = (exposure * 10).roundToInt() / 10f
    ValueSlider(
        stringResource(R.string.brightness),
        if (value > 0) "+${value.shortText()}" else value.shortText(),
        exposure.toFloat(),
        range.min.toFloat()..range.max.toFloat(),
        { onChange(SettingsChange(exposure = if (abs(it) < range.step) 0.0 else it.toDouble())) },
        { onChange(SettingsChange(exposure = 0.0)) }.takeIf { value != 0f },
    )
}

@Composable
private fun Quality(camera: CameraInfo, settings: StreamSettings, onChange: (SettingsChange) -> Unit) {
    val mode = camera.modes.find { it.width == settings.width && it.height == settings.height }
    if (camera.modes.size > 1) {
        Section(stringResource(R.string.resolution)) {
            val select = { wanted: VideoMode -> onChange(SettingsChange(width = wanted.width, height = wanted.height)) }
            Choices(camera.modes, mode, select, minOptionWidth = 96.dp) { it.label() }
        }
    }
    if (mode != null && mode.fps.size > 1) {
        Section(stringResource(R.string.frame_rate)) {
            Choices(mode.fps, settings.fps, { onChange(SettingsChange(fps = it)) }) { it.toString() }
        }
    }
}

@Composable
private fun VideoMode.label(): String = when (height) {
    720 -> stringResource(R.string.resolution_hd)
    1080 -> stringResource(R.string.resolution_full_hd)
    2160 -> stringResource(R.string.resolution_4k)
    else -> stringResource(R.string.resolution_other, width, height)
}
