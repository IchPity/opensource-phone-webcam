package io.github.ichpity.phonewebcam.engine.camera

import android.graphics.Rect
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraMetadata
import android.hardware.camera2.CaptureRequest
import android.os.Build
import android.util.Range
import io.github.ichpity.phonewebcam.protocol.Focus
import kotlin.math.roundToInt

/** What can change while the camera is running. */
internal data class CameraControls(
    val fps: IntRange,
    val zoom: Double,
    val exposure: Double,
    val torch: Boolean,
    val focus: Focus,
)

/** Fills in requests for good live pictures, as far as the camera supports it. */
internal class CameraRequests(private val camera: CameraCharacteristics) {
    private val focusMode = listOf(
        CameraMetadata.CONTROL_AF_MODE_CONTINUOUS_VIDEO,
        CameraMetadata.CONTROL_AF_MODE_CONTINUOUS_PICTURE,
        CameraMetadata.CONTROL_AF_MODE_AUTO,
    ).firstOrNull { camera.offers(CameraCharacteristics.CONTROL_AF_AVAILABLE_MODES, it) }

    /** Whether the distance changes by itself, so that there is something to lock. */
    val focusesByItself = focusMode != null && focusMode != CameraMetadata.CONTROL_AF_MODE_AUTO

    fun fill(request: CaptureRequest.Builder, controls: CameraControls) = with(request) {
        set(CaptureRequest.CONTROL_AE_TARGET_FPS_RANGE, Range(controls.fps.first, controls.fps.last))
        if (focusMode != null) set(CaptureRequest.CONTROL_AF_MODE, focusMode)
        set(CaptureRequest.FLASH_MODE, if (controls.torch) CameraMetadata.FLASH_MODE_TORCH else CameraMetadata.FLASH_MODE_OFF)
        exposureSteps(controls.exposure)?.let { set(CaptureRequest.CONTROL_AE_EXPOSURE_COMPENSATION, it) }
        zoom(controls.zoom)

        // Electronic stabilization holds pictures back to look ahead. The optical one works without delay.
        set(CaptureRequest.CONTROL_VIDEO_STABILIZATION_MODE, CameraMetadata.CONTROL_VIDEO_STABILIZATION_MODE_OFF)
        setIfOffered(
            CaptureRequest.LENS_OPTICAL_STABILIZATION_MODE, CameraMetadata.LENS_OPTICAL_STABILIZATION_MODE_ON,
            CameraCharacteristics.LENS_INFO_AVAILABLE_OPTICAL_STABILIZATION,
        )
        setIfOffered(
            CaptureRequest.NOISE_REDUCTION_MODE, CameraMetadata.NOISE_REDUCTION_MODE_FAST,
            CameraCharacteristics.NOISE_REDUCTION_AVAILABLE_NOISE_REDUCTION_MODES,
        )
        setIfOffered(CaptureRequest.EDGE_MODE, CameraMetadata.EDGE_MODE_FAST, CameraCharacteristics.EDGE_AVAILABLE_EDGE_MODES)
        if (Build.VERSION.SDK_INT >= 31) {
            // The system must not turn the pictures, that is done later.
            setIfOffered(
                CaptureRequest.SCALER_ROTATE_AND_CROP, CameraMetadata.SCALER_ROTATE_AND_CROP_NONE,
                CameraCharacteristics.SCALER_AVAILABLE_ROTATE_AND_CROP_MODES,
            )
        }
    }

    private fun CaptureRequest.Builder.zoom(zoom: Double) {
        if (Build.VERSION.SDK_INT >= 30 && camera[CameraCharacteristics.CONTROL_ZOOM_RATIO_RANGE] != null) {
            set(CaptureRequest.CONTROL_ZOOM_RATIO, zoom.toFloat())
            return
        }
        val sensor = camera[CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE] ?: return
        val width = (sensor.width() / zoom).roundToInt()
        val height = (sensor.height() / zoom).roundToInt()
        val left = (sensor.width() - width) / 2
        val top = (sensor.height() - height) / 2
        set(CaptureRequest.SCALER_CROP_REGION, Rect(left, top, left + width, top + height))
    }

    private fun exposureSteps(exposure: Double): Int? {
        val step = camera[CameraCharacteristics.CONTROL_AE_COMPENSATION_STEP]?.toDouble() ?: return null
        val range = camera[CameraCharacteristics.CONTROL_AE_COMPENSATION_RANGE] ?: return null
        return if (step > 0) range.clamp((exposure / step).roundToInt()) else null
    }

    private fun CaptureRequest.Builder.setIfOffered(key: CaptureRequest.Key<Int>, mode: Int, modes: CameraCharacteristics.Key<IntArray>) {
        if (camera.offers(modes, mode)) set(key, mode)
    }

    private fun CameraCharacteristics.offers(modes: CameraCharacteristics.Key<IntArray>, mode: Int) = this[modes]?.contains(mode) == true
}
