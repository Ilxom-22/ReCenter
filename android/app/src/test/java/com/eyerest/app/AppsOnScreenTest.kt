package com.eyerest.app

import com.eyerest.app.AppsOnScreen.Companion.CLOSED
import com.eyerest.app.AppsOnScreen.Companion.OPENED
import com.eyerest.app.AppsOnScreen.Companion.SCREEN_OFF
import org.junit.Assert.assertEquals
import org.junit.Test

class AppsOnScreenTest {
    private val screen = AppsOnScreen().apply { home = "home" }
    private fun open(app: String, name: String = "main") = screen.onEvent(OPENED, app, name)
    private fun close(app: String, name: String = "main") = screen.onEvent(CLOSED, app, name)

    @Test fun followsTheAppInFront() {
        open("a"); close("a"); open("b")
        assertEquals(setOf("b"), screen.apps)
        close("b"); open("b", "second") // another screen of the same app
        assertEquals(setOf("b"), screen.apps)
        close("b", "second"); open("home")
        assertEquals(setOf("home"), screen.apps)
    }

    @Test fun splitScreenShowsTwo() {
        open("a"); open("b")
        assertEquals(setOf("a", "b"), screen.apps)
        close("a")
        assertEquals(setOf("b"), screen.apps)
    }

    @Test fun crashAndScreenOffLeaveNothingBehind() {
        open("a"); open("home")
        assertEquals(setOf("home"), screen.apps)
        close("home"); open("a"); screen.onEvent(SCREEN_OFF, "android", null)
        assertEquals(emptySet<String>(), screen.apps)
    }

    @Test fun readingTheSameNotesTwiceChangesNothing() {
        repeat(2) { open("a"); close("a"); open("home"); close("home"); open("b") }
        assertEquals(setOf("b"), screen.apps)
    }
}
