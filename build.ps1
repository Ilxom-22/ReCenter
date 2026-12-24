# Builds dist\EyeRest.exe: one self-contained file, no .NET needed to run it.
# Not compressed on purpose: compression makes a smaller file but costs far more memory while running.
$ErrorActionPreference = 'Stop'
$env:DOTNET_ROOT = 'D:\Tools\dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$dotnet = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
& $dotnet publish "$PSScriptRoot\src\EyeRest.App" -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:SatelliteResourceLanguages=en --artifacts-path "$PSScriptRoot\.artifacts\pub" -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
Copy-Item "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\EyeRest.exe" "$PSScriptRoot\dist\EyeRest.exe" -Force
Get-Item "$PSScriptRoot\dist\EyeRest.exe" | Select-Object FullName, Length
