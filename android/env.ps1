# The Android tools in D:\Resources\Tools\android-tools are shared with other projects: temporary files, emulator and build process are our own.
# Set RECENTER_ANDROID_TOOLS to use another folder. It needs jdk, sdk and gradle inside.
$tools = if ($env:RECENTER_ANDROID_TOOLS) { $env:RECENTER_ANDROID_TOOLS } else { 'D:\Resources\Tools\android-tools' }
$own = Join-Path (Split-Path $PSScriptRoot) '.artifacts\android'
New-Item -ItemType Directory -Force "$own\tmp", "$own\avd" | Out-Null
$env:JAVA_HOME = "$tools\jdk"
$env:ANDROID_HOME = "$tools\sdk"
$env:ANDROID_AVD_HOME = "$own\avd"
$env:GRADLE_USER_HOME = "$tools\gradle-home"
# Java cannot open its internal sockets under a shortened (8.3) temp path, and IPv4 was unreliable on this network.
$env:JAVA_TOOL_OPTIONS = "-Djdk.net.unixdomain.tmpdir=$own\tmp -Djava.net.preferIPv6Addresses=true"
$env:TEMP = $env:TMP = "$own\tmp"
$gradle = "$tools\gradle\bin\gradle.bat"
$adb = "$tools\sdk\platform-tools\adb.exe"
$serial = 'emulator-5570'
