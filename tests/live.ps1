# Starts the app on the desktop, clicks every item of the strip and takes screenshots.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Collections.Generic;
public static class Win {
    public delegate bool Callback(IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint f, uint x, uint y, uint d, UIntPtr e);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string c, string t);
    public static List<RECT> Visible(uint pid) {
        var found = new List<RECT>();
        EnumWindows((w, l) => { uint p; GetWindowThreadProcessId(w, out p); RECT r;
            if (p == pid && IsWindowVisible(w) && GetWindowRect(w, out r) && r.R - r.L > 50) found.Add(r); return true; }, IntPtr.Zero);
        return found;
    }
    public static void Click() { mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero); }
}
'@
function Shot($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save("$PWD\shots\live-$name.png")
}
New-Item shots -ItemType Directory -Force | Out-Null
Write-Host "Taskbar window: $([Win]::FindWindowW('Shell_TrayWnd', $null))"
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
