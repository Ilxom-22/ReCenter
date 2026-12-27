# Recenter for Android

The phone version of Recenter. [PRD.md](PRD.md) says what differs from the desktop.

## Install

1. [Build](#develop) the app, then copy `dist\android\Recenter-<version>.apk` to the phone and open it. Android asks to allow installing from that app; Play Protect may warn, because the app is not from the Play Store.
2. Open Recenter and tap **Allow** for each item in the yellow card.
3. Many phones (Xiaomi, Oppo, Realme, Vivo, Huawei, Honor, Tecno and others) have their own Autostart switch, usually off. Settings, Keep Recenter running, says where it is and opens it. Without it Recenter cannot start with the phone. Set **Battery** there too: on Xiaomi and Vivo phones Android's own setting does not last.
4. Restart the phone once. Recenter tells you if it was not started.

## Develop

You need JDK 17 or later, Gradle 9.9 and the Android SDK that `app/build.gradle.kts` names. With those set up, a debug build is:

```powershell
gradle -p android :app:testDebugUnitTest :app:assembleDebug
```

The scripts below expect the tools in one folder, `D:\Resources\Tools\android-tools` or the one named by `RECENTER_ANDROID_TOOLS`, with `jdk`, `sdk` and `gradle` inside.

- `build.ps1` runs the tests and makes the signed `dist\android\Recenter-<version>.apk` (in the repo root). It works offline, so Gradle must have downloaded the libraries before.
- `release.jks` and `keystore.properties` are the signing key, made on the first build. They are not in git. Keep a copy: without them an update cannot replace the installed app.
- `test-live.ps1 -Part a` to `l` check the debug build on an emulator started as `emulator-5570`.
- `env.ps1` sets up the shared tools with our own temporary files and emulator.
