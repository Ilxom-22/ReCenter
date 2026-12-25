# Recenter

A small Windows tray app that reminds you to rest your eyes, move, and take longer breaks. Everything stays on this computer.

## Use it

1. Put `dist\Recenter.exe` somewhere permanent, then run it. No installation or .NET is needed.
2. Closing the window keeps Recenter running in the tray (it may be under the `^` arrow). Quit from the tray menu.
3. It starts with Windows by default. Turn that off in Settings. If you move the file, run it once from its new place.

| Break | Default |
|---|---|
| Eye | 50 seconds, every 20 minutes |
| Move | 5 minutes, every hour |
| Long | 15 minutes, every 2.5 hours |

- **Snooze** brings the break back in 5 minutes. **Skip** counts as a partial break from halfway on; before that it does not count.
- Sleep and screen lock count as breaks, according to how long they last.
- **Smart mode** holds breaks back during calls and meetings (a Meet, Zoom or Teams meeting window, or microphone or camera in use), screen recording or sharing, and in full-screen apps other than Remote Desktop. Time still counts; a break that is due appears 30 seconds after you are done. Each part can be turned off in Settings.
- **Ctrl+Alt+R** starts the next break from any app. Settings has other combinations, colour themes, and switches for waiting while you type and pausing music.
- If you take fewer than 60% of your breaks over 7 days, a red warning appears and Skip has to be held down.
- Ctrl+Alt+Del always works during a break. Windows does not let any app block it.

## Your data

`%LOCALAPPDATA%\EyeRest` (the first name of the app): settings, current counters and history. Errors, if any, are in `errors.log`.

To uninstall: turn off "Start with Windows", quit, then delete the `.exe` and that folder.

The Android version is in [android](android/README.md).

## Develop

`PRD.md` holds the requirements and `CONTRIBUTING.md` the commands. `build.ps1` creates `dist\Recenter.exe`.
`spec/scenarios` describes the timing rules as data, for the planned Android version to reuse.

To try it with fast time and separate data: `Recenter.exe --data-dir C:\Temp\eyerest-test --speed 60`
