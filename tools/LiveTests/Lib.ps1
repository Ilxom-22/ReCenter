# Shared helpers for the live tests. Every script dot-sources this and ends with Stop-Test in a finally block.
param()
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path "$PSScriptRoot\..\..").Path
$Exe = if ($env:EYEREST_EXE) { $env:EYEREST_EXE } else { "$Root\.artifacts\live\bin\EyeRest.App\release\Recenter.exe" }
$Out = "$Root\.artifacts\live\out"
if (-not $env:DOTNET_ROOT -and [IO.File]::Exists('D:\Resources\Tools\dotnet\dotnet.exe')) { $env:DOTNET_ROOT = 'D:\Resources\Tools\dotnet' }
New-Item -ItemType Directory -Force $Out | Out-Null

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public static class W {
  public struct RECT { public int L, T, R, B; }
  public struct POINT { public int X, Y; }
  delegate bool EnumProc(IntPtr h, IntPtr l);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")] public static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT p);
  [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr h, uint f);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
  [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vk);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr process, uint flags);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint id);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern int GetThreadDescription(IntPtr h, out IntPtr text);
  [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint data, flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort vk, scan; public uint flags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit)] struct U { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll", SetLastError=true)] static extern uint SendInput(uint n, INPUT[] i, int size);
  public static uint Key(int vk, bool up) {
    var i = new INPUT { type = 1 }; i.u.ki.vk = (ushort)vk;
    i.u.ki.flags = (up ? 2u : 0u) | ((vk == 0x5B || vk == 0x5C) ? 1u : 0u);
    return SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT)));
  }
  public static void Button(bool up) { var i = new INPUT { type = 0 }; i.u.mi.flags = up ? 4u : 2u; SendInput(1, new[] { i }, Marshal.SizeOf(typeof(INPUT))); }
  public static List<IntPtr> Windows(int pid, string title) {
    var list = new List<IntPtr>();
    EnumWindows((h, l) => { uint p; GetWindowThreadProcessId(h, out p);
      if (p == pid && IsWindowVisible(h)) { var s = new StringBuilder(256); GetWindowText(h, s, 256); if (title == null || s.ToString() == title) list.Add(h); }
      return true; }, IntPtr.Zero);
    return list;
  }
  public static List<string> ThreadNames(int pid) {
    var list = new List<string>();
    foreach (System.Diagnostics.ProcessThread t in System.Diagnostics.Process.GetProcessById(pid).Threads) {
      var h = OpenThread(0x0800, false, (uint)t.Id); if (h == IntPtr.Zero) continue;
      IntPtr p; if (GetThreadDescription(h, out p) >= 0 && p != IntPtr.Zero) { var n = Marshal.PtrToStringUni(p); if (n.Length > 0) list.Add(n); }
      CloseHandle(h);
    }
    return list;
  }
}
'@
[void][W]::SetProcessDpiAwarenessContext([IntPtr](-4))

$script:Started = @()
$script:Results = New-Object System.Collections.ArrayList
$script:Name = [IO.Path]::GetFileNameWithoutExtension($MyInvocation.PSCommandPath)
$script:Done = "$env:TEMP\eyerest-live-$PID-$(Get-Random).done"
$script:PidFile = "$($script:Done).pids"

# A separate process kills everything we started if the script hangs or dies.
function Start-Watchdog([int]$seconds) {
    Set-Content $script:PidFile ''
    $code = "`$end=(Get-Date).AddSeconds($seconds); while((Get-Date) -lt `$end -and -not (Test-Path '$($script:Done)')){Start-Sleep -Milliseconds 500}; Start-Sleep -Milliseconds 500; Get-Content '$($script:PidFile)' | ?{`$_} | %{ `$i,`$t=`$_ -split ' '; `$p=Get-Process -Id `$i -ErrorAction SilentlyContinue; if(`$p -and `$p.StartTime.Ticks -eq `$t){Stop-Process -Id `$i -Force} }; Remove-Item '$($script:Done)','$($script:PidFile)' -ErrorAction SilentlyContinue"
    Start-Process powershell -WindowStyle Hidden -ArgumentList '-NoProfile', '-EncodedCommand', ([Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($code))) | Out-Null
}

