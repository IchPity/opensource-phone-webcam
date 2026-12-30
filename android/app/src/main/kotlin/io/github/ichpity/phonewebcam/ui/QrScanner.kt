package io.github.ichpity.phonewebcam.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.ImageFormat
import android.hardware.camera2.CameraAccessException
import android.hardware.camera2.CameraCaptureSession
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraDevice
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CaptureRequest
import android.media.ImageReader
import android.os.Handler
import android.os.HandlerThread
import android.os.Looper
import android.util.Size
import android.view.Surface
import com.google.zxing.BinaryBitmap
import com.google.zxing.PlanarYUVLuminanceSource
import com.google.zxing.ReaderException
import com.google.zxing.common.HybridBinarizer
import com.google.zxing.qrcode.QRCodeReader
import java.nio.ByteBuffer
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import kotlin.math.abs

/** A camera that can look for QR codes. The webcam itself must not use a camera at the same time. */
class QrCamera private constructor(
    private val manager: CameraManager,
    private val id: String,
    /** Size of the camera picture, in the direction in which the sensor is built in. */
    val size: Size,
) {
    /**
     * Shows the camera picture on [preview] and reports every code that it sees. Both callbacks come on the main
     * thread. Closing returns after the camera has let go of the surface.
     */
    @SuppressLint("MissingPermission") // The webcam is on, which needs the same permission.
    fun open(preview: Surface, onCode: (String) -> Unit, onFailure: () -> Unit): AutoCloseable =
        QrSession(size, preview, onCode, onFailure).also { session ->
            if (!cameraWorks { manager.openCamera(id, session.callback, session.handler) }) session.notOpened()
        }

    companion object {
        /** Sharp enough for a code on a screen, and small enough to look at many pictures per second. */
        private const val WANTED_WIDTH = 1280

        /** The camera on the back, or any other one. Null if there is none that can be used. */
        fun find(context: Context): QrCamera? {
            val manager = context.getSystemService(CameraManager::class.java)
            var found: QrCamera? = null
            cameraWorks {
                val cameras = manager.cameraIdList.map { it to manager.getCameraCharacteristics(it) }
                val (id, camera) = cameras.find { (_, camera) ->
                    camera[CameraCharacteristics.LENS_FACING] == CameraCharacteristics.LENS_FACING_BACK
                } ?: cameras.firstOrNull() ?: return null
                val size = camera[CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP]
                    ?.getOutputSizes(ImageFormat.YUV_420_888)
                    ?.filter { it.width * 9 == it.height * 16 }
                    ?.minByOrNull { abs(it.width - WANTED_WIDTH) }
                    ?: return null
                found = QrCamera(manager, id, size)
            }
            return found
        }
    }
}

/**
 * Whether Android did what [action] asks of the camera. At any moment another app can take the camera, somebody can
 * unplug it or forbid it, and each of these is a different exception.
 */
private inline fun cameraWorks(action: () -> Unit): Boolean = try {
    action()
    true
} catch (_: CameraAccessException) {
    false
} catch (_: SecurityException) {
    false
} catch (_: IllegalStateException) {
    false
} catch (_: IllegalArgumentException) {
    false
}

/** One use of the camera. Everything but [close] runs on the thread of [handler]. */
private class QrSession(
    size: Size,
    private val preview: Surface,
    private val onCode: (String) -> Unit,
    private val onFailure: () -> Unit,
) : AutoCloseable {
    private val thread = HandlerThread("QrSession").apply { start() }
    val handler = Handler(thread.looper)
    private val main = Handler(Looper.getMainLooper())
    private val images = ImageReader.newInstance(size.width, size.height, ImageFormat.YUV_420_888, 2)
    private val reader = QrReader()

    private var camera: CameraDevice? = null
    private var opening = true
    private var closed = false

    init {
        images.setOnImageAvailableListener({ lookForCode() }, handler)
    }

    private fun lookForCode() {
        images.acquireLatestImage()?.use { image ->
            val brightness = image.planes[0]
            val code = reader.read(brightness.buffer, brightness.rowStride, image.width, image.height)
            if (code != null) main.post { onCode(code) }
        }
    }

    val callback = object : CameraDevice.StateCallback() {
        override fun onOpened(device: CameraDevice) {
            opening = false
            camera = device
            if (closed) release() else show(device)
        }

        override fun onDisconnected(device: CameraDevice) = failed(device)

        override fun onError(device: CameraDevice, error: Int) = failed(device)

        private fun failed(device: CameraDevice) {
            opening = false
            camera = device
            if (closed) release() else fail()
        }
    }

    /** Android refused right away, so [callback] will not be called. */
    fun notOpened() {
        handler.post {
            opening = false
            fail()
        }
    }

    private fun fail() {
        main.post(onFailure)
    }

    @Suppress("DEPRECATION") // The replacement needs Android 9.
    private fun show(device: CameraDevice) {
        val works = cameraWorks {
            val request = device.createCaptureRequest(CameraDevice.TEMPLATE_PREVIEW).apply {
                addTarget(preview)
                addTarget(images.surface)
                set(CaptureRequest.CONTROL_AF_MODE, CaptureRequest.CONTROL_AF_MODE_CONTINUOUS_PICTURE)
            }.build()
            val started = object : CameraCaptureSession.StateCallback() {
                override fun onConfigured(session: CameraCaptureSession) {
                    if (!closed && !cameraWorks { session.setRepeatingRequest(request, null, handler) }) fail()
                }

                override fun onConfigureFailed(session: CameraCaptureSession) = fail()
            }
            device.createCaptureSession(listOf(preview, images.surface), started, handler)
        }
        if (!works) fail()
    }

    /** A camera that is still opening can only be closed afterwards, so the thread stays until then. */
    private fun release() {
        camera?.close()
        images.close()
        thread.quitSafely()
    }

    override fun close() {
        val done = CountDownLatch(1)
        handler.post {
            closed = true
            if (!opening) release()
            done.countDown()
        }
        done.await(2, TimeUnit.SECONDS)
        main.removeCallbacksAndMessages(null)
    }
}

/** Finds a QR code in the brightness of a picture, whichever way it is turned. */
class QrReader {
    private val reader = QRCodeReader()
    private var pixels = ByteArray(0)

    /** @param rowStride bytes from one line to the next, at least [width] */
    fun read(brightness: ByteBuffer, rowStride: Int, width: Int, height: Int): String? {
        if (pixels.size != rowStride * height) pixels = ByteArray(rowStride * height)
        // The last line may be shorter than the others.
        brightness.get(pixels, 0, minOf(brightness.remaining(), pixels.size))
        val picture = PlanarYUVLuminanceSource(pixels, rowStride, height, 0, 0, width, height, false)
        return try {
            reader.decode(BinaryBitmap(HybridBinarizer(picture))).text
        } catch (_: ReaderException) {
            null
        } catch (_: IndexOutOfBoundsException) {
            // A damaged code can lead ZXing outside of the picture.
            null
        }
    }
}
