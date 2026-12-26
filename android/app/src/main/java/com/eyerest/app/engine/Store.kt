package com.eyerest.app.engine

import org.json.JSONArray
import org.json.JSONException
import org.json.JSONObject
import java.io.File
import java.io.FileOutputStream
import java.io.IOException
import java.io.RandomAccessFile
import java.time.DateTimeException
import java.time.LocalDateTime
import java.time.OffsetDateTime
import java.time.format.DateTimeFormatter

/** settings.json, state.json and events.jsonl in one folder, in the desktop's formats.
 *  Loading never throws: damaged files are set aside and defaults used. Saving throws IOException. */
class Store(private val folder: File) {
    private val settingsFile = File(folder, "settings.json")
    private val stateFile = File(folder, "state.json")
    private val eventsFile = File(folder, "events.jsonl")

    init {
        folder.mkdirs()
    }

    fun loadSettings(): Settings = load(settingsFile) { readSettings(it).takeIf { s -> s.validate().isEmpty() } } ?: Settings()

    fun saveSettings(value: Settings) = replace(settingsFile, write(value))

    fun loadState(): EngineState? = load(stateFile, ::readState)

    fun saveState(value: EngineState) = replace(stateFile, write(value))

    /** Oldest first. Unreadable lines are skipped, the rest kept. */
    fun loadHistory(): List<HistoryEvent> {
        val events = ArrayList<HistoryEvent>()
        try {
            eventsFile.useLines { lines -> lines.forEach { line -> parse(line)?.let(events::add) } }
        } catch (_: IOException) {
            // Missing or unreadable: keep whatever was read.
        }
        val sorted = (1 until events.size).all { !events[it].at.isBefore(events[it - 1].at) }
        return if (sorted) events else events.sortedBy { it.at.toInstant() }
    }

    fun append(e: HistoryEvent) = RandomAccessFile(eventsFile, "rw").use { file ->
        val size = file.length()
        var line = write(e).toString() + "\n"
        if (size > 0) {
            file.seek(size - 1)
            if (file.read() != '\n'.code) line = "\n" + line // a line cut off by a crash
        }
        file.seek(size)
        file.write(line.toByteArray())
    }

    fun deleteHistory() {
        if (eventsFile.exists() && !eventsFile.delete()) throw IOException("could not delete")
    }

    private fun <T> load(file: File, read: (JSONObject) -> T?): T? {
        val text = try {
            file.readText()
        } catch (_: IOException) {
            return null
        }
        val value = try {
            read(JSONObject(text))
        } catch (_: JSONException) {
            null
        } catch (_: DateTimeException) {
            null
        } catch (_: IllegalArgumentException) {
            null
        }
        if (value == null) setAside(file)
        return value
    }

    private fun setAside(file: File) {
        val name = file.name + ".corrupt-" + LocalDateTime.now().format(DateTimeFormatter.ofPattern("yyyyMMdd-HHmmss"))
        val target = generateSequence(1) { it + 1 }.map { File(folder, if (it == 1) name else "$name-$it") }.first { !it.exists() }
        file.renameTo(target) // if this fails, the next save replaces it
    }

    private fun replace(file: File, value: JSONObject) {
        val temp = File(folder, file.name + ".tmp")
        FileOutputStream(temp).use {
            it.write(value.toString(2).toByteArray())
            it.fd.sync()
        }
        if (!temp.renameTo(file)) throw IOException("could not replace ${file.name}")
    }

