package io.github.ichpity.phonewebcam.engine.microphone

import android.annotation.SuppressLint
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioRecord
import android.media.AudioRecordingConfiguration
import android.media.AudioTimestamp
import android.media.MediaRecorder
import android.media.MicrophoneDirection
import android.os.Build
import androidx.annotation.RequiresApi
import io.github.ichpity.phonewebcam.protocol.Facing
import java.io.IOException

/**
 * The microphone of the phone. Needs the permission RECORD_AUDIO.
 *
 * It uses the source for camcorders, because that is what the phone is here: somebody speaks at arm's length on the
 * side of the camera. The source for calls is made for an ear at the phone and would remove an echo that cannot
 * happen, because the phone plays nothing. Programs on the PC clean up the voice themselves.
 *
 * @throws IOException if it cannot be opened
 */
@SuppressLint("MissingPermission")
internal class PhoneMicrophone : SoundSource {
    private val record: AudioRecord

    /** Also true while the user blocks the microphone for all apps. Before Android 10 nobody tells. */
    @Volatile
    override var isSilenced = false
        private set

    private val watcher = if (Build.VERSION.SDK_INT >= 29) Watcher() else null

    init {
        val format = AudioFormat.Builder()
            .setSampleRate(SAMPLE_RATE)
            .setChannelMask(AudioFormat.CHANNEL_IN_MONO)
            .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
            .build()
        val least = AudioRecord.getMinBufferSize(SAMPLE_RATE, AudioFormat.CHANNEL_IN_MONO, AudioFormat.ENCODING_PCM_16BIT)
        record = try {
            AudioRecord.Builder()
                .setAudioSource(MediaRecorder.AudioSource.CAMCORDER)
                .setAudioFormat(format)
                .setBufferSizeInBytes(maxOf(least, BUFFER_BYTES))
                .build()
        } catch (e: UnsupportedOperationException) {
            throw IOException("No microphone", e)
        } catch (e: IllegalArgumentException) {
            throw IOException("No microphone", e)
        }
        try {
            if (Build.VERSION.SDK_INT >= 29) record.registerAudioRecordingCallback(Runnable::run, watcher!!)
            record.startRecording()
            if (record.recordingState != AudioRecord.RECORDSTATE_RECORDING) throw IOException("The microphone does not start")
        } catch (e: IllegalStateException) {
            close()
            throw IOException("The microphone does not start", e)
        } catch (e: IOException) {
            close()
            throw e
        }
    }

    @RequiresApi(29)
    private inner class Watcher : AudioManager.AudioRecordingCallback() {
        override fun onRecordingConfigChanged(configurations: List<AudioRecordingConfiguration>) {
            isSilenced = configurations.any { it.isClientSilenced }
        }
    }

    override fun read(samples: ShortArray) {
        var filled = 0
        while (filled < samples.size) {
            val count = record.read(samples, filled, samples.size - filled)
            if (count <= 0) throw IOException("The microphone is gone ($count)")
            filled += count
        }
    }

    override fun stamp(): SoundStamp? {
        val stamp = AudioTimestamp()
        val result = record.getTimestamp(stamp, AudioTimestamp.TIMEBASE_BOOTTIME)
        return if (result == AudioRecord.SUCCESS) SoundStamp(stamp.framePosition, stamp.nanoTime) else null
    }

    override fun turnTo(side: Facing) {
        if (Build.VERSION.SDK_INT < 29) return
        record.setPreferredMicrophoneDirection(
            when (side) {
                Facing.FRONT -> MicrophoneDirection.MIC_DIRECTION_TOWARDS_USER
                Facing.BACK -> MicrophoneDirection.MIC_DIRECTION_AWAY_FROM_USER
                Facing.EXTERNAL -> MicrophoneDirection.MIC_DIRECTION_UNSPECIFIED
            },
        )
    }

    override fun close() {
        if (Build.VERSION.SDK_INT >= 29) record.unregisterAudioRecordingCallback(watcher!!)
        record.release()
    }

    private companion object {
        /** Half a second, in case the phone is busy. The sound is still fetched as soon as it is there. */
        const val BUFFER_BYTES = SAMPLE_RATE / 2 * Short.SIZE_BYTES
    }
}
