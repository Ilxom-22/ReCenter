# Architecture

## Overview

Two native apps that share rules, not code. `PRD.md` states the rules, `spec/scenarios/*.json` holds them as data, and each app has its own engine that must pass every scenario, both in one tick and in 1-second ticks.

```
Windows   away monitor (1 s heartbeat) -> AppController -> BreakEngine -> events -> overlay, chime, media, files
Android   Controller (1 s beat while the screen is on) -> BreakEngine -> events -> Cover, chime, media, files
```

## Windows modules (`src/`)

| Project | Owns | May reference |
|---|---|---|
| `EyeRest.Contracts` | Shared types, settings, interfaces, time texts | nothing |
| `EyeRest.Core` | The break engine | Contracts |
| `EyeRest.Data` | Files and statistics | Contracts |
| `EyeRest.Platform` | Break screen, keyboard block, tray, sleep and lock detection, smart mode, media, autostart | Contracts |
| `EyeRest.Ui` | Dashboard and settings | Contracts |
| `EyeRest.App` | Start-up, single instance, `AppController`, which connects everything | all |

`Contracts` and `Core` contain no Windows or UI code. `src/Shared` (`Palette.xaml`, `ThemeColors.cs`) is compiled into both Platform and Ui.

## Android parts (`android/app/src/main/java/com/eyerest/app/`)

- `engine/`: rules, statistics, time texts and file formats, without Android code except `org.json`.
- `Controller`: owns the engine, storage, senses, cover and sounds.
- `EyeRestApp.kt`: `KeepService`, the foreground service that keeps the app alive and draws the notification, plus the start receiver and the Quick Settings tile.
- `Senses`, `AppWatch`: smart mode, typing, and which app is on screen.
- `Startup`: whether the phone starts the app and lets it run, the phone makers' settings pages, and a 15-minute job that brings it back.
- `ui/`: the screens in Compose.
- `src/debug`: a stand-in for other apps, in the separate app `com.eyerest.app.debug`.

## Mirrored: change both

| What | Windows | Android |
|---|---|---|
| Timing rules | `Core/BreakEngine.cs` | `engine/BreakEngine.kt` |
| Settings, defaults, limits | `Contracts/Settings.cs` | `engine/Model.kt` |
| File formats | `Data/AppStore.cs`, `Contracts/History.cs` | `engine/Store.kt` |
| Statistics | `Data/StatsCalculator.cs`, `RangeCalculator.cs` | `engine/Stats.kt` |
| Time texts | `Contracts/TimeText.cs` | `engine/TimeText.kt` |
| Wording | `Ui/Format.cs`, `Platform/OverlayText.cs`, `TrayText.cs`, XAML | `Texts.kt`, `ui/` |
| Colours | `Shared/Palette.xaml`, `ThemeColors.cs` | `ui/Theme.kt`, `res/values/styles.xml` |
| Logo | `Platform/EyeIcon.cs`, `App/Recenter.ico` | `res/drawable/ic_*.xml` |

## Data

One folder per user: `%LOCALAPPDATA%\EyeRest` on Windows, the app's private `files/data` on Android.

- `settings.json`, `state.json` (counters, pauses, last heartbeat): replaced atomically.
- `events.jsonl`: append-only history, one break, snooze or active span per line. All statistics are computed from it.
- `state.json` and `events.jsonl` have the same format in both apps. `settings.json` differs in a few fields: `startWithWindows` or `startWithPhone`, `shortcut` exists only on Windows, and `holdForApps` holds objects on Windows and package names on Android. The apps never exchange data.
- A damaged document is renamed to `*.corrupt-<time>` and defaults are used. Bad history lines are skipped.

## External services

None. Neither app connects to anything, and the Android app does not request the internet permission.

## Invariants

- The engine never reads a clock. Elapsed time arrives as monotonic deltas, wall time only as timestamps.
- One large tick gives the same result as many small ones.
- A fault never leaves the screen covered: an independent timer removes the cover 5 s after its planned end, and the Windows keyboard block also expires by itself.
- The keyboard block exists only during a break and records nothing. Typing detection notes when a key was pressed, never which.
- State is not saved while the user is away, so the saved time stays the moment the absence began (T8).
- Busy is checked before the first heartbeat, so a break due at start cannot cover a meeting.
- UI, controller and engine run on the UI thread. Exceptions on Windows: the keyboard hook's thread, the failsafe timer, and the media queue.
- With `--data-dir` or `--speed`, Windows autostart is never touched and real history is never used.
