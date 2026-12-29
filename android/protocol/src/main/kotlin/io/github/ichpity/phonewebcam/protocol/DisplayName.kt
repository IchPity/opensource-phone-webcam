package io.github.ichpity.phonewebcam.protocol

private const val MAX_NAME_LENGTH = 64

/**
 * Makes a name from the other side safe to show: without control and other invisible characters, which could
 * for example reverse the text around it, and not longer than 64 characters.
 */
fun displayName(name: String): String = buildString {
    var characters = 0
    var index = 0
    while (index < name.length && characters < MAX_NAME_LENGTH) {
        val character = name.codePointAt(index)
        index += Character.charCount(character)
        if (Character.getType(character).toByte() !in INVISIBLE) {
            appendCodePoint(character)
            characters++
        }
    }
}.trim()

private val INVISIBLE = setOf(
    Character.CONTROL,
    Character.FORMAT,
    Character.SURROGATE,
    Character.LINE_SEPARATOR,
    Character.PARAGRAPH_SEPARATOR,
)
