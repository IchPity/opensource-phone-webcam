package io.github.ichpity.phonewebcam.protocol

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.double
import kotlinx.serialization.json.int
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.jsonPrimitive
import kotlinx.serialization.json.long

/** The files in protocol/test-vectors. */
internal fun testVectors(name: String): JsonObject {
    val file = checkNotNull(object {}.javaClass.getResource("/$name.json")) { "$name.json is missing" }
    return Json.parseToJsonElement(file.readText()).jsonObject
}

internal fun JsonObject.list(name: String): List<JsonElement> = getValue(name).jsonArray
internal fun JsonObject.objects(name: String): List<JsonObject> = list(name).map { it.jsonObject }
internal fun JsonObject.text(name: String): String = getValue(name).jsonPrimitive.content
internal fun JsonObject.number(name: String): Double = getValue(name).jsonPrimitive.double
internal fun JsonObject.int(name: String): Int = getValue(name).jsonPrimitive.int
internal fun JsonObject.long(name: String): Long = getValue(name).jsonPrimitive.long
internal fun JsonObject.bytes(name: String): ByteArray = text(name).hexToByteArray()
