package io.github.ichpity.phonewebcam.engine.picture

import android.opengl.GLES20

/** A small, blurred copy of the picture that fills the space around the sharp one. */
internal class BlurredBackground {
    private class Target {
        val texture: Int = IntArray(1).also { GLES20.glGenTextures(1, it, 0) }[0]
        val buffer: Int = IntArray(1).also { GLES20.glGenFramebuffers(1, it, 0) }[0]

        init {
            GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, texture)
            GLES20.glTexImage2D(
                GLES20.GL_TEXTURE_2D, 0, GLES20.GL_RGBA, WIDTH, HEIGHT, 0, GLES20.GL_RGBA, GLES20.GL_UNSIGNED_BYTE, null,
            )
            for (parameter in listOf(GLES20.GL_TEXTURE_MIN_FILTER, GLES20.GL_TEXTURE_MAG_FILTER)) {
                GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, parameter, GLES20.GL_LINEAR)
            }
            for (parameter in listOf(GLES20.GL_TEXTURE_WRAP_S, GLES20.GL_TEXTURE_WRAP_T)) {
                GLES20.glTexParameteri(GLES20.GL_TEXTURE_2D, parameter, GLES20.GL_CLAMP_TO_EDGE)
            }
            GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, buffer)
            GLES20.glFramebufferTexture2D(
                GLES20.GL_FRAMEBUFFER, GLES20.GL_COLOR_ATTACHMENT0, GLES20.GL_TEXTURE_2D, texture, 0,
            )
            GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, 0)
        }
    }

    private val picture = Target()
    private val scratch = Target()
    private val blur = GlProgram(VERTICES, BLUR_PIXELS)
    private val copy = GlProgram(VERTICES, "${PictureRenderer.FOR_BT601}$DARK_PIXELS")

    /** @param drawPicture draws the picture that is to be blurred, with this width in pixels */
    fun render(drawPicture: (width: Int) -> Unit) {
        GLES20.glViewport(0, 0, WIDTH, HEIGHT)
        GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, picture.buffer)
        drawPicture(WIDTH)
        blur.use()
        blur.set("step", 1f / WIDTH, 0f)
        pass(from = picture, to = scratch)
        blur.set("step", 0f, 1f / HEIGHT)
        pass(from = scratch, to = picture)
        GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, 0)
    }

    /** Fills the viewport. */
    fun draw(forBt601: Boolean) {
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, picture.texture)
        copy.use()
        copy.set("bt601", if (forBt601) 1f else 0f)
        copy.draw()
    }

    private fun pass(from: Target, to: Target) {
        GLES20.glBindFramebuffer(GLES20.GL_FRAMEBUFFER, to.buffer)
        GLES20.glBindTexture(GLES20.GL_TEXTURE_2D, from.texture)
        blur.draw()
    }

    private companion object {
        const val WIDTH = 160
        const val HEIGHT = 90

        const val VERTICES = """
            attribute vec2 corner;
            varying vec2 place;
            void main() {
                place = corner * 0.5 + 0.5;
                gl_Position = vec4(corner, 0.0, 1.0);
            }
        """

        const val BLUR_PIXELS = """
            precision highp float;
            uniform sampler2D picture;
            uniform vec2 step;
            varying vec2 place;
            const float SIGMA = 6.0;
            void main() {
                vec4 sum = vec4(0.0);
                for (int i = -15; i <= 15; i++) {
                    float distance = float(i) / SIGMA;
                    float weight = exp(-0.5 * distance * distance);
                    sum += vec4(texture2D(picture, place + float(i) * step).rgb, 1.0) * weight;
                }
                gl_FragColor = vec4(sum.rgb / sum.a, 1.0);
            }
        """

        const val DARK_PIXELS = """
            uniform sampler2D picture;
            varying vec2 place;
            void main() {
                gl_FragColor = vec4(encodable(texture2D(picture, place).rgb * 0.6), 1.0);
            }
        """
    }
}
