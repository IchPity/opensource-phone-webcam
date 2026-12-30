package io.github.ichpity.phonewebcam.ui

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.AndroidExternalSurface
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.requiredSize
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.ui.draw.drawWithContent
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Rect
import androidx.compose.ui.geometry.RoundRect
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.ClipOp
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.DpSize
import androidx.compose.ui.unit.IntSize
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.QrCodeResult

/**
 * Reads the QR code that the PC shows.
 *
 * @param cameraFree false as long as the webcam still has the camera
 * @param onCode returns what the app thinks of the text in the code
 */
@Composable
fun ScanScreen(cameraFree: Boolean, onCode: (String) -> QrCodeResult, onClose: () -> Unit) {
    BackHandler(onBack = onClose)
    val haptics = LocalHapticFeedback.current
    var message by remember { mutableStateOf<Int?>(null) }
    Box(Modifier.fillMaxSize().background(Color.Black)) {
        if (cameraFree) {
            ScannerPicture(
                onCode = { text ->
                    when (onCode(text)) {
                        QrCodeResult.ACCEPTED -> {
                            haptics.performHapticFeedback(HapticFeedbackType.Confirm)
                            onClose()
                        }
                        QrCodeResult.NOT_OURS -> message = R.string.scan_not_ours
                        QrCodeResult.NEWER_VERSION -> message = R.string.scan_newer
                    }
                },
                onFailure = { message = R.string.scan_failed },
            )
        }
        Column(
            Modifier.align(Alignment.BottomCenter).safeDrawingPadding().padding(16.dp).widthIn(max = 480.dp),
            Arrangement.spacedBy(12.dp),
        ) {
            Surface(shape = MaterialTheme.shapes.large) {
                Text(
                    stringResource(message ?: R.string.scan_text),
                    Modifier.fillMaxWidth().padding(16.dp).semantics { liveRegion = LiveRegionMode.Polite },
                    textAlign = TextAlign.Center,
                    style = MaterialTheme.typography.titleMedium,
                )
            }
            FilledTonalButton(onClose, Modifier.fillMaxWidth()) { Text(stringResource(R.string.cancel)) }
        }
    }
}

@Composable
private fun ScannerPicture(onCode: (String) -> Unit, onFailure: () -> Unit) {
    val context = LocalContext.current
    val camera = remember { QrCamera.find(context) }
    if (camera == null) {
        LaunchedEffect(Unit) { onFailure() }
        return
    }
    BoxWithConstraints(Modifier.fillMaxSize().clipToBounds().viewfinder(), Alignment.Center) {
        // The camera fills the screen, whatever its shape. Android turns the picture upright by itself.
        val aspect = camera.size.width.toFloat() / camera.size.height
        val shown = if (maxWidth > maxHeight) aspect else 1 / aspect
        val width = maxOf(maxWidth, maxHeight * shown)
        AndroidExternalSurface(
            Modifier.requiredSize(DpSize(width, width / shown)),
            surfaceSize = IntSize(camera.size.width, camera.size.height),
        ) {
            onSurface { surface, _, _ ->
                val session = camera.open(surface, onCode, onFailure)
                surface.onDestroyed { session.close() }
            }
        }
    }
}

/** Darkens everything but a square in the middle. */
private fun Modifier.viewfinder() = drawWithContent {
    drawContent()
    val side = size.minDimension * 0.66f
    val hole = Rect(Offset((size.width - side) / 2, (size.height - side) * 0.4f), Size(side, side))
    val corner = CornerRadius(24.dp.toPx())
    val path = Path().apply { addRoundRect(RoundRect(hole, corner)) }
    clipPath(path, ClipOp.Difference) { drawRect(Color.Black.copy(alpha = 0.5f)) }
    drawPath(path, Color.White, style = Stroke(3.dp.toPx()))
}
