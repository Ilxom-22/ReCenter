# Recenter

Recenter reminds you to rest your eyes, move, and take longer breaks, following the 20-20-20 rule: every 20 minutes, look at something 20 feet (6 m) away for at least 20 seconds. It runs on **Windows** and **[Android](android/README.md)**.

No account, no sync, no telemetry, no network access. Everything stays on your device.

![Recenter dashboard with the time to the next break and today's statistics](docs/images/dashboard.png)

![Full-screen eye break with a countdown, Snooze and Skip](docs/images/break.png)

## Features

| Break | Default |
|---|---|
| Eye | 50 seconds, every 20 minutes |
| Move | 5 minutes, every hour |
| Long | 15 minutes, every 2.5 hours |

Every interval and length can be changed, and each type can be turned off.

- **Full-screen breaks.** **Snooze** brings the break back in 5 minutes. **Skip** counts as a partial break from halfway on; before that it does not count.
- **Time away counts.** Sleep and screen lock are credited as breaks, according to how long they last.
- **Smart mode** holds breaks back during calls and meetings (Meet, Zoom, Teams, or microphone or camera in use), screen recording or sharing, full-screen apps, and any apps you choose yourself. A break that is due appears 30 seconds after you are done.
- **Waits while you type** and pauses music and video during a break.
- **Statistics** for today up to all time, with a goal of taking 60% of your breaks. Below that over 7 days, a warning appears and Skip has to be held down.
- **Shortcut** (Ctrl+Alt+R) to start the next break from any app, pausing, chimes and six colour themes.

## Install on Windows

There is no ready-made download yet, so [build it](#build) first. You need 64-bit Windows; the finished app does not need .NET.

1. Put `Recenter.exe` somewhere permanent, then run it. The file is not signed, so Windows may show a warning.
2. Closing the window keeps Recenter running in the tray (it may be under the `^` arrow). Quit from the tray menu.
3. It starts with Windows by default. Turn that off in Settings. If you move the file, run it once from its new place.

Ctrl+Alt+Del always works during a break. Windows does not let any app block it.

**Your data** is in `%LOCALAPPDATA%\EyeRest` (the first name of the app): settings, current counters and history. Errors, if any, are in `errors.log`.

**To uninstall,** turn off "Start with Windows", quit, then delete the `.exe` and that folder.

## Build

You need Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This creates `dist\windows\Recenter.exe`. After later changes, `update.ps1` replaces the running copy with the new build.

To try it with fast time and separate data:

```powershell
dist\windows\Recenter.exe --data-dir C:\Temp\recenter-test --speed 60
```

For the phone version, see [android](android/README.md).

## Project layout

| Path | Contents |
|---|---|
| `src/EyeRest.Core` | Break engine, without Windows or UI code |
| `src/EyeRest.Data` | Settings, state, history files and statistics |
| `src/EyeRest.Platform` | Break screen, sleep and lock detection, smart mode, autostart |
| `src/EyeRest.Ui`, `src/EyeRest.App` | Dashboard, settings, tray and start-up |
| `android` | The Android app (Kotlin, Jetpack Compose) |
| `spec/scenarios` | Timing rules as data; both apps are tested against them |
| `tests`, `tools` | Automated tests, live tests and demos |

The code still uses the first name, EyeRest. [PRD.md](PRD.md) holds the requirements and [AGENTS.md](AGENTS.md) the commands and rules.

Recenter is a reminder, not medical advice.

## Licence

[MIT](LICENSE)
