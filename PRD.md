# Recenter: product requirements and build plan

Status: **approved 2026-12-24**. Named "Recenter" since 2026-12-25; code, repository, Android app ID and data folder keep the working name "EyeRest", so updates keep history and permissions.

Recenter is a minimal Windows tray app for one person. It interrupts long computer sessions with three kinds of break. It has no accounts, sync, telemetry or network access. An Android version follows later.

Items marked **[A]** are assumptions the original request did not settle. Check these first.

---

## 1. Break types

| Type | Purpose | Default interval | Default length | Allowed interval | Allowed length |
|---|---|---|---|---|---|
| **Eye** | Look at something 20 ft (6 m) away | 20 min | 50 s | 1-120 min | 10-300 s |
| **Move** | Stand, stretch or walk | 60 min | 5 min | 10-240 min | 1-30 min |
| **Long** | Leave the computer | 150 min **[A]** | 15 min **[A]** | 30-480 min | 5-60 min |

- Settings offer presets (eye length 20/30/50 s, eye interval 20/30 min, and so on) plus a custom value.
- Each type can be turned off.
- Lengths must satisfy Eye < Move < Long. Settings rejects anything else with a clear message.
- A changed interval applies immediately to the time already counted. A changed length applies from the next break.

## 2. Timing rules

These rules are the heart of the product. The engine must follow them exactly.

**T1. What is counted.** Each type has its own counter of *active time*: the app is running, the computer is awake, the session is unlocked, and no break is on screen. The app starts at Windows sign-in, so counting starts when the computer is in use. No keyboard or mouse activity does *not* stop the counter, because reading and watching video still strain the eyes **[A]**. A type that is switched off does not count, and starts from zero when switched on again.

**T2. Due.** A type is due when its counter reaches its interval.

**T3. One break at a time.** If several types are due, show only the largest (Long > Move > Eye). If a smaller type is due and a larger one will be due within 2 minutes, wait and show only the larger one **[A]**.

**T4. What a break resets.** A bigger break also covers the smaller ones:

| Break taken (full or partial) | Counters reset |
|---|---|
| Eye | Eye |
| Move | Move, Eye |
| Long | Long, Move, Eye |

**T5. Outcomes.** `elapsed` is time on the break screen; `length` is the configured length.

| What happened | Recorded as | Counters |
|---|---|---|
| Countdown finished | **Full** | Reset per T4 |
| Skip, elapsed >= 50% of length | **Partial** (counts as taken, shown separately) | Reset per T4 |
| Skip, elapsed < 50% of length | **Skipped** (does not count) | Reset this type and every other type due at that moment, so another break does not appear at once |
| Snooze | **Snoozed** (not an outcome; counted separately) | Unchanged |

**T6. Snooze.** Hides the break for 5 minutes, and the break then returns at its full length. Earlier progress is discarded. No other break appears during a snooze; when it ends, the largest due type is shown. There is no limit on snoozes **[A]**.

**T7. Sleep counts as a break.** On wake, take the time away and record **one** break: the largest enabled type whose full length fits. If even the eye length does not fit, but at least 50% of it does, record a partial eye break. Otherwise record nothing. Apply T4. With default settings:

| Asleep for | Recorded |
|---|---|
| 20 s | nothing |
| 30 s | partial eye |
| 2 min | full eye |
| 7 min | full move |
| 40 min, or overnight | full long (one, not several) |

- Sleep-derived breaks are marked as such. Statistics credit at most the configured length, so a night's sleep does not add 8 hours of "rest".
- Locking the screen is treated the same as sleep, with a setting to turn that off (on by default) **[A]**. Overlapping lock and sleep form one absence.
- If the computer sleeps while a break is on screen, the break closes. Time already spent on it is added to the absence and one break is recorded.
- Sleep during a snooze: if the absence covers the snoozed type, the snooze is cancelled. Otherwise it continues.

**T8. Shutdown or app closed.** On next start the gap resets counters using the T7 thresholds, but is **not** recorded as a break **[A]**. For shorter gaps, counters continue from their saved values. In statistics, a gap of at least the move length ends the current stretch and counts as having stood up, but is never shown as a break taken.

