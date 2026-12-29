# Recenter

Reminds one person to rest their eyes, move and take long breaks. A Windows tray app (C#, WPF) and an Android app (Kotlin, Compose) with the same rules. The code still calls it EyeRest.

## Commands

Windows, from the repo root in PowerShell. The .NET SDK is in `D:\Resources\Tools\dotnet` on the owner's PC and not on the PATH; put it there or set `DOTNET_ROOT`.

- Tests: `dotnet test EyeRest.slnx`, or one project such as `dotnet test tests/EyeRest.Core.Tests`
- Release build and `dist\windows\Recenter-Setup-<version>.exe` (needs Inno Setup): `powershell -ExecutionPolicy Bypass -File build.ps1`
- Switch the running app to that build: `powershell -ExecutionPolicy Bypass -File update.ps1`
- Settings page checks, off-screen: `dotnet run --project tools/UiDemo -- --check`
- Screenshot with made-up data: `dotnet run --project tools/UiDemo -- --state settings --shot out.png`
- Icon file after changing `EyeIcon.cs`: `dotnet run --project tools/PlatformDemo -- ico src/EyeRest.App`
- Live tests: `dotnet build src/EyeRest.App -c Release --artifacts-path .artifacts/live`, then `tools\LiveTests\<name>.ps1`. The first line of each script says what it does; many cover the screen or take the mouse.

Android:

- Tests and signed `dist/android/Recenter-<version>.apk`: `powershell -ExecutionPolicy Bypass -File android\build.ps1`
- Debug build: `. .\android\env.ps1; & $gradle -p android --offline :app:testDebugUnitTest :app:assembleDebug`
- Live tests: install the debug APK on `emulator-5570`, then `android\test-live.ps1 -Part a` (`a` to `l`)

## Conventions

- Change both apps together: rules, wording, colours and data formats are mirrored (`docs/architecture.md` says where).
- A timing rule changes in `PRD.md` and `spec/scenarios` first, then in both engines.
- No NuGet packages in `src/`, and no Android libraries beyond Compose and what it needs. No network access.
- Warnings are errors in both apps. Small classes, few comments, no speculative features.
- New tests should not sleep or depend on the real clock; pass time in.
- Versions: `Directory.Build.props`; `versionName` and `versionCode` in `android/app/build.gradle.kts`.
- The repo is public. Keep the git identity configured here, and keep personal data and real history out of files and screenshots.

## Pitfalls

- **The old version stays running.** `build.ps1` does not replace a running `dist\windows\Recenter.exe`, and starting the app again only opens the old copy's window. Always finish with `update.ps1` and check the version.
- On a PC where the setup file was run, the app lives in `%LOCALAPPDATA%\Programs\Recenter`, and `update.ps1` reinstalls it there. Its `AppId` is repeated in `installer/Recenter.iss`; never change it.
- Never test against real data: use `--data-dir <folder>`. `--speed 60` makes time pass faster.
- Do not rename what still says EyeRest: the Android app ID, `%LOCALAPPDATA%\EyeRest`, mutexes and namespaces (`docs/decisions.md`).
- `tools/UiDemo` and `tools/PlatformDemo` are not in `EyeRest.slnx`, so an interface change can break them unnoticed. Build them too.
- `android/release.jks` and `android/keystore.properties` are the signing key. Never commit, print or recreate them: the installed app could no longer be updated.
- The Android tools and Gradle processes are shared with other projects on this PC. Stop only what you started.
- Java or the emulator sometimes hangs right at launch on this PC (one thread, about 2 MB of memory). Stop that process and try again.
- With both WPF and WinForms in a project, qualify names such as `Application` and `MessageBox`.

## Before you finish

- All tests pass in the app you changed, and in both when a shared rule changed.
- Windows changed: `build.ps1`, `update.ps1`, then confirm that the running Recenter has the new version.
- Android changed: raise both version numbers and build the APK.

## Read when relevant

- Changing scope, rules, screens or wording → `PRD.md`; for the phone also `android/PRD.md`
- Adding a module or dependency, or changing data formats → `docs/architecture.md`
- Reversing or questioning an existing choice → search `docs/decisions.md`
- Writing a timing test → `spec/scenarios/README.md`

`docs/TEST-REPORT-*.md` are records of version 1.0, not the current state.

## Keeping docs true

- If a change makes a doc wrong, fix the doc in the same commit.
- Log a decision only if it is costly to reverse or had a real alternative.
- Never rewrite an old decision. Add a new one and mark the old one superseded.
- Don't document what is obvious from the code.
