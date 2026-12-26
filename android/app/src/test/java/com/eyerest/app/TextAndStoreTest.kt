package com.eyerest.app

import com.eyerest.app.engine.*
import org.junit.Assert.*
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File
import java.time.OffsetDateTime

class TextAndStoreTest {
    @get:Rule val folder = TemporaryFolder()
    private val at = OffsetDateTime.parse("2026-12-24T19:12:28.599+05:00")
    private fun ms(s: Double) = (s * 1000).toLong()

    @Test fun timeTexts() {
        for ((s, text) in listOf(-5.0 to "0:00", 59.0 to "0:59", 60.0 to "1:00", 3599.0 to "59:59", 3599.5 to "1:00 h", 7199.0 to "1:59 h", 7919.0 to "2:11 h", 36300.0 to "10:05 h", 90000.0 to "25:00 h"))
            assertEquals(text, TimeText.countdown(ms(s)))
        for ((s, text) in listOf(0.0 to "0", 59.0 to "59", 59.5 to "1:00", 3600.0 to "1:00 h")) assertEquals(text, TimeText.breakCountdown(ms(s)))
        for ((s, text) in listOf(-5.0 to "0 s", 59.9 to "59 s", 60.0 to "1 min", 3599.0 to "59 min", 5400.0 to "1:30 h", 363000.0 to "100:50 h")) assertEquals(text, TimeText.duration(ms(s)))
        for ((s, text) in listOf(60.0 to "1 minute", 3600.0 to "1 hour", 3660.0 to "1 hour 1 minute", 7919.0 to "2 hours 11 minutes")) assertEquals(text, TimeText.words(ms(s)))
        assertEquals(listOf("Eye break interval must be 1 min to 2:00 h."), Settings(eye = TypeSettings(true, 30, 50)).validate())
    }

    @Test fun everythingSurvivesSaving() {
        val store = Store(folder.root)
        val settings = Settings(eye = TypeSettings(false, 1800, 20), theme = ColorTheme.ROSE, holdInFullScreen = false, chimeEnabled = false, holdForApps = setOf("com.a", "org.b"))
        val state = EngineState(mapOf(BreakType.EYE to 1.5, BreakType.LONG to 0.0), mapOf(BreakType.EYE to PauseState(null), BreakType.MOVE to PauseState(at)), at)
        val events = listOf(ActiveRecord(at, 60), BreakRecord(at, BreakType.MOVE, BreakOutcome.PARTIAL, BreakSource.AWAY, 200, 300), SnoozeRecord(at, BreakType.LONG))
        store.saveSettings(settings)
        store.saveState(state)
        events.forEach(store::append)
        Store(folder.root).run {
            assertEquals(settings, loadSettings())
            assertEquals(state, loadState())
            assertEquals(events, loadHistory())
            deleteHistory()
            assertTrue(loadHistory().isEmpty())
        }
    }

    @Test fun readsWhatTheDesktopWrites() {
        file("events.jsonl", """{"kind":"break","type":"eye","outcome":"full","source":"scheduled","elapsedSeconds":10,"lengthSeconds":10,"at":"2026-12-24T19:12:28.5999685+05:00"}
            |not json
            |{"kind":"active","seconds":-1,"at":"2026-12-24T19:12:28+05:00"}
            |{"kind":"active","seconds":31,"at":"2026-12-24T19:12:20+05:00"}""".trimMargin())
        val store = Store(folder.root)
        store.append(SnoozeRecord(at.plusDays(1), BreakType.EYE)) // the file does not end with a new line
        val h = store.loadHistory()
        assertEquals(listOf(31, 10, BreakType.EYE), listOf((h[0] as ActiveRecord).seconds, (h[1] as BreakRecord).elapsedSeconds, (h[2] as SnoozeRecord).type))
        file("settings.json", """{"eye":{"enabled":true,"intervalSeconds":1200,"lengthSeconds":10},"move":{"enabled":true,"intervalSeconds":3600,"lengthSeconds":60},"long":{"enabled":true,"intervalSeconds":9000,"lengthSeconds":300},"startWithWindows":true,"holdInFullScreen":false,"holdForApps":[],"shortcut":"ctrlAltR"}""")
        assertEquals(Settings().copy(eye = TypeSettings(true, 1200, 10), move = TypeSettings(true, 3600, 60), long = TypeSettings(true, 9000, 300), holdInFullScreen = false), store.loadSettings())
    }

    @Test fun damagedFilesAreSetAside() {
        for (bad in listOf("", "{", "[]", "{}", """{"eye":{"enabled":true,"intervalSeconds":1,"lengthSeconds":10}}""")) {
            file("settings.json", bad)
            assertEquals(Settings(), Store(folder.root).loadSettings())
            assertFalse(File(folder.root, "settings.json").exists())
        }
        file("state.json", """{"activeSeconds":{"eye":-1},"pauses":{}}""")
        assertNull(Store(folder.root).loadState())
        assertEquals(6, folder.root.listFiles()!!.count { ".corrupt-" in it.name })
    }

    private fun file(name: String, text: String) = File(folder.root, name).writeText(text)
}
