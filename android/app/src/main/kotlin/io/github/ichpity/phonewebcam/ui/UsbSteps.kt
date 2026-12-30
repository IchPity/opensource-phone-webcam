package io.github.ichpity.phonewebcam.ui

import android.content.ActivityNotFoundException
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.database.ContentObserver
import android.os.Handler
import android.os.Looper
import android.provider.Settings
import androidx.annotation.StringRes
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.FilledTonalButton
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.core.content.ContextCompat
import io.github.ichpity.phonewebcam.R

/**
 * How far the phone is prepared for a connection by cable.
 *
 * @param cable the phone is connected to a PC, not only to a charger
 */
data class UsbState(val developerOptions: Boolean, val debugging: Boolean, val cable: Boolean)

/** Follows the settings and the cable, so that finished steps tick themselves off. */
@Composable
fun rememberUsbState(): UsbState {
    val context = LocalContext.current
    var state by remember { mutableStateOf(context.usbState()) }
    DisposableEffect(context) {
        val update = { state = context.usbState() }
        val settings = object : ContentObserver(Handler(Looper.getMainLooper())) {
            override fun onChange(selfChange: Boolean) = update()
        }
        val cable = object : BroadcastReceiver() {
            override fun onReceive(context: Context, intent: Intent) = update()
        }
        for (name in listOf(Settings.Global.ADB_ENABLED, Settings.Global.DEVELOPMENT_SETTINGS_ENABLED)) {
            context.contentResolver.registerContentObserver(Settings.Global.getUriFor(name), false, settings)
        }
        ContextCompat.registerReceiver(context, cable, CABLE, ContextCompat.RECEIVER_NOT_EXPORTED)
        onDispose {
            context.contentResolver.unregisterContentObserver(settings)
            context.unregisterReceiver(cable)
        }
    }
    return state
}

/** Not part of the public API, but sent by every Android version. If it is missing, the step is just not ticked off. */
private val CABLE = IntentFilter("android.hardware.usb.action.USB_STATE")

private fun Context.usbState(): UsbState {
    fun isOn(name: String) = Settings.Global.getInt(contentResolver, name, 0) != 0
    val cable = ContextCompat.registerReceiver(this, null, CABLE, ContextCompat.RECEIVER_NOT_EXPORTED)
    return UsbState(
        isOn(Settings.Global.DEVELOPMENT_SETTINGS_ENABLED),
        isOn(Settings.Global.ADB_ENABLED),
        cable?.getBooleanExtra("configured", false) == true,
    )
}

/** Opens a screen of the system settings, or the first page of the settings if this phone does not have that screen. */
fun Context.openSettings(intent: Intent) {
    try {
        startActivity(intent)
    } catch (_: ActivityNotFoundException) {
        startActivity(Intent(Settings.ACTION_SETTINGS))
    }
}

@Composable
fun UsbSteps(onBack: () -> Unit) {
    val context = LocalContext.current
    val usb = rememberUsbState()
    SubScreen(stringResource(R.string.usb_title), onBack) {
        Text(stringResource(R.string.usb_intro))
        Step(1, R.string.usb_step_developer, R.string.usb_step_developer_text, usb.developerOptions) {
            FilledTonalButton({ context.openSettings(Intent(Settings.ACTION_DEVICE_INFO_SETTINGS)) }) {
                Text(stringResource(R.string.usb_step_developer_open))
            }
        }
        Step(2, R.string.usb_step_debugging, R.string.usb_step_debugging_text, usb.debugging) {
            FilledTonalButton(
                { context.openSettings(Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS)) },
                enabled = usb.developerOptions,
            ) {
                Text(stringResource(R.string.usb_step_debugging_open))
            }
        }
        Step(3, R.string.usb_step_cable, R.string.usb_step_cable_text, usb.debugging && usb.cable)
        Step(4, R.string.usb_step_pc, R.string.usb_step_pc_text, done = false)
        Explanation(stringResource(R.string.usb_warning))
    }
}

/** A step with its number, or a check mark once the phone can tell that it is done. */
@Composable
private fun Step(
    number: Int,
    @StringRes title: Int,
    @StringRes text: Int,
    done: Boolean,
    button: @Composable (() -> Unit)? = null,
) {
    val colors = MaterialTheme.colorScheme
    Row(horizontalArrangement = Arrangement.spacedBy(16.dp)) {
        Box(
            Modifier.size(36.dp).background(if (done) colors.primary else colors.surfaceVariant, CircleShape),
            Alignment.Center,
        ) {
            if (done) {
                val description = stringResource(R.string.usb_step_done)
                Icon(painterResource(R.drawable.ic_check), description, tint = colors.onPrimary)
            } else {
                Text(number.toString(), color = colors.onSurface, style = MaterialTheme.typography.titleMedium)
            }
        }
        Column(Modifier.weight(1f), Arrangement.spacedBy(8.dp)) {
            Text(stringResource(title), style = MaterialTheme.typography.titleMedium)
            if (!done) {
                Text(stringResource(text))
                button?.invoke()
            }
        }
    }
}
