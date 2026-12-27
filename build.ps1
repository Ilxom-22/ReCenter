# Builds dist\windows\Recenter.exe: one self-contained file, no .NET needed to run it.
# Not compressed on purpose: compression makes a smaller file but costs far more memory while running.
$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
# The SDK in DOTNET_ROOT, else our own copy, else the installed one.
$dotnet = 'dotnet'
foreach ($root in $env:DOTNET_ROOT, 'D:\Resources\Tools\dotnet') {
    if ($root -and [IO.File]::Exists("$root\dotnet.exe")) { $env:DOTNET_ROOT = $root; $dotnet = "$root\dotnet.exe"; break }
}
& $dotnet publish "$PSScriptRoot\src\EyeRest.App" -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:SatelliteResourceLanguages=en --artifacts-path "$PSScriptRoot\.artifacts\pub" -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$new = "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\Recenter.exe"
$target = "$PSScriptRoot\dist\windows\Recenter.exe"
if (Get-Process Recenter -ErrorAction SilentlyContinue | Where-Object Path -eq $target) {
    "Built. dist\windows\Recenter.exe is running, so it was not replaced. Run update.ps1 to switch to the new version."
    Get-Item $new | Select-Object FullName, Length
    exit 0
}
New-Item -ItemType Directory -Force "$PSScriptRoot\dist\windows" | Out-Null
Copy-Item $new $target -Force
Get-Item $target | Select-Object FullName, Length
