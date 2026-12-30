package io.github.ichpity.phonewebcam.engine.picture

import android.opengl.GLES20
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** A shader program that fills the viewport. The vertex shader gets the corners from -1 to 1 as `corner`. */
internal class GlProgram(vertexShader: String, fragmentShader: String) {
    private val id = GLES20.glCreateProgram()
    private val locations = mutableMapOf<String, Int>()

    init {
        val shaders = listOf(
            compile(GLES20.GL_VERTEX_SHADER, vertexShader),
            compile(GLES20.GL_FRAGMENT_SHADER, fragmentShader),
        )
        shaders.forEach { GLES20.glAttachShader(id, it) }
        GLES20.glBindAttribLocation(id, CORNER, "corner")
        GLES20.glLinkProgram(id)
        val status = IntArray(1)
        GLES20.glGetProgramiv(id, GLES20.GL_LINK_STATUS, status, 0)
        check(status[0] == GLES20.GL_TRUE) { "Cannot link shaders: ${GLES20.glGetProgramInfoLog(id)}" }
        shaders.forEach(GLES20::glDeleteShader)
    }

    fun use() = GLES20.glUseProgram(id)

    fun set(name: String, x: Float) = GLES20.glUniform1f(location(name), x)

    fun set(name: String, x: Float, y: Float) = GLES20.glUniform2f(location(name), x, y)

    fun set(name: String, values: FloatArray) = GLES20.glUniform1fv(location(name), values.size, values, 0)

    /** @param columns a 2x2 matrix, column by column */
    fun setMatrix(name: String, columns: FloatArray) = GLES20.glUniformMatrix2fv(location(name), 1, false, columns, 0)

    fun draw() {
        GLES20.glEnableVertexAttribArray(CORNER)
        GLES20.glVertexAttribPointer(CORNER, 2, GLES20.GL_FLOAT, false, 0, CORNERS)
        GLES20.glDrawArrays(GLES20.GL_TRIANGLE_STRIP, 0, 4)
    }

    private fun location(name: String) = locations.getOrPut(name) { GLES20.glGetUniformLocation(id, name) }

    private fun compile(type: Int, source: String): Int {
        val shader = GLES20.glCreateShader(type)
        GLES20.glShaderSource(shader, source)
        GLES20.glCompileShader(shader)
        val status = IntArray(1)
        GLES20.glGetShaderiv(shader, GLES20.GL_COMPILE_STATUS, status, 0)
        check(status[0] == GLES20.GL_TRUE) { "Cannot compile shader: ${GLES20.glGetShaderInfoLog(shader)}" }
        return shader
    }

    private companion object {
        const val CORNER = 0

        val CORNERS = ByteBuffer.allocateDirect(8 * Float.SIZE_BYTES).order(ByteOrder.nativeOrder()).asFloatBuffer().apply {
            put(floatArrayOf(-1f, -1f, 1f, -1f, -1f, 1f, 1f, 1f))
            rewind()
        }
    }
}
