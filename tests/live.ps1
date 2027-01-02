# Starts the app on the desktop, clicks every item of the strip and takes screenshots.
$ErrorActionPreference = 'Stop'
. $PSScriptRoot\desktop.ps1
Set-DisplayResolution -Width 1920 -Height 1080 -Force
Start-Sleep 3
Write-Host "Taskbar window: $([Win]::FindWindowW('Shell_TrayWnd', $null))"
# Three programs for the cleaning: what remains of a closed one, one with a hidden window, and one that works for this script.
$code = 'using System.Windows.Forms; class Program { static void Main(string[] a) { if (a.Length > 0) { var handle = new Form().Handle; Application.Run(); } System.Threading.Thread.Sleep(-1); } }'
foreach ($name in 'left', 'shown', 'held') { New-Item "$env:LOCALAPPDATA\Tbs-$name" -ItemType Directory -Force | Out-Null }
powershell -NoProfile -Command "Add-Type -OutputAssembly '$env:LOCALAPPDATA\Tbs-left\tbs-left.exe' -OutputType WindowsApplication -ReferencedAssemblies System.Windows.Forms -TypeDefinition '$code'"
foreach ($name in 'shown', 'held') { Copy-Item "$env:LOCALAPPDATA\Tbs-left\tbs-left.exe" "$env:LOCALAPPDATA\Tbs-$name\tbs-$name.exe" }
cmd /c start '""' "$env:LOCALAPPDATA\Tbs-left\tbs-left.exe"
cmd /c start '""' "$env:LOCALAPPDATA\Tbs-shown\tbs-shown.exe" window
$held = Start-Process "$env:LOCALAPPDATA\Tbs-held\tbs-held.exe" -PassThru
$started = Get-Date
$app = Start-Process dist\TaskbarStats.exe -PassThru
Start-Sleep 12
$app.Refresh()
$cpu = $app.TotalProcessorTime
Start-Sleep 20
$app.Refresh()
$load = ($app.TotalProcessorTime - $cpu).TotalSeconds / 20 * 100
$private = (Get-Counter '\Process(TaskbarStats)\Working Set - Private').CounterSamples[0].CookedValue / 1MB
Write-Host ("Idle: {0:0.0} % of one core, {1:0} MB private memory" -f $load, $private)
Shot 'bar'
if ($app.HasExited) { throw "The app stopped with code $($app.ExitCode)" }
$bar = [Win]::Visible($app.Id) | Select-Object -First 1
if (-not $bar) { throw 'The strip is not visible' }
Write-Host "Strip: $($bar.L),$($bar.T) - $($bar.R),$($bar.B)"
if ($bar.R - $bar.L -lt 390) { throw 'The strip does not use the room it has' }
$width = $bar.R - $bar.L
foreach ($item in @{ cpu = 0.11 }, @{ ram = 0.28 }, @{ disk = 0.46 }, @{ net = 0.7 }, @{ gpu = 0.91 }) {
    $name = @($item.Keys)[0]
    [Win]::SetCursorPos($bar.L + [int]($width * $item[$name]), [int](($bar.T + $bar.B) / 2)) | Out-Null
    [Win]::Click()
    Start-Sleep 3
    Shot $name
    $count = [Win]::Visible($app.Id).Count
    Write-Host "$name : $count windows"
    if ($count -ne 2) { throw "Panel $name did not open" }
}
[Win]::Click()
Start-Sleep 1
$count = [Win]::Visible($app.Id).Count
Shot 'closed'
if ($count -ne 1) { throw "A second click did not close the panel ($count windows)" }

# A click elsewhere closes the panel too.
[Win]::Click()
Start-Sleep 1
[Win]::SetCursorPos(700, 300) | Out-Null
[Win]::Click()
Start-Sleep 1
if ([Win]::Visible($app.Id).Count -ne 1) { throw 'A click outside did not close the panel' }

