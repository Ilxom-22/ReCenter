# Switches dist\EyeRest.exe to the version made by build.ps1: closes EyeRest, replaces the file, starts it again.
# Settings and history are kept.
$ErrorActionPreference = "Stop"
$new = "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\EyeRest.exe"
$target = "$PSScriptRoot\dist\EyeRest.exe"
if (-not (Test-Path $new)) { throw "Nothing to install. Run build.ps1 first." }
$running = Get-Process EyeRest -ErrorAction SilentlyContinue | Where-Object Path -eq $target
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10
}
New-Item -ItemType Directory -Force "$PSScriptRoot\dist" | Out-Null
# Windows can keep the exe locked for a few seconds after the app has closed, so keep trying.
$giveUp = (Get-Date).AddSeconds(30)
while ($true) {
    try { Copy-Item $new $target -Force; break }
    catch {
        if ((Get-Date) -gt $giveUp) {
            if ($running) { Start-Process $target }
            throw "Could not replace $target, so the old version was kept. $_"
        }
        Start-Sleep -Milliseconds 500
    }
}
Start-Process $target
"EyeRest $((Get-Item $target).VersionInfo.ProductVersion.Split("+")[0]) is running."
