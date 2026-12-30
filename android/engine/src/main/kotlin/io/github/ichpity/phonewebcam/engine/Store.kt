package io.github.ichpity.phonewebcam.engine

import android.util.Log
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.StreamSettings
import kotlinx.serialization.KSerializer
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException
import kotlinx.serialization.builtins.ListSerializer
import kotlinx.serialization.builtins.serializer
import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.nio.file.Files
import java.nio.file.StandardCopyOption

/** What the app remembers in a file. Changes only exist in memory until [save]. Can be used from any thread. */
internal class Store(private val file: File) {
    @Serializable
    private data class StoredPc(val id: String, val name: String, val lastConnected: Long? = null)

    private val json = Json {
        ignoreUnknownKeys = true
        coerceInputValues = true
        encodeDefaults = true
    }

    @get:Synchronized
    @set:Synchronized
    var settings = StreamSettings()

    @get:Synchronized
    @set:Synchronized
    var wifiAllowed = false

    @get:Synchronized
    @set:Synchronized
    var microphoneAllowed = false

    /** Those that were connected last come first. */
    @get:Synchronized
    var pairedPcs = emptyList<PairedPc>()
        private set

    init {
        val content = read()
        content.get("settings", StreamSettings.serializer())?.let { settings = it }
        content.get("wifiAllowed", Boolean.serializer())?.let { wifiAllowed = it }
        content.get("microphoneAllowed", Boolean.serializer())?.let { microphoneAllowed = it }
        content.get("pairedPcs", ListSerializer(StoredPc.serializer()))?.let { pcs ->
            pairedPcs = pcs.map { PairedPc(it.id, it.name, it.lastConnected) }
        }
    }

    /** Adds a PC or changes what is known about it. */
    @Synchronized
    fun addPc(pc: PairedPc) {
        pairedPcs = listOf(pc) + pairedPcs.filter { it.id != pc.id }
    }

    @Synchronized
    fun removePc(id: String) {
        pairedPcs = pairedPcs.filter { it.id != id }
    }

    /** The old file stays complete until the new one is. */
    fun save() {
        val content = synchronized(this) {
            buildJsonObject {
                put("settings", json.encodeToJsonElement(StreamSettings.serializer(), settings))
                put("wifiAllowed", json.encodeToJsonElement(Boolean.serializer(), wifiAllowed))
                put("microphoneAllowed", json.encodeToJsonElement(Boolean.serializer(), microphoneAllowed))
                val pcs = pairedPcs.map { StoredPc(it.id, it.name, it.lastConnected) }
                put("pairedPcs", json.encodeToJsonElement(ListSerializer(StoredPc.serializer()), pcs))
            }
        }
        val new = File(file.path + ".new")
        try {
            FileOutputStream(new).use {
                it.write(content.toString().encodeToByteArray())
                it.fd.sync()
            }
            Files.move(new.toPath(), file.toPath(), StandardCopyOption.REPLACE_EXISTING, StandardCopyOption.ATOMIC_MOVE)
        } catch (e: IOException) {
            Log.w(TAG, "Cannot save the settings: ${e.javaClass.simpleName}")
        }
    }

    private fun read(): JsonObject = try {
        json.parseToJsonElement(file.readText()) as? JsonObject
    } catch (_: IOException) {
        null
    } catch (_: SerializationException) {
        null
    } ?: JsonObject(emptyMap())

    /** One damaged part does not take the others with it. */
    private fun <T> JsonObject.get(name: String, serializer: KSerializer<T>): T? = try {
        this[name]?.let { json.decodeFromJsonElement(serializer, it) }
    } catch (_: SerializationException) {
        Log.w(TAG, "Cannot read $name")
        null
    }
}