# The cross on the line of a program ends it. This one uses two processors, so it is on the first line.
$code = 'using System.Threading; class Busy { static void Main(string[] a) { if (a.Length > 0) Thread.Sleep(-1); new Thread(Work).Start(); Work(); } static void Work() { while (true) { } } }'
powershell -NoProfile -Command "Add-Type -OutputAssembly '$PWD\shots\busy.exe' -OutputType WindowsApplication -TypeDefinition '$code'"
$busy = Start-Process shots\busy.exe -PassThru
$part = Start-Process shots\busy.exe part -PassThru # on the same line
Start-Sleep 5
[Win]::SetCursorPos($bar.L + [int]($width * 0.11), [int](($bar.T + $bar.B) / 2)) | Out-Null
[Win]::Click()
Start-Sleep 2
$panel = [Win]::Visible($app.Id) | Where-Object { $_.B - $_.T -gt 200 }
if (-not $panel) { throw 'The panel did not open again' }
$zoom = ($panel.R - $panel.L) / 296 # the panel is bigger on a big screen
Write-Host "Panel: $($panel.R - $panel.L) x $($panel.B - $panel.T)"
[Win]::SetCursorPos($panel.L + 150 * $zoom, $panel.B - 173 * $zoom) | Out-Null
Start-Sleep 2
Shot 'line'
if ($busy.HasExited) { throw 'The mouse alone ended a program' }
[Win]::Click()
Start-Sleep 1
if ($busy.HasExited) { throw 'A click beside the cross ended a program' }
[Win]::SetCursorPos($panel.L + 279 * $zoom, $panel.B - 173 * $zoom) | Out-Null
Start-Sleep 2
Shot 'cross'
[Win]::Click()
Start-Sleep -Milliseconds 300
[Win]::Click() # must not end the program of the next line
if (-not $busy.WaitForExit(3000)) { $busy.Kill(); throw 'The cross did not end the program' }
if (-not $part.WaitForExit(3000)) { $part.Kill(); throw 'The cross left a part of the program' }
Start-Sleep 1
Shot 'ended'
if ([Win]::Visible($app.Id).Count -ne 2) { throw 'The panel closed with the program' }
Remove-Item shots\busy.exe
[Win]::SetCursorPos(700, 300) | Out-Null
[Win]::Click()
Start-Sleep 1
Write-Host 'ok: the cross ends a program'

# The cleaning ends what remains of a closed program, and nothing else.
if (@(Get-Process tbs-left, tbs-shown, tbs-held).Count -ne 3) { throw 'The programs for the cleaning do not run' }
while (((Get-Date) - $started).TotalSeconds -lt 65) { Start-Sleep 1 }
[Win]::SetCursorPos($bar.L + [int]($width * 0.28), [int](($bar.T + $bar.B) / 2)) | Out-Null
[Win]::Click()
Start-Sleep 2
$panel = [Win]::Visible($app.Id) | Where-Object { $_.B - $_.T -gt 200 }
[Win]::SetCursorPos($panel.L + 255 * $zoom, $panel.T + 304 * $zoom) | Out-Null
Shot 'ram-before'
[Win]::Click()
Start-Sleep 1
Shot 'cleaning'
Start-Sleep 5
Shot 'cleaned'
if (Get-Process tbs-left -ErrorAction SilentlyContinue) { throw 'The cleaning left a closed program' }
if (@(Get-Process tbs-shown, tbs-held -ErrorAction SilentlyContinue).Count -ne 2) { throw 'The cleaning ended a program in use' }
Stop-Process -Name tbs-shown, tbs-held
[Win]::SetCursorPos(700, 300) | Out-Null
[Win]::Click()
Start-Sleep 1
Write-Host 'ok: the cleaning ends what remains of a closed program'

# Explorer restarts: the strip must come back by itself.
Stop-Process -Name explorer -Force
Start-Sleep 12
if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe; Start-Sleep 12 }
Shot 'after-explorer-restart'
if ($app.HasExited) { throw 'The app stopped with Explorer' }
if ([Win]::Visible($app.Id).Count -ne 1) { throw 'The strip did not come back after Explorer restarted' }

$app.Refresh()
if ($app.HasExited) { throw 'The app stopped' }
$app.Kill()
