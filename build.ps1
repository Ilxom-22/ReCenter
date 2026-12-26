# Builds dist\Recenter.exe: one self-contained file, no .NET needed to run it.
# Not compressed on purpose: compression makes a smaller file but costs far more memory while running.
$ErrorActionPreference = 'Stop'
$env:DOTNET_ROOT = 'D:\Resources\Tools\dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$dotnet = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
& $dotnet publish "$PSScriptRoot\src\EyeRest.App" -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none -p:SatelliteResourceLanguages=en --artifacts-path "$PSScriptRoot\.artifacts\pub" -v q
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$new = "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\Recenter.exe"
$target = "$PSScriptRoot\dist\Recenter.exe"
if (Get-Process Recenter -ErrorAction SilentlyContinue | Where-Object Path -eq $target) {
    "Built. dist\Recenter.exe is running, so it was not replaced. Run update.ps1 to switch to the new version."
    Get-Item $new | Select-Object FullName, Length
    exit 0
}
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
Copy-Item $new $target -Force
Get-Item $target | Select-Object FullName, Length
