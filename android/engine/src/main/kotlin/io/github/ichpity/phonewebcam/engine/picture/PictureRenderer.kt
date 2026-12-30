package io.github.ichpity.phonewebcam.engine.picture

import android.opengl.GLES20
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.Placement
import kotlin.math.PI
import kotlin.math.abs
import kotlin.math.ceil
import kotlin.math.cos
import kotlin.math.min
import kotlin.math.roundToInt
import kotlin.math.sin

/** Draws the raw camera picture turned, scaled, mirrored and framed. Belongs to the thread of the current context. */
internal class PictureRenderer {
    /** All of them from the start, because creating one while the picture turns would make it stutter. */
    private val cameraPrograms = List(MAX_SAMPLES) {
        GlProgram(CAMERA_VERTICES, "#extension GL_OES_EGL_image_external : require\n#define SAMPLES ${it + 1}\n$FOR_BT601$CAMERA_PIXELS")
    }
    private val background = lazy { BlurredBackground() }

    /**
     * Has to be called once for every camera picture, before it is drawn.
     *
     * @param output size of the finished picture that [placement] refers to
     */
    fun prepare(input: CameraInput, placement: Placement, mirror: Boolean, output: PictureSize) {
        val scale = placement.backgroundScale ?: return
        background.value.render { width -> drawCamera(input, placement.rotation, scale, mirror, output, width, forBt601 = false) }
    }

    fun drawNothing() {
        GLES20.glClearColor(0f, 0f, 0f, 1f)
        GLES20.glClear(GLES20.GL_COLOR_BUFFER_BIT)
    }

    /**
     * Draws the finished picture into the current surface, as large as possible and with black bars if it has another shape.
     *
     * @param forBt601 see [PictureSink.usesBt601]
     */
    fun draw(input: CameraInput, placement: Placement, mirror: Boolean, output: PictureSize, surface: PictureSize, forBt601: Boolean) {
        drawNothing()
        val fit = min(surface.width.toDouble() / output.width, surface.height.toDouble() / output.height)
        val width = (output.width * fit).roundToInt()
        val height = (output.height * fit).roundToInt()
        GLES20.glViewport((surface.width - width) / 2, (surface.height - height) / 2, width, height)

        if (placement.backgroundScale != null) background.value.draw(forBt601)
        GLES20.glEnable(GLES20.GL_BLEND)
        GLES20.glBlendFuncSeparate(GLES20.GL_SRC_ALPHA, GLES20.GL_ONE_MINUS_SRC_ALPHA, GLES20.GL_ZERO, GLES20.GL_ONE)
        drawCamera(input, placement.rotation, placement.scale, mirror, output, width, forBt601)
        GLES20.glDisable(GLES20.GL_BLEND)
    }

    /** @param drawnWidth how many pixels the width of the output really gets */
    private fun drawCamera(
        input: CameraInput, rotation: Double, scale: Double, mirror: Boolean, output: PictureSize, drawnWidth: Int, forBt601: Boolean,
    ) {
        val c = cos(rotation * PI / 180)
        val s = sin(rotation * PI / 180)
        val right = output.width / 2.0 / scale * if (mirror) -1 else 1
        val up = output.height / 2.0 / scale
        val drawnScale = scale * drawnWidth / output.width

        // Making the picture smaller mixes several camera pixels into one, otherwise fine patterns would flicker.
        // Those further away count less, which works better than a plain average when the picture is turned.
        val shrink = 1 / drawnScale
        val samples = ceil(1.6 * shrink - 0.65).toInt().coerceIn(1, MAX_SAMPLES)
        val step = minOf(1.0, 1.6 * shrink / (samples + 1), 3 * (shrink - 1)).coerceAtLeast(0.0)
        val weights = DoubleArray(samples) { 1 - abs(it - (samples - 1) / 2.0) * step / (1.15 * shrink) }.let { all ->
            FloatArray(samples) { (all[it] / all.sum()).toFloat() }
        }

        val size = input.view.size
        val area = input.area()
        input.bind()
        cameraPrograms[samples - 1].run {
            use()
            // The y axis points up in OpenGL and down in the picture.
            setMatrix("toCamera", floats(right * c, -right * s, -up * s, -up * c))
            setMatrix("steps", floats(step * c, -step * s, step * s, step * c))
            set("halfSize", size.width / 2f, size.height / 2f)
            set("areaCenter", area.centerX, area.centerY)
            set("areaPerPixel", area.width / size.width, area.height / size.height)
            set("scale", drawnScale.toFloat())
            set("weights", weights)
            set("bt601", if (forBt601) 1f else 0f)
            draw()
        }
    }

    private fun floats(vararg values: Double) = FloatArray(values.size) { values[it].toFloat() }

    companion object {
        private const val MAX_SAMPLES = 4

        /**
         * GLSL for encoders that calculate with BT.601 although the stream is BT.709: changes the colors so that they
         * are right again after decoding.
         */
        const val FOR_BT601 = """
            precision highp float;
            uniform float bt601;
            vec3 encodable(vec3 color) {
                float y = dot(color, vec3(0.2126, 0.7152, 0.0722));
                float r = color.r - y;
                float b = color.b - y;
                return mix(color, y + vec3(0.8903 * r, -0.4535 * r - 0.1855 * b, 0.9549 * b), bt601);
            }
        """

        private const val CAMERA_VERTICES = """
            attribute vec2 corner;
            uniform mat2 toCamera;
            // In camera pixels from the center of the picture, to the right and down.
            varying vec2 position;
            void main() {
                position = toCamera * corner;
                gl_Position = vec4(corner, 0.0, 1.0);
            }
        """

        private const val CAMERA_PIXELS = """
            uniform samplerExternalOES camera;
            uniform mat2 steps;
            uniform vec2 halfSize;
            uniform vec2 areaCenter;
            uniform vec2 areaPerPixel;
            uniform float scale;
            uniform float weights[SAMPLES];
            varying vec2 position;

            void main() {
                vec3 sum = vec3(0.0);
                for (int y = 0; y < SAMPLES; y++) {
                    for (int x = 0; x < SAMPLES; x++) {
                        vec2 offset = vec2(float(x), float(y)) - 0.5 * float(SAMPLES - 1);
                        vec2 pixel = clamp(position + steps * offset, 0.5 - halfSize, halfSize - 0.5);
                        sum += texture2D(camera, areaCenter + pixel * areaPerPixel).rgb * weights[x] * weights[y];
                    }
                }
                // Smooth edges where the picture ends inside of the output.
                vec2 inside = clamp((halfSize - abs(position)) * scale + 0.5, 0.0, 1.0);
                gl_FragColor = vec4(encodable(sum), inside.x * inside.y);
            }
        """
    }
}
