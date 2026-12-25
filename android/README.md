# Recenter for Android

The phone version of Recenter. [PRD.md](PRD.md) says what differs from the desktop.

## Install

1. Copy `Recenter-1.2.apk` to the phone and open it. Android asks to allow installing from that app; Play Protect may warn, because the app is not from the Play Store.
2. Open Recenter and tap **Allow** for each item in the yellow card.
3. Many phones (Xiaomi, Oppo, Realme, Vivo, Huawei, Honor, Tecno and others) have their own Autostart switch, usually off. The yellow card says where it is. Without it Recenter cannot start with the phone.
4. Restart the phone once. Recenter tells you if it was not started.

## Develop

- `build.ps1` runs the tests and makes the signed `Recenter-<version>.apk`. It uses the tools in `D:\android-tools`, offline.
- `release.jks` and `keystore.properties` are the signing key. They are not in git. Keep a copy: without them an update cannot replace the installed app.
- `test-live.ps1 -Part a` to `i` check the debug build on an emulator started as `emulator-5570`.
- `env.ps1` sets up the shared tools with our own temporary files and emulator.
