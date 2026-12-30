package io.github.ichpity.phonewebcam.ui

import android.content.Context
import android.content.SharedPreferences
import androidx.compose.runtime.mutableStateOf
import androidx.core.content.edit
import kotlin.reflect.KProperty

/** The few things that the user interface itself remembers. Everything else belongs to the engine. */
class Memory(context: Context, name: String = "ui") {
    private val storage = context.getSharedPreferences(name, Context.MODE_PRIVATE)

    /** The first start is over. */
    var welcomed by Flag(storage, "welcomed")

    /** The user does not want to be reminded that the notifications are off. */
    var withoutNotifications by Flag(storage, "without_notifications")
}

/** A yes or no that survives a restart. The screens follow it like any other state. */
private class Flag(private val storage: SharedPreferences, private val name: String) {
    private val state = mutableStateOf(storage.getBoolean(name, false))

    operator fun getValue(owner: Any?, property: KProperty<*>) = state.value

    operator fun setValue(owner: Any?, property: KProperty<*>, value: Boolean) {
        state.value = value
        storage.edit { putBoolean(name, value) }
    }
}