**T9. Pause.** Pause all breaks or one type for 30 min, 1 h, 2 h, the rest of today (to local midnight), or until resumed. Paused counters freeze and continue afterwards. Pauses survive restarts. Sleep is still credited during a pause. A manual start still works while paused.

**T10. Manual start.** Any type can be started from the dashboard or tray at any time and follows the same outcomes.

**T11. Clock changes.** Durations use a monotonic clock. Time zone, daylight saving and manual clock changes must not trigger, lose or invent breaks. Wall-clock time is used only for timestamps, day boundaries and pause end times. Known limit: "rest of today" can end an hour off if it is chosen on a day before that day's daylight-saving change.

**T12. Smart mode.** While the user is busy, active time counts as usual but no scheduled break is shown and no chime plays. Busy means any of these, each with its own setting (all on by default, the list of apps empty):

| Setting | Detected by |
|---|---|
| In calls and meetings | a Google Meet, Zoom or Teams meeting window is open (recognised by its title), or an app is using the microphone or camera, as noted by Windows. When a meeting in a browser tab goes out of view, it still counts while that browser keeps playing sound, for at most an hour |
| While recording the screen | an app is capturing the screen, as noted by Windows, or a known recorder (such as OBS) is open |
| In full-screen apps | Windows reports a full-screen app, game or presentation. Remote Desktop and virtual machines do not count, because people work in them full screen |
| While I am using these apps | the window in front belongs to a program the user chose, recognised by its file name (without .exe). Chosen from the programs open now or by file. File Explorer is not offered, because the desktop belongs to it. Websites cannot be chosen |

- A due break waits. Once 30 s have passed without being busy, the largest due break appears (T3). Shorter gaps change nothing.
- If the user becomes busy during a scheduled break, it closes, is not recorded, and stays due. A manual break stays, and can be started while busy.
- A snooze that ends while busy waits too. Sleep is credited as usual.
- Not detected: screen recorders that use neither of the above, meetings inside a remote desktop when it does not use this computer's microphone, and calls on a phone.

**T13. Typing.** A due scheduled or snoozed break waits while the user types and appears once no key has been pressed for 3 s, but at most 60 s after it could first have appeared. Smart mode comes first; the 60 s start after it. Only the time of the last key press is noted, never the key. Can be turned off (on by default).

**T14. Adherence.** Percentage taken = (full + partial) / (full + partial + skipped). The goal is 60%. Below it, with at least 5 breaks offered, adherence is low. While the last 7 days (all types together) are low, the break screen shows a red warning and **Skip** has to be held for 2.5 s. A screen reader's press counts without holding. Snooze is unchanged.

**T15. Media.** When a break starts, music and video known to Windows' media controls are paused; what was paused, and nothing else, continues afterwards. After a finished move or long break it waits until the user touches the mouse or keyboard. In a meeting nothing is paused or continued. Can be turned off (on by default).

## 3. Screens

Visual style: always dark, one window, system font, one accent colour. Six colour themes (Violet, Ocean, Forest, Rose, Amber, Graphite) turn the hues of one palette and keep each colour's brightness, so contrast is the same in all; warnings keep their colours. The page is a dark diagonal gradient with a violet glow at the top left and a teal glow at the lower right; content sits on rounded, faintly bordered cards with inner tiles. Windows light mode is not followed; Windows high contrast replaces all colours with the system ones. Text meets WCAG AA contrast, keyboard focus is always visible, and there is no blur, shadow, window transparency or animation. The title bar is dark. The window opens at about 1180 x 740 (never larger than the work area) and stacks its cards when narrow. The palette lives in `src/Shared/Palette.xaml`, compiled into both the window and the break screen.

**Time values.** Everywhere a length of time is shown, one hour or more is written as `h:mm h` (`1:00 h`, `2:11 h`, `10:05 h`), with the seconds cut off, not rounded. Under an hour, countdowns are `m:ss` (plain seconds on the break screen under a minute) and durations are `42 min` or `45 s`. Times of day (`until 14:30`) are not lengths of time. Screen-reader names may say it in words ("2 hours 11 minutes"). Boxes for values in minutes show `h:mm` from 60 minutes and accept minutes or `h:mm`. This rule also applies to the planned Android version.

