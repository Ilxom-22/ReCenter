# Working on Recenter (called EyeRest in the code)

Read PRD.md first; it is the source of truth. `src/EyeRest.Contracts` is the shared interface: do not edit it without the lead.

## Commands (Git Bash)

    export PATH=/d/Resources/Tools/dotnet:$PATH DOTNET_ROOT='D:\Resources\Tools\dotnet' DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
    dotnet build src/EyeRest.App
    dotnet test tests/EyeRest.Core.Tests
    dotnet test tests/EyeRest.Data.Tests

When several people build at once, give each their own output: add `--artifacts-path .artifacts/<name>` to every
dotnet command. Build only the project you need. Run independent test projects at the same time, but no more than
two builds at once. Tests must not sleep or depend on the real clock; pass time in. Never drop a test or check to save time.

## Rules

- No NuGet packages in `src/`. No network access.
- Warnings are errors. Small classes, few comments, no speculative features.
- `EyeRest.Contracts` and `EyeRest.Core` stay free of Windows and UI code (Android will mirror them).
- Projects using both WPF and WinForms: qualify ambiguous names (Application, MessageBox, KeyEventArgs...).
- Never test against real user data: use a temporary folder or `--data-dir`.
