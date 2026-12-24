package com.eyerest.app

import android.app.Activity
import android.content.Intent
import android.media.AudioAttributes
import android.media.AudioFocusRequest
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioTrack
import android.os.Bundle
import android.view.WindowInsets
import android.view.inputmethod.InputMethodManager
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.TextView

/** adb shell am start -n .../com.eyerest.app.OtherApp --es do full|bars|type|call|hangup|music */
class OtherApp : Activity() {
    private lateinit var status: TextView
    private lateinit var edit: EditText
    private var track: AudioTrack? = null
    private val audio by lazy { getSystemService(AudioManager::class.java) }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        status = TextView(this).apply { text = "other app"; textSize = 24f }
        edit = EditText(this)
        setContentView(LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(40, 300, 40, 40); addView(status); addView(edit) })
        act(intent)
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        act(intent)
    }

    private fun act(intent: Intent) {
        when (intent.getStringExtra("do")) {
            "full" -> window.decorView.post { window.insetsController?.hide(WindowInsets.Type.systemBars()) }
            "bars" -> window.insetsController?.show(WindowInsets.Type.systemBars())
            "type" -> edit.postDelayed({ edit.requestFocus(); getSystemService(InputMethodManager::class.java).showSoftInput(edit, 0) }, 500)
            "call" -> audio.mode = AudioManager.MODE_IN_COMMUNICATION
            "hangup" -> audio.mode = AudioManager.MODE_NORMAL
            "music" -> music()
        }
    }

    private fun music() {
        val media = AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_MEDIA).setContentType(AudioAttributes.CONTENT_TYPE_MUSIC).build()
        val samples = ShortArray(22050) { (Math.sin(it / 8.0) * 300).toInt().toShort() }
        val sound = AudioTrack.Builder().setAudioAttributes(media).setBufferSizeInBytes(samples.size * 2).setTransferMode(AudioTrack.MODE_STATIC)
            .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(22050).setChannelMask(AudioFormat.CHANNEL_OUT_MONO).build()).build()
        sound.write(samples, 0, samples.size)
        sound.setLoopPoints(0, samples.size, -1)
        track = sound
        audio.requestAudioFocus(AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN).setAudioAttributes(media).setOnAudioFocusChangeListener {
            if (it == AudioManager.AUDIOFOCUS_GAIN) { sound.play(); android.util.Log.i("OtherApp", "music plays") }
            else { sound.pause(); android.util.Log.i("OtherApp", "music paused $it") }
        }.build())
        sound.play()
        android.util.Log.i("OtherApp", "music plays")
    }
}