### 3.1 Break screen

- Covers every monitor, including the taskbar, above other windows. Handles mixed scaling and monitors added or removed mid-break.
- Shows the break name, one line of guidance, a very large countdown, a violet progress bar, and **Snooze 5 min** and **Skip** buttons on the same dark gradient as the window. Other monitors show the background and countdown.
- Once 50% has passed, the Skip caption becomes "Skip (counts as partial)", so the rule is visible.
- Blocks the mouse and keyboard from reaching other apps, including Win, Alt+Tab, Alt+F4, Alt+Esc and Ctrl+Esc.
- Ignores the keyboard for the first second and gives no button initial focus, so someone mid-sentence cannot skip by accident. After that, Tab and Enter work.
- A soft chime plays when the break starts and when it reaches zero, because the user may be away from the desk. The chime can be turned off **[A]**.
- **Safety:** a fault must never leave the screen locked. If the app crashes, the cover and keyboard block disappear with it. An independent timer force-closes the screen 5 s after its planned end.

**Windows limits that cannot be removed:** Ctrl+Alt+Del always works, and games in exclusive fullscreen may not be covered.

### 3.2 Dashboard

Layout: a header with the title and a Dashboard / Settings pill group; a large next-break card with Today beside it; then the three break types, Needs attention and Statistics as full-width cards.

1. **Next break**: large countdown and type with one line of guidance; a separate card shows the countdown, Off or Paused for each of the three types. Shows paused, snoozed or held (T12, with the reason) state instead when relevant.
2. **Start now**: Eye, Move, Long.
3. **Pause** menu (T9), or **Resume** when paused.
4. **Needs attention**: at most three short messages, hidden when there are none:
   - Move interval exceeded since the last move or long break
   - Longest stretch today without any break is over twice the eye interval
   - Fewer than half of today's breaks taken (after at least 4)
   - 3 or more snoozes in the last 2 hours
5. **Today**: screen time; breaks taken (full + partial) out of breaks offered; per-type counts; skipped; snoozed; longest stretch without a break; time since last standing up.
6. **Statistics** for today, 7 days (first shown), 1, 3 or 6 months, 1 year or all time: percentage taken for all breaks and for each type, in red when low (T14) with a red notice; a bar per day (up to a month), week (up to 6 months), month (up to 3 years) or year, with a dashed line at the 60% goal; average daily screen time; and the current streak of days at 70% or more. Periods with no data are shown as empty, not 0%, and do not break the streak.

*Percentage taken* = (full + partial) / (full + partial + skipped). Sleep-derived and manual breaks count as taken. Wording stays factual and makes no medical claims.

### 3.3 Settings

One page of cards: one per break type showing the current values, presets and a custom box, then smart mode (T12, with the list of apps that hold breaks back), general switches and data. Save and Cancel stay visible at the bottom. Enabled, interval and length per type; start with Windows (on); screen lock counts as a break (on); chime (on); wait while typing (on, T13); pause music and video (on, T15); colour theme (Violet); keyboard shortcut that starts the next break from any app (Ctrl+Alt+R, Ctrl+Alt+E, Ctrl+Shift+F9 or off; one that another app uses is refused); reset to defaults; delete all history (with confirmation).

Saving shows a toast at the bottom of the page: "Settings saved." for 4 s, or why they were not saved for 10 s. It can be dismissed and is read out by screen readers. After a failure the reason also stays beside the Save button.

### 3.4 Tray

- Closing the window hides it to the tray. The tooltip shows the next break.
- Menu: Open, Start break (3 types), Pause / Resume, Quit.
- Only one instance runs; launching again opens the existing window.

## 4. Not in version 1

Pre-break warning, idle detection, strict mode without Skip, data export, installer, auto-update, translations.

## 5. Technical design