function Register-Proc($p) { $script:Started += $p; Add-Content $script:PidFile "$($p.Id) $($p.StartTime.Ticks)"; $p }

function Now-Iso([double]$addSeconds = 0) { [DateTimeOffset]::Now.AddSeconds($addSeconds).ToString('o') }

function New-Data([string]$tag, $settings, $state, $events) {
    $dir = "$env:TEMP\eyerest-live-$tag-$([guid]::NewGuid().ToString('N').Substring(0,8))"
    New-Item -ItemType Directory $dir | Out-Null
    if ($settings) { Write-Text "$dir\settings.json" ($(if ($settings -is [string]) { $settings } else { $settings | ConvertTo-Json -Depth 5 })) }
    if ($state) { Write-Text "$dir\state.json" ($(if ($state -is [string]) { $state } else { $state | ConvertTo-Json -Depth 5 })) }
    if ($events) { Write-Text "$dir\events.jsonl" (($events -join "`n") + "`n") }
    $dir
}
function Write-Text($path, $text) { [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding $false)) }

function Settings($eye = @(1200, 50), $move = @(3600, 300), $long = @(9000, 900), $enabled = $true) {
    @{ eye = @{ enabled = $enabled; intervalSeconds = $eye[0]; lengthSeconds = $eye[1] }
       move = @{ enabled = $enabled; intervalSeconds = $move[0]; lengthSeconds = $move[1] }
       long = @{ enabled = $enabled; intervalSeconds = $long[0]; lengthSeconds = $long[1] }
       startWithWindows = $true; lockCountsAsBreak = $true; chimeEnabled = $false; waitWhileTyping = $false; pauseMedia = $false }
}
function State($eye = 0, $move = 0, $long = 0, $pauses = @{}, $ago = 0) {
    @{ activeSeconds = @{ eye = $eye; move = $move; long = $long }; pauses = $pauses; lastHeartbeat = (Now-Iso (-$ago)) }
}