    private companion object {
        const val MAX_COUNTER = 366.0 * 24 * 3600

        /** The desktop writes enum names in camelCase; none of these has more than one word. */
        val Enum<*>.text get() = name.lowercase()

        inline fun <reified T : Enum<T>> JSONObject.enum(key: String): T =
            getString(key).let { text -> enumValues<T>().firstOrNull { it.text == text } ?: throw JSONException("$key: $text") }

        fun JSONObject.time(key: String): OffsetDateTime? = if (isNull(key)) null else OffsetDateTime.parse(getString(key))

        fun write(s: Settings) = JSONObject().apply {
            for (type in BreakType.entries) s.of(type).let {
                put(type.text, JSONObject().put("enabled", it.enabled).put("intervalSeconds", it.intervalSeconds).put("lengthSeconds", it.lengthSeconds))
            }
            put("startWithPhone", s.startWithPhone)
            put("lockCountsAsBreak", s.lockCountsAsBreak)
            put("chimeEnabled", s.chimeEnabled)
            put("waitWhileTyping", s.waitWhileTyping)
            put("pauseMedia", s.pauseMedia)
            put("theme", s.theme.text)
            put("holdDuringCalls", s.holdDuringCalls)
            put("holdDuringRecording", s.holdDuringRecording)
            put("holdInFullScreen", s.holdInFullScreen)
            put("holdForApps", JSONArray(s.holdForApps))
        }

        fun readSettings(o: JSONObject): Settings {
            fun type(t: BreakType) = o.getJSONObject(t.text).run { TypeSettings(getBoolean("enabled"), getInt("intervalSeconds"), getInt("lengthSeconds")) }
            fun flag(key: String) = if (o.has(key)) o.getBoolean(key) else true
            return Settings(
                type(BreakType.EYE), type(BreakType.MOVE), type(BreakType.LONG),
                flag("startWithPhone"), flag("lockCountsAsBreak"), flag("chimeEnabled"), flag("waitWhileTyping"), flag("pauseMedia"),
                if (o.has("theme")) o.enum("theme") else ColorTheme.VIOLET,
                flag("holdDuringCalls"), flag("holdDuringRecording"), flag("holdInFullScreen"),
                if (o.has("holdForApps")) o.getJSONArray("holdForApps").let { a -> (0 until a.length()).map(a::getString).toSet() } else emptySet(),
            )
        }

        fun write(s: EngineState) = JSONObject().apply {
            put("activeSeconds", JSONObject().apply { s.activeSeconds.forEach { (type, seconds) -> put(type.text, seconds) } })
            put("pauses", JSONObject().apply {
                s.pauses.forEach { (type, pause) -> put(type.text, JSONObject().put("until", pause.until?.toString() ?: JSONObject.NULL)) }
            })
            put("lastHeartbeat", s.lastHeartbeat?.toString() ?: JSONObject.NULL)
        }

        fun readState(o: JSONObject): EngineState {
            fun type(name: String) = BreakType.entries.firstOrNull { it.text == name } ?: throw JSONException(name)
            val active = o.getJSONObject("activeSeconds").run { keySet(this).associate { type(it) to getDouble(it) } }
            if (active.values.any { it !in 0.0..MAX_COUNTER }) throw JSONException("activeSeconds")
            val pauses = o.getJSONObject("pauses").run { keySet(this).associate { type(it) to PauseState(getJSONObject(it).time("until")) } }
            return EngineState(active, pauses, o.time("lastHeartbeat"))
        }

        fun keySet(o: JSONObject) = o.keys().asSequence().toList()

        fun write(e: HistoryEvent) = JSONObject().apply {
            when (e) {
                is BreakRecord -> put("kind", "break").put("type", e.type.text).put("outcome", e.outcome.text).put("source", e.source.text)
                    .put("elapsedSeconds", e.elapsedSeconds).put("lengthSeconds", e.lengthSeconds)
                is SnoozeRecord -> put("kind", "snooze").put("type", e.type.text)
                is ActiveRecord -> put("kind", "active").put("seconds", e.seconds)
            }
            put("at", e.at.toString())
        }

        fun parse(line: String): HistoryEvent? = try {
            val o = JSONObject(line)
            val at = OffsetDateTime.parse(o.getString("at"))
            fun count(key: String) = o.getInt(key).also { if (it < 0) throw JSONException(key) }
            if (at.year !in 2000..2200) null else when (o.getString("kind")) {
                "break" -> BreakRecord(at, o.enum("type"), o.enum("outcome"), o.enum("source"), count("elapsedSeconds"), count("lengthSeconds"))
                "snooze" -> SnoozeRecord(at, o.enum("type"))
                "active" -> ActiveRecord(at, count("seconds"))
                else -> null
            }
        } catch (_: JSONException) {
            null
        } catch (_: DateTimeException) {
            null
        }
    }
}
