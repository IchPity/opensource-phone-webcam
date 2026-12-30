package io.github.ichpity.phonewebcam.engine.camera

import android.graphics.SurfaceTexture
import android.hardware.camera2.CameraAccessException
import android.hardware.camera2.CameraCharacteristics
import android.hardware.camera2.CameraManager
import android.hardware.camera2.CameraMetadata
import android.os.Build
import android.util.Log
import io.github.ichpity.phonewebcam.engine.server.TAG
import io.github.ichpity.phonewebcam.protocol.ExposureRange
import io.github.ichpity.phonewebcam.protocol.Facing
import io.github.ichpity.phonewebcam.protocol.PictureSize
import io.github.ichpity.phonewebcam.protocol.ZoomRange
import kotlin.math.hypot

/** Reads what the cameras of this phone say about themselves. Those that cannot take normal pictures are left out. */
internal fun readLenses(manager: CameraManager): List<Lens> = try {
    manager.cameraIdList.flatMap { id ->
        val characteristics = manager.getCameraCharacteristics(id)
        val single = if (Build.VERSION.SDK_INT >= 29) characteristics.physicalCameraIds else emptySet()
        listOfNotNull(readLens(id, null, characteristics)) +
            single.mapNotNull { readLens(id, it, manager.getCameraCharacteristics(it)) }
    }
} catch (e: CameraAccessException) {
    Log.w(TAG, "Cannot read the cameras: ${e.message}")
    emptyList()
} catch (e: IllegalArgumentException) {
    // A camera was unplugged in the meantime.
    Log.w(TAG, "Cannot read a camera: ${e.message}")
    emptyList()
}

private fun readLens(id: String, physicalId: String?, characteristics: CameraCharacteristics): Lens? {
    if (!characteristics.takesNormalPictures) return null
    val sensor = characteristics[CameraCharacteristics.SENSOR_INFO_ACTIVE_ARRAY_SIZE] ?: return null
    val streams = characteristics[CameraCharacteristics.SCALER_STREAM_CONFIGURATION_MAP] ?: return null
    val sizes = streams.getOutputSizes(SurfaceTexture::class.java).orEmpty().associate {
        PictureSize(it.width, it.height) to streams.getOutputMinFrameDuration(SurfaceTexture::class.java, it)
    }
    return Lens(
        id = id,
        physicalId = physicalId,
        facing = when (characteristics[CameraCharacteristics.LENS_FACING]) {
            CameraMetadata.LENS_FACING_FRONT -> Facing.FRONT
            CameraMetadata.LENS_FACING_BACK -> Facing.BACK
            else -> Facing.EXTERNAL
        },
        sensorOrientation = characteristics[CameraCharacteristics.SENSOR_ORIENTATION] ?: 0,
        usesBootTime = characteristics[CameraCharacteristics.SENSOR_INFO_TIMESTAMP_SOURCE] ==
            CameraMetadata.SENSOR_INFO_TIMESTAMP_SOURCE_REALTIME,
        sensor = PictureSize(sensor.width(), sensor.height()),
        focalLength = characteristics.focalLength(),
        zoom = if (physicalId == null) characteristics.zoomRange() else ZoomRange(1.0, 1.0),
        exposure = characteristics.exposureRange(),
        torch = characteristics[CameraCharacteristics.FLASH_INFO_AVAILABLE] == true,
        sizes = sizes,
        fpsRanges = characteristics[CameraCharacteristics.CONTROL_AE_AVAILABLE_TARGET_FPS_RANGES].orEmpty().map { it.lower..it.upper },
    )
}

/** Not true for helpers of other cameras, which measure depth or see no colors. */
private val CameraCharacteristics.takesNormalPictures: Boolean
    get() {
        val capabilities = this[CameraCharacteristics.REQUEST_AVAILABLE_CAPABILITIES] ?: return false
        val colors = this[CameraCharacteristics.SENSOR_INFO_COLOR_FILTER_ARRANGEMENT]
        return CameraMetadata.REQUEST_AVAILABLE_CAPABILITIES_BACKWARD_COMPATIBLE in capabilities &&
            CameraMetadata.REQUEST_AVAILABLE_CAPABILITIES_MONOCHROME !in capabilities &&
            CameraMetadata.REQUEST_AVAILABLE_CAPABILITIES_SECURE_IMAGE_DATA !in capabilities &&
            colors != CameraMetadata.SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_MONO &&
            colors != CameraMetadata.SENSOR_INFO_COLOR_FILTER_ARRANGEMENT_NIR
    }

private fun CameraCharacteristics.focalLength(): Double {
    val focalLength = this[CameraCharacteristics.LENS_INFO_AVAILABLE_FOCAL_LENGTHS]?.firstOrNull() ?: return 0.0
    val sensor = this[CameraCharacteristics.SENSOR_INFO_PHYSICAL_SIZE] ?: return 0.0
    val diagonal = hypot(sensor.width.toDouble(), sensor.height.toDouble())
    return if (diagonal > 0) focalLength * FULL_FRAME_DIAGONAL / diagonal else 0.0
}

private const val FULL_FRAME_DIAGONAL = 43.27

private fun CameraCharacteristics.zoomRange(): ZoomRange {
    val range = if (Build.VERSION.SDK_INT >= 30) this[CameraCharacteristics.CONTROL_ZOOM_RATIO_RANGE] else null
    val min = range?.lower ?: 1f
    val max = range?.upper ?: this[CameraCharacteristics.SCALER_AVAILABLE_MAX_DIGITAL_ZOOM] ?: 1f
    return ZoomRange(min.toDouble(), max.coerceIn(1f, HIGHEST_USEFUL_ZOOM).toDouble())
}

private const val HIGHEST_USEFUL_ZOOM = 10f

private fun CameraCharacteristics.exposureRange(): ExposureRange {
    val steps = this[CameraCharacteristics.CONTROL_AE_COMPENSATION_RANGE]
    val step = this[CameraCharacteristics.CONTROL_AE_COMPENSATION_STEP]?.toDouble() ?: 0.0
    if (steps == null || steps.lower == steps.upper || step == 0.0) return ExposureRange(0.0, 0.0, 0.0)
    return ExposureRange(steps.lower * step, steps.upper * step, step)
}
