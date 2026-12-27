# Tests the app and builds the signed dist\android\Recenter-<version>.apk with the tools in D:\Resources\Tools\android-tools.
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\env.ps1"
# The key is made once and never leaves this computer. Updates must be signed with the same one, so keep a copy of both files.
if (-not (Test-Path "$PSScriptRoot\keystore.properties")) {
    $bytes = New-Object byte[] 24
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $password = [BitConverter]::ToString($bytes).Replace('-', '')
    $env:EYEREST_KEY = $password
    $ErrorActionPreference = 'Continue'
    & "$tools\jdk\bin\keytool.exe" -genkeypair -keystore "$PSScriptRoot\release.jks" -alias eyerest -keyalg RSA -keysize 3072 -validity 20000 `
        -dname 'CN=Recenter' -storepass:env EYEREST_KEY -keypass:env EYEREST_KEY 2>&1 | Out-Null
    $ErrorActionPreference = 'Stop'
    Remove-Item Env:EYEREST_KEY
    if (-not (Test-Path "$PSScriptRoot\release.jks")) { throw 'The signing key could not be made.' }
    [IO.File]::WriteAllText("$PSScriptRoot\keystore.properties", "storeFile=release.jks`nstorePassword=$password`nkeyAlias=eyerest`nkeyPassword=$password`n")
}
$ErrorActionPreference = 'Continue'
& $gradle -p $PSScriptRoot --console=plain --offline :app:testDebugUnitTest :app:assembleRelease 2>&1 | ForEach-Object { "$_" } | Out-File -Encoding utf8 "$own\build.log"
if ($LASTEXITCODE) { Select-String "$own\build.log" -Pattern '^e: |^w: |went wrong|FAILED' | Select-Object -First 20 | ForEach-Object Line; throw "Build failed. See $own\build.log" }
$version = [regex]::Match((Get-Content "$PSScriptRoot\app\build.gradle.kts" -Raw), 'versionName = "([^"]+)"').Groups[1].Value
$dist = "$(Split-Path $PSScriptRoot)\dist\android"
New-Item -ItemType Directory -Force $dist | Out-Null
$apk = "$dist\Recenter-$version.apk"
Copy-Item "$PSScriptRoot\app\build\outputs\apk\release\app-release.apk" $apk -Force
"Built $apk ($([math]::Round((Get-Item $apk).Length / 1MB, 1)) MB)"
