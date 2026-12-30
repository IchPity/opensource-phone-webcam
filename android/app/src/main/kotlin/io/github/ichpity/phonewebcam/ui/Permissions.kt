package io.github.ichpity.phonewebcam.ui

import android.Manifest
import android.annotation.SuppressLint
import android.app.Activity
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.annotation.StringRes
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.compose.LifecycleResumeEffect
import io.github.ichpity.phonewebcam.R

/** What the app has to ask for, and since which Android version. */
@SuppressLint("InlinedApi")
enum class Permission(val id: String, private val since: Int, @StringRes val howToAllow: Int) {
    CAMERA(Manifest.permission.CAMERA, 0, R.string.blocked_camera),
    MICROPHONE(Manifest.permission.RECORD_AUDIO, 0, R.string.blocked_microphone),
    NOTIFICATIONS(
        Manifest.permission.POST_NOTIFICATIONS,
        Build.VERSION_CODES.TIRAMISU,
        R.string.blocked_notifications,
    ),
    LOCAL_NETWORK(
        Manifest.permission.ACCESS_LOCAL_NETWORK,
        Build.VERSION_CODES.CINNAMON_BUN,
        R.string.blocked_network,
    );

    val exists: Boolean get() = Build.VERSION.SDK_INT >= since

    fun isGranted(activity: Activity) =
        !exists || activity.checkSelfPermission(id) == PackageManager.PERMISSION_GRANTED
}

/** Knows which permissions the app has and asks for them. */
class Permissions(
    private val granted: Set<Permission>,
    private val request: (Permission, explain: Boolean, then: (Boolean) -> Unit) -> Unit,
) {
    operator fun contains(permission: Permission) = permission in granted

    /**
     * Asks for the permission.
     *
     * @param explain show the way to the settings if Android does not ask any more
     * @param then gets the answer. Called at once if the permission is there already
     */
    fun ask(permission: Permission, explain: Boolean = true, then: (Boolean) -> Unit = {}) {
        if (permission in granted) then(true) else request(permission, explain, then)
    }
}

@Composable
fun rememberPermissions(): Permissions {
    val activity = checkNotNull(LocalActivity.current)
    fun grantedNow() = Permission.entries.filterTo(mutableSetOf()) { it.isGranted(activity) }

    var granted by remember { mutableStateOf<Set<Permission>>(grantedNow()) }
    var explained by rememberSaveable { mutableStateOf<Permission?>(null) }
    var blocked by rememberSaveable { mutableStateOf<Permission?>(null) }
    var then by remember { mutableStateOf<(Boolean) -> Unit>({}) }
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) { allowed ->
        granted = grantedNow()
        // As long as Android is willing to ask again, it wants the app to give a reason.
        blocked = explained?.takeIf { !allowed && !activity.shouldShowRequestPermissionRationale(it.id) }
        then(allowed)
    }
    // The answer may also have changed in the settings.
    LifecycleResumeEffect(activity) {
        granted = grantedNow()
        onPauseOrDispose {}
    }

    blocked?.let { permission -> BlockedDialog(permission) { blocked = null } }
    return remember(granted) {
        Permissions(granted) { permission, explain, answer ->
            explained = permission.takeIf { explain }
            then = answer
            launcher.launch(permission.id)
        }
    }
}

/** A tap on "Allow" must never do nothing, even if Android itself does not ask any more. */
@Composable
private fun BlockedDialog(permission: Permission, onClose: () -> Unit) {
    val activity = checkNotNull(LocalActivity.current)
    AlertDialog(
        onDismissRequest = onClose,
        title = { Text(stringResource(R.string.blocked_title)) },
        text = { Text(stringResource(permission.howToAllow)) },
        confirmButton = {
            TextButton({
                onClose()
                activity.openSettings(permission.settings(activity))
            }) { Text(stringResource(R.string.open_settings)) }
        },
        dismissButton = { TextButton(onClose) { Text(stringResource(R.string.cancel)) } },
    )
}

private fun Permission.settings(activity: Activity): Intent =
    if (this == Permission.NOTIFICATIONS) {
        Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, activity.packageName)
    } else {
        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", activity.packageName, null))
    }
