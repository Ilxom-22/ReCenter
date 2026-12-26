# Recenter for Android: requirements

Status: **built 2026-12-24 (1.0), start-up check (1.1) and new name (1.2) 2026-12-25**. [../PRD.md](../PRD.md) stays the source of truth for the product. This document only says what differs on a phone or tablet. Items marked **[A]** are assumptions.

No accounts, sync, adverts, telemetry or network access: the app does not even request the internet permission.

## 1. What stays identical

- Break types, defaults, limits and messages (PRD section 1).
- All timing rules T1-T15. The Kotlin engine must pass every file in `../spec/scenarios` unchanged.
- Adherence, statistics, date ranges, streak, "Needs attention" (PRD 3.2, T14), hold to skip for 2.5 s below 60%.
- The h:mm time format, the six colour themes, chime at start and end, snooze, partial breaks, pause choices, reset and delete history.
- Settings, state and history use the desktop's JSON formats. History is not shared between the two apps.

## 2. Every desktop feature on Android

| Desktop | Android | Difference |
|---|---|---|
| Counts while the PC is on and unlocked | Counts while the screen is on and unlocked | None in the rules |
| Sleep and lock count as a break | Screen off or locked counts as a break (T7) | Happens far more often on a phone, so many breaks are credited by themselves. The setting to turn it off stays |
| Full-screen cover on every monitor | Cover drawn over all apps, with Snooze and Skip | See section 3 |
| Keyboard block | Not needed; touches do not reach the app below | - |
| Tray icon and menu | Permanent quiet notification: countdown, start break, pause or resume | Android requires it for an app that runs all day |
| Start with Windows | Starts after the phone restarts, see section 4 | - |
| Smart mode: calls and meetings | Phone and internet calls (Meet, Zoom, WhatsApp and so on), microphone or camera in use | Works muted too: Android reports the call itself |
| Smart mode: screen recording | **Only partly possible**: casting and external displays are detected; recording itself only from Android 15 | Older versions do not tell apps about it. The Android 15 part has not been tried on such a phone |
| Smart mode: full-screen apps | Video, games and presentations that hide the system bars | - |
| Smart mode: chosen apps | Any app with an icon, counted while it is on screen (also in split screen) | Needs the Usage access permission; the choice is made from all installed apps, not only open ones |
| Wait while typing | Waits while the on-screen keyboard is open (at most 60 s, T13) | The keyboard's presence is used, never the keys |
| Pause music and video | Media is asked to pause for the break and continues afterwards | Most apps obey |
| Ctrl+Alt+R | Quick Settings tile that starts the next break | A phone has no keyboard shortcut |
| Dashboard, Settings, save messages | Same content in one column with two tabs; wide layout on tablets | - |
| One instance, closing hides the window | Leaving the app keeps it counting | - |

## 3. Limits Android sets

- The Home and Back gestures cannot take the cover away, but the power button, the notification shade, incoming calls and emergency calls always work. The cover closes for a call and the break stays due (T12).
- A fault must never lock the phone: if the app stops, Android removes the cover, and an independent timer removes it 5 s after its planned end.
- Some makers (Xiaomi, Samsung, Huawei, Oppo and others) stop background apps. The app shows how to allow it to keep running.

## 4. Permissions

Asked for one at a time on first start, each with its reason. The app says what does not work without it.

| Permission | Why | Without it |
|---|---|---|
| Display over other apps | The break screen | Breaks arrive only as a notification |
| Notifications | The permanent notification | Countdown and buttons are not visible outside the app |
| Unrestricted battery use | To keep counting all day | Breaks may come late |
| Usage access | Which app is on screen. Asked for only once an app has been chosen | Chosen apps do not hold breaks back |

**Starting with the phone.** Many makers block it with their own Autostart switch, which Android gives no way to read (only Xiaomi's can be read, unofficially). So the app checks the result: it remembers in which restart the phone started it. If it was not started, the settings and the notification say so. The settings always have that maker's steps and a button to the page. A job every 15 minutes is the second way to start, and brings the app back if the phone stopped it.

Permissions are checked every 10 seconds while the app runs, and a lost one shows in the notification.

**The battery setting turns itself off.** Android's own cleaning up of unused apps does not touch "display over other apps" or the battery exemption; it covers other permissions, and puts an app to sleep after three months. But makers such as Xiaomi and Vivo run their own battery manager, which rewrites the exemption. No app can prevent that. So on those phones **Allow** opens the maker's own page (on others only once the exemption was undone), and after that the app does not ask again because of the exemption alone, only when Android reports that the phone stopped the app (Android 11 and later).

The card on the dashboard stays simple: one line of reason and one **Allow** button per permission. Everything about phone makers is in the settings under "Keep Recenter running".

It does not ask for the microphone, camera, contacts, phone, location or files. Full-screen apps and the open keyboard are noticed through an invisible window one pixel wide, which needs only the first permission.

## 5. Technical design

- Kotlin and Jetpack Compose; no other libraries in the app. Android 8.0 (API 26) and later **[A]**.
- One module; the package `engine` holds the rules, statistics, time texts and storage formats without any Android code. The engine never reads a clock, as on the desktop.
- One foreground service owns the engine and ticks about once a second only while the screen is on.
- Lives in `android/` of this repository. Result: one signed `Recenter.apk`, installed by hand; no Play Store.
- Tests write the data files of the debug build, which is a separate app (`com.eyerest.app.debug`) with a stand-in for other apps.

**Targets:** under 2% of the battery a day, and no work while the screen is off.

## 6. Acceptance

1. Every shared scenario passes, in one step and in 1 s steps.
2. Statistics and time texts match the desktop's tests.
3. On an emulator: fresh start, each break type, skip, partial, hold to skip, snooze, pause, restart of the phone, screen off for 30 s / 2 min / 7 min, a call during a break, themes, all date ranges, save messages.
4. Stopping the app during a break frees the screen at once.
5. No internet permission in the built app.

**Needs the user's phone:** battery use over a day, the maker's background limits, a real call, real music.
