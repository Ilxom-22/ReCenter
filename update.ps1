# Switches dist\windows\Recenter.exe to the version made by build.ps1: closes Recenter, replaces the file, starts it again.
# Settings and history are kept.
$ErrorActionPreference = "Stop"
$new = "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\Recenter.exe"
$target = "$PSScriptRoot\dist\windows\Recenter.exe"
if (-not (Test-Path $new)) { throw "Nothing to install. Run build.ps1 first." }
$running = Get-Process Recenter -ErrorAction SilentlyContinue | Where-Object Path -in $target, "$PSScriptRoot\dist\Recenter.exe" # dist\: where it was before dist\windows
if ($running) {
    $running | Stop-Process -Force
    $running | Wait-Process -Timeout 10
}
New-Item -ItemType Directory -Force "$PSScriptRoot\dist\windows" | Out-Null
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
"Recenter $((Get-Item $target).VersionInfo.ProductVersion.Split("+")[0]) is running."
