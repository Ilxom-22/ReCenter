# Our own window to sit under the break screen; logs any input that reaches it. Closes itself.
param([string]$Log, [int]$Seconds = 40)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$f = New-Object Windows.Forms.Form
$f.Text = 'EyeRest test dummy'; $f.WindowState = 'Maximized'; $f.KeyPreview = $true; $f.BackColor = 'White'
function L($s) { Add-Content $Log "$([DateTime]::Now.ToString('HH:mm:ss.fff')) $s" }
$f.add_KeyDown({ L "keydown $($_.KeyCode)" })
$f.add_MouseDown({ L "mousedown $($_.X),$($_.Y)" })
$f.add_Deactivate({ L 'deactivate' })
$f.add_Activated({ L 'activated' })
$t = New-Object Windows.Forms.Timer; $t.Interval = $Seconds * 1000; $t.add_Tick({ $f.Close() }); $t.Start()
$f.add_Shown({ $f.Activate(); L 'shown' })
[void]$f.ShowDialog()
