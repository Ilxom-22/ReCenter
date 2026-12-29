# Switches Recenter to the version made by build.ps1: closes it, replaces the installed copy (or dist\windows\Recenter.exe
# if it was never installed) and starts it again.
# Settings and history are kept.
$ErrorActionPreference = "Stop"
$new = "$PSScriptRoot\.artifacts\pub\publish\EyeRest.App\release_win-x64\Recenter.exe"
$target = "$PSScriptRoot\dist\windows\Recenter.exe"
if (-not (Test-Path $new)) { throw "Nothing to install. Run build.ps1 first." }
# Installed with the setup file: update that copy, or there would be two.
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{6F1C2A8E-3B4D-4E59-9A57-2D8C0B7E41F3}_is1'
if (Test-Path $key) {
    $version = (Get-Item $new).VersionInfo.ProductVersion.Split('+')[0]
    $setup = "$PSScriptRoot\dist\windows\Recenter-Setup-$version.exe"
    if (-not (Test-Path $setup)) { throw "No setup file for $version. Run build.ps1 with Inno Setup installed." }
    $code = (Start-Process $setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -Wait -PassThru).ExitCode
    if ($code) { throw "Setup failed with code $code." }
    $exe = Join-Path (Get-ItemProperty $key).InstallLocation 'Recenter.exe'
    Start-Process $exe
    "Recenter $((Get-Item $exe).VersionInfo.ProductVersion.Split('+')[0]) is installed and running."
    return
}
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
