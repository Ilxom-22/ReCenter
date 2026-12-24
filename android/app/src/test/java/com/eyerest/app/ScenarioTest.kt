package com.eyerest.app

import com.eyerest.app.engine.*
import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import org.junit.runner.RunWith
import org.junit.runners.Parameterized
import java.io.File
import java.time.OffsetDateTime

/** Runs every scenario of spec/scenarios (format in its README.md), as one tick and as one-second ticks. */
@RunWith(Parameterized::class)
class ScenarioTest(private val name: String, private val scenario: JSONObject, private val oneSecond: Boolean) {
    private val records = ArrayList<HistoryEvent>()
    private val closed = ArrayList<Boolean>()
    private var settings = Settings()
    private lateinit var engine: BreakEngine
    private var now = OffsetDateTime.parse(scenario.getString("start"))
    private var active = 0

    @Test
    fun run() {
        scenario.optJSONObject("settings")?.let(::override)
        create(scenario.optJSONObject("saved")?.let(::state))
        var checksEvents = false
        scenario.getJSONArray("steps").objects().forEachIndexed { i, step ->
            apply(step)
            step.optJSONObject("expect")?.let {
                checksEvents = checksEvents || it.has("events")
                check(it, "$name, step ${i + 1} $step")
            }
        }
        if (checksEvents) assertTrue("unchecked $records", records.isEmpty())
    }

    private fun apply(step: JSONObject) {
        val type = if (step.has("type")) type(step.getString("type")) else null
        fun ms(key: String = "seconds") = (step.getDouble(key) * 1000).toLong()
        when (val what = step.getString("do")) {
            "advance" -> advance(ms())
            "away" -> { now = now.plusMs(ms()); engine.returnFromAway(ms(), now) }
            "restart" -> { val s = engine.exportState(now); now = now.plusMs(ms("offSeconds")); create(s) }
            "start" -> engine.startBreak(type!!, now)
            "skip" -> engine.skip(now)
            "snooze" -> engine.snooze(now)
            "pause" -> engine.pause(type, PauseKind.entries.first { it.name.replace("_", "").equals(step.getString("kind"), true) }, now)
            "resume" -> engine.resume(type)
            "busy" -> engine.setBusy(step.getBoolean("on"))
            "typing" -> engine.setTyping(step.getBoolean("on"))
            "updateSettings" -> { override(step.getJSONObject("settings")); engine.updateSettings(settings) }
            "shiftClock" -> now = now.plusMs(ms())
            "setClock" -> now = OffsetDateTime.parse(step.getString("to"))
            "check" -> Unit
            else -> fail("unknown step $what")
        }
    }

    private fun advance(total: Long) {
        var left = total
        do {
            val delta = if (oneSecond) minOf(1000, left) else left
            left -= delta
            now = now.plusMs(delta)
            engine.tick(delta, now)
        } while (left > 0)
    }

    private fun create(saved: EngineState?) {
        engine = BreakEngine(settings, saved, now)
        engine.onClosed = { closed += it }
        engine.onRecorded = { if (it is ActiveRecord) active += it.seconds else records += it }
    }

    private fun override(o: JSONObject) {
        for (key in o.keys()) {
            val (old, v) = settings.of(type(key)) to o.getJSONObject(key)
            settings = settings.with(type(key), TypeSettings(
                v.optBoolean("enabled", old.enabled), v.optInt("intervalSeconds", old.intervalSeconds), v.optInt("lengthSeconds", old.lengthSeconds)))
        }
        assertEquals(emptyList<String>(), settings.validate())
    }

    private fun state(o: JSONObject) = EngineState(
        o.optJSONObject("activeSeconds")?.let { a -> a.keyList().associate { type(it) to a.getDouble(it) } } ?: emptyMap(),
        o.optJSONObject("pauses")?.let { p -> p.keyList().associate { type(it) to PauseState(p.getJSONObject(it).time("until")) } } ?: emptyMap(),
        o.time("lastHeartbeat"))