**Stack: C#, .NET 10 (LTS), WPF.** The app runs all day and depends on Windows features (sleep events, keyboard blocking, multi-monitor cover, tray), so native fits best. Electron would work with the Node.js already installed, but would use considerably more memory for a timer.

The .NET SDK can be installed with Microsoft's official install script, without administrator rights or system-wide changes. The shipped app is one self-contained `.exe`, so running it needs no .NET install.

```
EyeRest/
  PRD.md
  spec/scenarios/*.json     timing rules as data, reused by the Android version
  src/EyeRest.Core/         engine, statistics, storage; no Windows or UI code
  src/EyeRest.App/          WPF windows, tray, sleep/lock detection, break screen
  tests/EyeRest.Core.Tests/
```

- **Engine:** a deterministic state machine. Time arrives as input and it never reads the clock itself, so hours of behaviour can be tested in milliseconds.
- **Sleep detection:** this laptop uses Modern Standby, where suspend notifications are not dependable alone. Combine power events, lock/unlock events, and gaps in a one-second heartbeat measured on a clock that includes sleep.
- **Storage:** `%LOCALAPPDATA%\EyeRest\`, with `settings.json`, `state.json` (counters, pauses, last heartbeat) and append-only `events.jsonl`. Files are replaced atomically. A damaged file is set aside and defaults are used; it must never prevent startup.
- **Autostart:** a per-user `Run` registry entry, controlled by the setting.
- **Dependencies:** none in the app. xUnit for tests only.
- **Test switches:** `--data-dir <path>` isolates test data, and `--speed <n>` accelerates time.

**Targets:** under 1% CPU on average when idle, under 150 MB private memory, countdown accurate to 1 s.

## 6. Build plan

The lead (Opus) defines interfaces, reviews every result and integrates. Sonnet subagents implement. No two agents edit the same files at once.

| Step | Owner | Work | Done when |
|---|---|---|---|
| 0 | Lead | Install SDK, create solution and local git repository, define shared interfaces | Empty solution builds |
| 1a | Sonnet A | Engine and scenario files (section 2) | Every rule T1-T13 has passing scenarios |
| 1b | Sonnet B | Statistics and storage | Unit tests pass, including damaged files and midnight |
| 1c | Sonnet C | Break screen, keyboard block, tray, sleep/lock detection, autostart | Works against a fake engine |
| 1d | Sonnet D | Dashboard, settings, theme | Works against fake data |
| 2 | Lead | Integrate and review | App runs end to end |
| 3 | Sonnet E | Independent testing against this document, not the code | Written pass/fail report |
| 4 | Sonnet A-D | Fix defects; E retests | Section 7 passes |
| 5 | Lead | Build the `.exe` and a short README | Delivered |

Steps 1a-1d run in parallel.

## 7. Acceptance checks

1. Fresh start: eye break at 20 min, 50 s long; move at 60 min replaces the eye break; long at 150 min.
2. Skip at 24 s of 50 s is Skipped; at 25 s it is Partial; at zero it is Full.
3. Snooze returns after 5 min at full length.
4. Each row of the T7 table gives the stated result, via simulated sleep.
5. Pausing for the rest of today survives a restart and ends at midnight.
6. During a break, Win, Alt+Tab and Alt+F4 do nothing and clicks do not reach other apps.
7. Killing the app mid-break immediately restores normal use.
8. Settings and history survive a restart; damaged files do not prevent startup.
9. Changing the system clock (simulated) neither triggers nor loses a break.
10. The app makes no network connections.
11. CPU and memory targets are met.

**Checks that need the user:** one real sleep and wake, one real sign-in for autostart, and a second monitor if available (this machine currently has one display). Testing will briefly cover the screen; those runs use short breaks and will be announced first.

## 8. Risks

- Windows or a company policy may block or warn about an unsigned `.exe`. This is checked early, in step 0.
- Some security tools flag keyboard hooks. The hook is active only while a break is shown, and records nothing.

## 9. Android, later

Android cannot reuse the WPF code. It can reuse this document, the scenario files (which the Kotlin engine must also pass), the storage format and the visual design. Android restricts background work and covering the screen, so it needs its own short requirements document.