function Start-App([string]$dir, [string[]]$extra = @()) {
    if (-not $dir) { throw 'data dir required' }
    Register-Proc (Start-Process $Exe -ArgumentList (@('--data-dir', "`"$dir`"") + $extra) -PassThru)
}
function Stop-App($p) { if ($p -and -not $p.HasExited) { Stop-Process -Id $p.Id -Force; [void]$p.WaitForExit(5000) } }

function Wait-Until([scriptblock]$test, [double]$seconds = 10, [int]$pollMs = 50) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $seconds) { $v = & $test; if ($v) { return $v }; Start-Sleep -Milliseconds $pollMs }
    $null
}
function Main-Win($p, $seconds = 10) { Wait-Until { [W]::Windows($p.Id, 'Recenter') | Select-Object -First 1 } $seconds }
function Cover-Win($p) { [W]::Windows($p.Id, 'Recenter break') | Select-Object -First 1 }
function Wait-Cover($p, $seconds = 10) { Wait-Until { Cover-Win $p } $seconds 20 }
function Wait-NoCover($p, $seconds = 15) { Wait-Until { -not (Cover-Win $p) } $seconds 20 }

$AE = [System.Windows.Automation.AutomationElement]
function Ui($hwnd) { $AE::FromHandle($hwnd) }
function All-Elements($root) { $root.FindAll('Descendants', [System.Windows.Automation.Condition]::TrueCondition) }
function Find-El($root, [string]$name, [string]$type) {
    $c = New-Object System.Windows.Automation.PropertyCondition($AE::NameProperty, $name)
    if ($type) {
        $t = [System.Windows.Automation.ControlType]::$type
        $c = New-Object System.Windows.Automation.AndCondition($c, (New-Object System.Windows.Automation.PropertyCondition($AE::ControlTypeProperty, $t)))
    }
    $root.FindFirst('Descendants', $c)
}
function Invoke-El($root, $name, $type = 'Button') {
    $e = Find-El $root $name $type
    if (-not $e) { throw "element not found: $name ($type)" }
    $pat = $null
    if ($e.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pat)) { $pat.Invoke() }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pat)) { $pat.Select() }
    elseif ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$pat)) { $pat.Toggle() }
    else { throw "no pattern: $name" }
}
function Set-Val($root, $name, $value) {
    $e = Find-El $root $name 'Edit'; if (-not $e) { throw "edit not found: $name" }
    $e.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
}
function Get-Val($root, $name) { (Find-El $root $name 'Edit').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value }
function Texts($root) { @(All-Elements $root | ForEach-Object { $_.Current.Name } | Where-Object { $_ }) }
function Buttons($root) { @(All-Elements $root | Where-Object { $_.Current.ControlType -eq [System.Windows.Automation.ControlType]::Button } | ForEach-Object { $_.Current.Name }) }

function Read-Events($dir) { if (Test-Path "$dir\events.jsonl") { @(Get-Content "$dir\events.jsonl" | Where-Object { $_ } | ForEach-Object { try { $_ | ConvertFrom-Json } catch {} }) } else { @() } }
function Read-Breaks($dir) { @(Read-Events $dir | Where-Object { $_.kind -ne 'active' }) }
function Read-State($dir) { for ($i = 0; $i -lt 5; $i++) { try { return Get-Content "$dir\state.json" -Raw | ConvertFrom-Json } catch { Start-Sleep -Milliseconds 100 } } }
function Fmt-Break($b) { if ($b.kind -eq 'snooze') { "snooze:$($b.type)" } else { "$($b.type)/$($b.outcome)/$($b.source) $($b.elapsedSeconds)of$($b.lengthSeconds)" } }
function Fmt-State($s) { "eye=$([math]::Round($s.activeSeconds.eye)) move=$([math]::Round($s.activeSeconds.move)) long=$([math]::Round($s.activeSeconds.long))" }

function Check([string]$name, [bool]$ok, [string]$evidence) {
    $line = "{0} | {1} | {2}" -f $(if ($ok) { 'PASS' } else { 'FAIL' }), $name, $evidence
    [void]$script:Results.Add($line); Write-Output $line
}
function Info([string]$name, [string]$evidence) { $line = "INFO | $name | $evidence"; [void]$script:Results.Add($line); Write-Output $line }

function Stop-Test {
    foreach ($p in $script:Started) { try { Stop-App $p } catch {} }
    Set-Content $script:Done 'done'
    $script:Results | Set-Content "$Out\$($script:Name).txt"
}

# ---- input: only ever while the cover is up and in front ----
function Cover-Up($p) { $h = Cover-Win $p; $h -and ([W]::GetForegroundWindow() -eq $h) }
# Holds the keys down in order, samples the async state of the last one, releases all (also on failure).
function Send-Chord($p, [int[]]$keys) {
    if (-not (Cover-Up $p)) { return 'NOT SENT (cover not in front)' }
    $held = @()
    try {
        foreach ($k in $keys) { [void][W]::Key($k, $false); $held += $k; Start-Sleep -Milliseconds 30 }
        $seen = ([W]::GetAsyncKeyState($keys[-1]) -band 0x8000) -ne 0
    } finally { [array]::Reverse($held); foreach ($k in $held) { [void][W]::Key($k, $true); Start-Sleep -Milliseconds 20 } }
    "lastKeyReachedSystem=$seen"
}
function Click-Cover($p, [int]$x, [int]$y) {
    if (-not (Cover-Up $p)) { return 'NOT SENT' }
    $pt = New-Object W+POINT; $pt.X = $x; $pt.Y = $y
    if ([W]::GetAncestor([W]::WindowFromPoint($pt), 2) -ne (Cover-Win $p)) { return "NOT SENT (point $x,$y is not the cover)" }
    [void][W]::SetCursorPos($x, $y)
    try { [W]::Button($false) } finally { [W]::Button($true) }
    "clicked $x,$y"
}
function Shot($p, $file) {
    if (-not (Cover-Win $p)) { return }
    $w = [W]::GetSystemMetrics(0); $h = [W]::GetSystemMetrics(1)
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size)
    $bmp.Save("$Out\$file"); $g.Dispose(); $bmp.Dispose()
}
function Center($el) { $r = $el.Current.BoundingRectangle; @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2)) }