    private fun check(expect: JSONObject, at: String) {
        val s = engine.snapshot()
        for (key in expect.keys()) {
            val want = expect.get(key)
            val where = "$at: $key"
            when (key) {
                "current" -> match(want, s.current?.let { mapOf("type" to it.type.text, "source" to it.source.text, "elapsedSeconds" to it.elapsed / 1000.0, "lengthSeconds" to it.length / 1000.0) }, where)
                "next" -> match(want, s.next?.let { mapOf("type" to it.type.text, "inSeconds" to it.inMs / 1000.0) }, where)
                "snoozed" -> match(want, s.snoozed?.let { mapOf("type" to it.type.text, "remainingSeconds" to it.inMs / 1000.0) }, where)
                "remaining" -> match(want, s.types.associate { it.type.text to it.remaining?.let { r -> r / 1000.0 } }, where)
                "paused" -> match(want, s.types.associate { it.type.text to (it.pause != null) }, where)
                "pausedUntil" -> (want as JSONObject).let { w -> w.keyList().forEach {
                    assertTrue(where, OffsetDateTime.parse(w.getString(it)).isEqual(s.types[type(it).ordinal].pause!!.until)) } }
                "held" -> match(want, s.held, where)
                "typing" -> match(want, s.typing, where)
                "events" -> {
                    val list = (want as JSONArray).objects()
                    assertEquals("$where: got $records", list.size, records.size)
                    list.zip(records).forEach { (w, r) -> match(w, when (r) {
                        is BreakRecord -> mapOf("kind" to "break", "type" to r.type.text, "outcome" to r.outcome.text, "source" to r.source.text, "elapsedSeconds" to r.elapsedSeconds, "lengthSeconds" to r.lengthSeconds)
                        else -> mapOf("kind" to "snooze", "type" to (r as SnoozeRecord).type.text)
                    }, where) }
                    records.clear()
                }
                "closed" -> { assertEquals(where, (want as JSONArray).let { w -> List(w.length()) { i -> w.getBoolean(i) } }, closed); closed.clear() }
                "activeSeconds" -> match(want, active, where)
                else -> fail("$where: unknown expectation")
            }
        }
    }

    private fun match(want: Any, got: Any?, at: String) {
        when (want) {
            JSONObject.NULL -> assertNull(at, got)
            is JSONObject -> {
                assertTrue("$at: got $got", got is Map<*, *>)
                for (k in want.keys()) { assertTrue("$at.$k", (got as Map<*, *>).containsKey(k)); match(want.get(k), got[k], "$at.$k") }
            }
            is Number -> assertEquals(at, want.toDouble(), (got as Number?)?.toDouble() ?: Double.NaN, 1e-9)
            else -> assertEquals(at, want, got)
        }
    }

    companion object {
        private val Enum<*>.text get() = name.lowercase()
        private fun type(name: String) = BreakType.valueOf(name.uppercase())
        private fun OffsetDateTime.plusMs(ms: Long) = plusNanos(ms * 1_000_000)
        private fun JSONObject.keyList() = keys().asSequence().toList()
        private fun JSONArray.objects() = (0 until length()).map(::getJSONObject)
        private fun JSONObject.time(key: String) = if (isNull(key)) null else OffsetDateTime.parse(getString(key))

        @JvmStatic
        @Parameterized.Parameters(name = "{0} {2}")
        fun scenarios(): List<Array<Any>> = File("../../spec/scenarios").listFiles { f -> f.extension == "json" }!!.sorted().flatMap { file ->
            JSONObject(file.readText()).getJSONArray("scenarios").objects().flatMap { s ->
                listOf(false, true).map { arrayOf<Any>("${file.name}: ${s.getString("name")}", s, it) }
            }
        }.also { check(it.size > 200) { "only ${it.size} scenarios found" } }
    }
}
