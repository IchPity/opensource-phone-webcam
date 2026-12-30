package io.github.ichpity.phonewebcam.ui

import android.os.Build
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.text.TextAutoSize
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import androidx.compose.ui.window.DialogWindowProvider
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.PairingRequest
import kotlinx.coroutines.delay

/** So long the buttons do not react, in case somebody was just about to tap something else. */
const val PAIRING_DELAY_MILLIS = 1500L

/**
 * Asks whether a PC may have the picture. Allowing it is a decision for good, so nothing here can happen by accident:
 * both buttons look the same, wait a moment, and no other window can lie on top and catch the tap.
 *
 * @param onAnswer also gets the request that was on the screen, because another PC may ask at the moment of the tap
 */
@Composable
fun PairingDialog(request: PairingRequest, onAnswer: (PairingRequest, allow: Boolean) -> Unit) {
    // A new request starts from the beginning, also if it replaces another one just before the tap.
    var ready by remember(request) { mutableStateOf(false) }
    LaunchedEffect(request) {
        delay(PAIRING_DELAY_MILLIS)
        ready = true
    }
    Dialog(
        onDismissRequest = { onAnswer(request, false) },
        DialogProperties(dismissOnClickOutside = false, usePlatformDefaultWidth = false, decorFitsSystemWindows = false),
    ) {
        BlockOtherWindows()
        Surface(Modifier.fillMaxSize(), color = MaterialTheme.colorScheme.background) {
            BoxWithConstraints(Modifier.safeDrawingPadding().padding(24.dp), Alignment.Center) {
                val sideBySide = maxWidth > maxHeight && maxWidth >= 560.dp
                if (sideBySide) {
                    Row(Modifier, Arrangement.spacedBy(32.dp), Alignment.CenterVertically) {
                        Code(request.code, Modifier.weight(1f))
                        Column(Modifier.weight(1f)) {
                            // The buttons are always in sight. If there is not enough room, only the text scrolls.
                            Question(request, Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState()))
                            Answers(ready) { allow -> onAnswer(request, allow) }
                        }
                    }
                } else {
                    Column(Modifier.widthIn(max = 480.dp)) {
                        Column(Modifier.weight(1f, fill = false).verticalScroll(rememberScrollState())) {
                            Code(request.code, Modifier.fillMaxWidth())
                            Question(request, Modifier.padding(top = 32.dp))
                        }
                        Answers(ready) { allow -> onAnswer(request, allow) }
                    }
                }
            }
        }
    }
}

/** As large as the screen allows, because the phone may stand an arm's length away. */
@Composable
private fun Code(code: String, modifier: Modifier) {
    Text(
        "${code.take(3)} ${code.drop(3)}",
        // Read digit by digit, so that it can be compared.
        modifier.semantics { contentDescription = code.toList().joinToString(" ") },
        autoSize = TextAutoSize.StepBased(minFontSize = 32.sp, maxFontSize = 96.sp),
        textAlign = TextAlign.Center,
        maxLines = 1,
        style = MaterialTheme.typography.displayLarge,
    )
}

@Composable
private fun Question(request: PairingRequest, modifier: Modifier) {
    Column(modifier, Arrangement.spacedBy(12.dp)) {
        Text(
            stringResource(R.string.pairing_title, request.pcName),
            Modifier.semantics { heading() },
            style = MaterialTheme.typography.headlineMedium,
        )
        Text(stringResource(R.string.pairing_question), style = MaterialTheme.typography.titleMedium)
        Explanation(stringResource(R.string.pairing_text))
    }
}

@Composable
private fun Answers(ready: Boolean, onAnswer: (allow: Boolean) -> Unit) {
    Row(Modifier.padding(top = 24.dp), Arrangement.spacedBy(12.dp)) {
        for ((allow, label) in listOf(false to R.string.deny, true to R.string.allow)) {
            OutlinedButton({ onAnswer(allow) }, Modifier.weight(1f).heightIn(min = 56.dp), enabled = ready) {
                Text(stringResource(label), textAlign = TextAlign.Center)
            }
        }
    }
}

/** Another app could draw over this window to make somebody tap "Allow" without knowing. */
@Composable
private fun BlockOtherWindows() {
    val view = LocalView.current
    DisposableEffect(view) {
        view.rootView.filterTouchesWhenObscured = true
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            (view.parent as? DialogWindowProvider)?.window?.setHideOverlayWindows(true)
        }
        onDispose {}
    }
}
