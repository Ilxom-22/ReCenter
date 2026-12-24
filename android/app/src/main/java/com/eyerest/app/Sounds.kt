package com.eyerest.app

import android.content.Context
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTrack
import kotlin.math.PI
import kotlin.math.exp
import kotlin.math.min
import kotlin.math.sin

/** Two soft notes, the desktop's chime. Follows the phone's notification volume, so silent mode silences it. */
class Chime {
    private var track: AudioTrack? = null

    fun play() {
        try {
            val sound = track ?: create().also { track = it }
            sound.stop()
            sound.reloadStaticData()
            sound.play()
        } catch (_: RuntimeException) {
            track = null // a missing or busy sound device must never disturb the break
        }
    }

    private fun create(): AudioTrack {
        val wave = wave()
        val sound = AudioTrack.Builder()
            .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION).setContentType(AudioAttributes.CONTENT_TYPE_SONIFICATION).build())
            .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(RATE).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build())
            .setTransferMode(AudioTrack.MODE_STATIC).setBufferSizeInBytes(wave.size * 2).build()
        sound.write(wave, 0, wave.size)
        return sound
    }

    private fun wave(): ShortArray {
        val samples = FloatArray(RATE * 7 / 10)
        fun note(hz: Double, start: Int) {
            for (i in start until samples.size) {
                val t = (i - start) / RATE.toDouble()
                val tail = min(1.0, (samples.size - i) / (RATE * 0.05)) // no click at the end
                samples[i] += (0.3 * min(1.0, t / 0.02) * tail * exp(-t * 6) * sin(2 * PI * hz * t)).toFloat()
            }
        }
        note(659.25, 0)
        note(880.0, RATE / 6)
        return ShortArray(samples.size) { (samples[it].coerceIn(-1f, 1f) * Short.MAX_VALUE).toInt().toShort() }
    }

    private companion object { const val RATE = 22050 }
}

/** T15. Asks Android for the sound for a while: players pause, and continue when it is given back. */
class MediaPause(context: Context) {
    private val audio = context.getSystemService(AudioManager::class.java)
    private var held: AudioFocusRequest? = null

    fun pause() {
        if (held != null || !audio.isMusicActive) return
        val request = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN_TRANSIENT)
            .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).build())
            .setOnAudioFocusChangeListener { if (it == AudioManager.AUDIOFOCUS_LOSS) held = null } // the user started something else
            .build()
        if (audio.requestAudioFocus(request) == AudioManager.AUDIOFOCUS_REQUEST_GRANTED) held = request
    }

    fun resume() {
        held?.let(audio::abandonAudioFocusRequest)
        held = null
    }
}
