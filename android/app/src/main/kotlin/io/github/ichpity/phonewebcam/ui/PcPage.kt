package io.github.ichpity.phonewebcam.ui

import android.content.Intent
import android.provider.Settings
import android.text.format.DateUtils
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import io.github.ichpity.phonewebcam.R
import io.github.ichpity.phonewebcam.engine.ConnectedPc
import io.github.ichpity.phonewebcam.engine.EngineState
import io.github.ichpity.phonewebcam.engine.Link
import io.github.ichpity.phonewebcam.engine.PairedPc

/** The port that the PC tries by itself. Any other one has to be typed in. */
const val USUAL_PORT = 47653

/** How the PC gets connected, and which PCs may do so. */
@Composable
fun PcPage(
    state: EngineState,
    onAllowWifi: (Boolean) -> Unit,
    onScan: () -> Unit,
    onUsbSteps: () -> Unit,
    onDisconnect: () -> Unit,
    onForget: (PairedPc) -> Unit,
) {
    Column(verticalArrangement = Arrangement.spacedBy(28.dp)) {
        val pc = state.pc
        if (pc != null) Connected(pc, onDisconnect) else Usb(onUsbSteps)
        Wifi(state, onAllowWifi, onScan)
        if (state.pairedPcs.isNotEmpty()) PairedPcs(state.pairedPcs, onForget)
    }
}

@Composable
private fun Connected(pc: ConnectedPc, onDisconnect: () -> Unit) {
    Section(pc.name) {
        Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(12.dp), Alignment.CenterVertically) {
            PlainIcon(pc.link.icon)
            WordsWithButton(
                { Text(stringResource(if (pc.link == Link.USB) R.string.connected_usb else R.string.connected_wifi)) },
                { OutlinedButton(onDisconnect) { Text(stringResource(R.string.disconnect)) } },
                Modifier.weight(1f),
            )
        }
    }
}

@Composable
private fun Usb(onSteps: () -> Unit) {
    val usb = rememberUsbState()
    Section(stringResource(R.string.usb)) {
        Text(stringResource(R.string.usb_text))
        if (usb.debugging) {
            OutlinedButton(onSteps) { Text(stringResource(R.string.usb_steps)) }
        } else {
            Text(stringResource(R.string.usb_debugging_missing))
            FilledTonalButton(onSteps) { Text(stringResource(R.string.usb_show_steps)) }
        }
    }
}

@Composable
private fun Wifi(state: EngineState, onAllow: (Boolean) -> Unit, onScan: () -> Unit) {
    val context = LocalContext.current
    Section(stringResource(R.string.wifi)) {
        SwitchRow(
            stringResource(R.string.wifi_allow),
            stringResource(R.string.wifi_text),
            state.wifiAllowed,
            onAllow,
        )
        if (!state.wifiAllowed) return@Section
        if (state.addresses.isEmpty()) {
            Text(stringResource(R.string.wifi_missing))
            FilledTonalButton({ context.openSettings(Intent(Settings.ACTION_WIFI_SETTINGS)) }) {
                Text(stringResource(R.string.wifi_settings))
            }
        } else if (state.pc == null) {
            Text(stringResource(R.string.wifi_scan))
            Button(onScan, Modifier.fillMaxWidth().heightIn(min = 48.dp)) {
                ButtonLabel(R.drawable.ic_qr_code, stringResource(R.string.scan_qr))
            }
            Text(stringResource(R.string.wifi_type))
            Address(state)
        }
    }
}

@Composable
private fun Address(state: EngineState) {
    val port = state.port?.takeIf { it != USUAL_PORT }
    Column(Modifier.fillMaxWidth().semantics(mergeDescendants = true) {}) {
        Explanation(stringResource(R.string.address))
        for (address in state.addresses) {
            Text(if (port == null) address else "$address:$port", style = MaterialTheme.typography.titleLarge)
        }
    }
}

@Composable
private fun PairedPcs(pcs: List<PairedPc>, onForget: (PairedPc) -> Unit) {
    var removing by rememberSaveable { mutableStateOf<String?>(null) }
    Section(stringResource(R.string.paired_pcs)) {
        pcs.forEachIndexed { index, pc ->
            if (index > 0) HorizontalDivider()
            val remove = stringResource(R.string.paired_remove_named, pc.name)
            WordsWithButton(
                {
                    Column {
                        Text(pc.name, style = MaterialTheme.typography.titleMedium)
                        Explanation(pc.lastConnectedText())
                    }
                },
                {
                    TextButton({ removing = pc.id }, Modifier.semantics { contentDescription = remove }) {
                        Text(stringResource(R.string.paired_remove))
                    }
                },
            )
        }
    }
    val pc = pcs.find { it.id == removing } ?: return
    AlertDialog(
        onDismissRequest = { removing = null },
        title = { Text(stringResource(R.string.paired_remove_title, pc.name)) },
        text = { Text(stringResource(R.string.paired_remove_text)) },
        confirmButton = {
            TextButton({
                removing = null
                onForget(pc)
            }) { Text(stringResource(R.string.paired_remove)) }
        },
        dismissButton = { TextButton({ removing = null }) { Text(stringResource(R.string.cancel)) } },
    )
}

@Composable
private fun PairedPc.lastConnectedText(): String {
    val time = lastConnected ?: return stringResource(R.string.paired_never)
    val day = remember(time) {
        DateUtils.getRelativeTimeSpanString(time, System.currentTimeMillis(), DateUtils.DAY_IN_MILLIS).toString()
    }
    return stringResource(R.string.paired_last, day)
}

/** Android's own question only talks about "nearby devices", so this explains first why it comes. */
@Composable
fun NetworkReason(onContinue: () -> Unit, onCancel: () -> Unit) {
    AlertDialog(
        onDismissRequest = onCancel,
        title = { Text(stringResource(R.string.wifi_reason_title)) },
        text = { Text(stringResource(R.string.wifi_reason)) },
        confirmButton = { TextButton(onContinue) { Text(stringResource(R.string.wifi_reason_continue)) } },
        dismissButton = { TextButton(onCancel) { Text(stringResource(R.string.cancel)) } },
    )
}
