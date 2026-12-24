# EyeRest for Android

The phone version of EyeRest. [PRD.md](PRD.md) says what differs from the desktop.

## Install

1. Copy `EyeRest-1.0.apk` to the phone and open it. Android asks to allow installing from that app; Play Protect may warn, because the app is not from the Play Store.
2. Open EyeRest and tap **Allow** for each item in the yellow card.
3. On Xiaomi, Samsung, Huawei, Oppo and similar phones, also allow EyeRest in the phone's own battery or autostart settings.

## Develop

- `build.ps1` runs the tests and makes the signed `EyeRest-<version>.apk`. It uses the tools in `D:\android-tools`, offline.
- `release.jks` and `keystore.properties` are the signing key. They are not in git. Keep a copy: without them an update cannot replace the installed app.
- `test-live.ps1 -Part a` to `f` check the debug build on an emulator started as `emulator-5570`.
- `env.ps1` sets up the shared tools with our own temporary files and emulator.
