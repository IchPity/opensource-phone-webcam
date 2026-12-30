package io.github.ichpity.phonewebcam.engine.picture

import android.opengl.EGL14
import android.opengl.EGLConfig
import android.opengl.EGLExt
import android.opengl.EGLSurface
import android.view.Surface
import io.github.ichpity.phonewebcam.protocol.PictureSize

/** An OpenGL ES 2 context that can draw to several surfaces. Belongs to the thread that creates it. */
internal class Egl : AutoCloseable {
    private val display = EGL14.eglGetDisplay(EGL14.EGL_DEFAULT_DISPLAY)
    private val config: EGLConfig
    private val context: android.opengl.EGLContext

    /** Keeps the context usable while there is nothing to draw to. */
    private val nowhere: EGLSurface

    init {
        val version = IntArray(2)
        check(EGL14.eglInitialize(display, version, 0, version, 1)) { "eglInitialize" }
        val attributes = intArrayOf(
            EGL14.EGL_RED_SIZE, 8,
            EGL14.EGL_GREEN_SIZE, 8,
            EGL14.EGL_BLUE_SIZE, 8,
            EGL14.EGL_ALPHA_SIZE, 8,
            EGL14.EGL_RENDERABLE_TYPE, EGL14.EGL_OPENGL_ES2_BIT,
            EGL14.EGL_SURFACE_TYPE, EGL14.EGL_WINDOW_BIT or EGL14.EGL_PBUFFER_BIT,
            EGLExt.EGL_RECORDABLE_ANDROID, 1,
            EGL14.EGL_NONE,
        )
        val configs = arrayOfNulls<EGLConfig>(1)
        val count = IntArray(1)
        check(EGL14.eglChooseConfig(display, attributes, 0, configs, 0, 1, count, 0) && count[0] > 0) { "eglChooseConfig" }
        config = configs[0]!!
        context = EGL14.eglCreateContext(
            display, config, EGL14.EGL_NO_CONTEXT, intArrayOf(EGL14.EGL_CONTEXT_CLIENT_VERSION, 2, EGL14.EGL_NONE), 0,
        )
        check(context != EGL14.EGL_NO_CONTEXT) { "eglCreateContext" }
        nowhere = EGL14.eglCreatePbufferSurface(
            display, config, intArrayOf(EGL14.EGL_WIDTH, 1, EGL14.EGL_HEIGHT, 1, EGL14.EGL_NONE), 0,
        )
        useNoSurface()
    }

    /** @throws IllegalStateException if the surface is no longer valid */
    fun createSurface(surface: Surface): EGLSurface {
        val result = try {
            EGL14.eglCreateWindowSurface(display, config, surface, intArrayOf(EGL14.EGL_NONE), 0)
        } catch (e: IllegalArgumentException) {
            throw IllegalStateException("eglCreateWindowSurface", e)
        }
        check(result != EGL14.EGL_NO_SURFACE) { "eglCreateWindowSurface" }
        return result
    }

    /** Returns false if the surface is gone. */
    fun use(surface: EGLSurface): Boolean = EGL14.eglMakeCurrent(display, surface, surface, context)

    /** Counts for the picture that is drawn next. */
    fun size(surface: EGLSurface): PictureSize {
        val size = IntArray(2)
        EGL14.eglQuerySurface(display, surface, EGL14.EGL_WIDTH, size, 0)
        EGL14.eglQuerySurface(display, surface, EGL14.EGL_HEIGHT, size, 1)
        return PictureSize(size[0], size[1])
    }

    fun useNoSurface() = check(use(nowhere)) { "eglMakeCurrent" }

    /** Never waits for the display, but replaces a picture that has not been shown yet. Counts for the used surface. */
    fun doNotWaitForDisplay() {
        EGL14.eglSwapInterval(display, 0)
    }

    /** Hands over the picture. Returns false if the surface is gone. */
    fun finishPicture(surface: EGLSurface, timeNs: Long): Boolean {
        EGLExt.eglPresentationTimeANDROID(display, surface, timeNs)
        return EGL14.eglSwapBuffers(display, surface)
    }

    fun destroy(surface: EGLSurface) {
        useNoSurface()
        EGL14.eglDestroySurface(display, surface)
    }

    override fun close() {
        EGL14.eglMakeCurrent(display, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_SURFACE, EGL14.EGL_NO_CONTEXT)
        EGL14.eglDestroySurface(display, nowhere)
        EGL14.eglDestroyContext(display, context)
        EGL14.eglReleaseThread()
    }
}
