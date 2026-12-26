# Working on Recenter (called EyeRest in the code)

Read PRD.md first; it is the source of truth. `src/EyeRest.Contracts` is the shared interface: discuss changes to it first.

## Commands

With the .NET 10 SDK on the PATH:

    dotnet build src/EyeRest.App
    dotnet test tests/EyeRest.Core.Tests
    dotnet test tests/EyeRest.Data.Tests
    dotnet test tests/EyeRest.Platform.Tests
    dotnet test tests/EyeRest.App.Tests

When several people build at once, give each their own output: add `--artifacts-path .artifacts/<name>` to every
dotnet command. Build only the project you need. Run independent test projects at the same time, but no more than
two builds at once. Tests must not sleep or depend on the real clock; pass time in. Never drop a test or check to save time.

## Rules

- No NuGet packages in `src/`. No network access.
- Warnings are errors. Small classes, few comments, no speculative features.
- `EyeRest.Contracts` and `EyeRest.Core` stay free of Windows and UI code (Android will mirror them).
- Projects using both WPF and WinForms: qualify ambiguous names (Application, MessageBox, KeyEventArgs...).
- Never test against real user data: use a temporary folder or `--data-dir`.
