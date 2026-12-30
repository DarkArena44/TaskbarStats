# Updates from the .msi of version 1.2, updates again while the app runs and removes it, then goes through the windows of the installer.
$ErrorActionPreference = 'Stop'
$installed = "$env:LOCALAPPDATA\Programs\TaskbarStats"
$shortcut = "$([Environment]::GetFolderPath('Programs'))\TaskbarStats.lnk"
$desktop = "$([Environment]::GetFolderPath('Desktop'))\TaskbarStats.lnk"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path $run)) { New-Item $run | Out-Null }

function Entry { @(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -eq 'TaskbarStats') }
function Running { @(Get-Process TaskbarStats -ErrorAction SilentlyContinue) }
function Autostart { (Get-ItemProperty $run).PSObject.Properties['TaskbarStats'].Value }
function Check($ok, $what) { if (-not $ok) { throw "Failed: $what" }; Write-Host "ok: $what" }
function Wait($what, [scriptblock]$until) {
    for ($i = 0; $i -lt 240; $i++) { if (& $until) { return }; Start-Sleep -Milliseconds 250 }
    throw "Too long: $what"
}
# This trust level takes the administrator rights away: nobody should need them.
function AsUser($command) { runas /trustlevel:0x20000 $command | Out-Null }
function Install($file) {
    $log = "$PWD\setup.log"
    Remove-Item $log -ErrorAction SilentlyContinue
    AsUser "$file /VERYSILENT /SUPPRESSMSGBOXES /LOG=$log"
    Wait 'the installation' { (Get-Content $log -ErrorAction SilentlyContinue) -match 'Log closed' }
    if (-not ((Get-Content $log) -match 'Installation process succeeded')) { Get-Content $log -Tail 80; throw 'The installation failed' }
    Start-Sleep 3
}

# The update, with a higher version.
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /Qp /DVersion=99.0.0 /DOutput=update installer\setup.iss
if ($LASTEXITCODE) { throw 'The update did not build' }

# Windows Server refuses .msi installations by non-administrators; Windows 10 and 11 allow them. This machine is a server.
$policy = 'HKLM:\Software\Policies\Microsoft\Windows\Installer'
if (-not (Test-Path $policy)) { New-Item $policy -Force | Out-Null }
Set-ItemProperty $policy DisableMSI 0 -Type DWord
New-Item old -ItemType Directory -Force | Out-Null
Invoke-WebRequest https://github.com/DarkArena44/TaskbarStats/releases/download/v1.2.0/TaskbarStats.msi -OutFile old\TaskbarStats.msi -TimeoutSec 60
AsUser "msiexec /i $PWD\old\TaskbarStats.msi /qb- /norestart"
Wait 'version 1.2' { (Entry).Count -eq 1 -and (Running).Count -eq 1 }
Start-Sleep 3
Set-ItemProperty $run TaskbarStats "`"$installed\TaskbarStats.exe`""

Install "$PWD\dist\TaskbarStats-Setup.exe"
Entry | ForEach-Object { Write-Host "Entry: $($_.PSPath) $($_.DisplayVersion)" }
Check ((Entry).Count -eq 1 -and (Entry)[0].PSPath -match 'HKEY_CURRENT_USER') 'it replaces the .msi, for this user only'
Check ((Running).Count -eq 1 -and (Running)[0].Path -eq "$installed\TaskbarStats.exe") 'it has started'
Check (Test-Path $shortcut) 'it is in the Start menu'
Check ((Autostart) -eq "`"$installed\TaskbarStats.exe`"") 'it keeps the start with Windows'
$before = (Running)[0].Id

Install "$PWD\update\TaskbarStats-Setup.exe"
Check ((Entry).Count -eq 1 -and (Entry)[0].DisplayVersion -eq '99.0.0') 'the update replaces the old version'
Check ((Running).Count -eq 1 -and (Running)[0].Id -ne $before) 'the update restarts the app'
Check (Autostart) 'the update keeps the start with Windows'

function Removed($folder) {
    Wait 'the removal' { -not (Test-Path $folder) -and (Entry).Count -eq 0 }
    Check ((Running).Count -eq 0) 'removing it closes the app'
    Check (-not (Test-Path $shortcut) -and -not (Test-Path $desktop)) 'its shortcuts are gone'
    Check (-not (Autostart)) 'it no longer starts with Windows'
}
AsUser "$installed\unins000.exe /VERYSILENT"
Removed $installed

# The same with the windows, in another folder. Pictures go to shots.
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class Wizard {
    delegate bool Callback(IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern bool EnumWindows(Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Callback c, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w, int a, out RECT r, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr w, uint m, IntPtr a, StringBuilder s, uint flags, uint milliseconds, out IntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeoutW(IntPtr w, uint m, IntPtr a, string s, uint flags, uint milliseconds, out IntPtr result);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr w, uint m, IntPtr a, IntPtr b);
    static string Class(IntPtr w) { var s = new StringBuilder(99); GetClassNameW(w, s, 99); return s.ToString(); }
    // With a limit: a window of another program that does not answer would stop the test for ever.
    static string Text(IntPtr w) { var s = new StringBuilder(999); IntPtr r; SendMessageTimeoutW(w, 0xD, (IntPtr)999, s, 2, 1000, out r); return s.ToString().Replace("&", ""); }
    // The first window with this class or this title.
    public static IntPtr Window(string name) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((w, l) => { if (IsWindowVisible(w) && (Class(w) == name || Text(w) == name)) { found = w; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    static List<IntPtr> Controls(IntPtr window) {
        var all = new List<IntPtr>();
        EnumChildWindows(window, (w, l) => { if (IsWindowVisible(w)) all.Add(w); return true; }, IntPtr.Zero);
        return all;
    }
    public static string All(IntPtr window) { return string.Join(" | ", Controls(window).ConvertAll(w => Class(w) + ":" + Text(w))); }
    public static IntPtr Control(IntPtr window, string text) { return Controls(window).Find(w => Text(w) == text); }
    public static void Click(IntPtr button) { PostMessageW(button, 0xF5, IntPtr.Zero, IntPtr.Zero); }
    public static void Type(IntPtr window, string text) { IntPtr r; SendMessageTimeoutW(Controls(window).Find(w => Class(w).Contains("Edit")), 0xC, IntPtr.Zero, text, 2, 5000, out r); }
    public static RECT Bounds(IntPtr w) { RECT r; DwmGetWindowAttribute(w, 9, out r, 16); return r; }
}
'@
New-Item shots -ItemType Directory -Force | Out-Null
$window = 'TWizardForm'
function Control($name) {
    for ($i = 0; $i -lt 120; $i++) {
        $found = [Wizard]::Control([Wizard]::Window($window), $name)
        if ($found -ne [IntPtr]::Zero) { return $found }
        Start-Sleep -Milliseconds 250
    }
    Write-Host ([Wizard]::All([Wizard]::Window($window)))
    Shot 'missing'
    throw "Not found: $name"
}
function Press($name) { [Wizard]::Click((Control $name)); Start-Sleep -Milliseconds 700 }
function Shot($name) {
    $w = [Wizard]::Window($window)
    [Wizard]::SetForegroundWindow($w) | Out-Null
    Start-Sleep -Milliseconds 300
    $r = [Wizard]::Bounds($w)
    if ($r.R -le $r.L) { $r.L = 0; $r.T = 0; $r.R = 1024; $r.B = 768 }
    $bmp = New-Object System.Drawing.Bitmap ($r.R - $r.L), ($r.B - $r.T)
    [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($r.L, $r.T, 0, 0, $bmp.Size)
    $bmp.Save("$PWD\shots\setup-$name.png")
}
$folder = "$env:LOCALAPPDATA\Mes apps\TaskbarStats"

AsUser "$PWD\dist\TaskbarStats-Setup.exe"
Control 'Suivant' | Out-Null
Shot 'welcome'
Press 'Suivant'
Control 'Installer' | Out-Null
Shot 'folder'
[Wizard]::Type([Wizard]::Window($window), "$env:ProgramFiles\TaskbarStats")
Press 'Installer'
Check ([Wizard]::Control([Wizard]::Window($window), 'Installer') -ne [IntPtr]::Zero -and -not (Test-Path "$env:ProgramFiles\TaskbarStats")) 'it refuses a folder for administrators'
$window = 'Installation'
Shot 'refused'
Press 'OK'
$window = 'TWizardForm'
[Wizard]::Type([Wizard]::Window($window), $folder)
[Wizard]::Click((Control 'Installer'))
for ($i = 0; $i -lt 6; $i++) { Shot "progress$i" }
Control 'Terminer' | Out-Null
Shot 'done'
Check ((Running).Count -eq 0) 'the app waits for the end of the installer'
Press 'Terminer'
Wait 'the start' { (Running).Count -eq 1 }
Check ((Running)[0].Path -eq "$folder\TaskbarStats.exe") 'it starts from the chosen folder'
Check ((Autostart) -eq "`"$folder\TaskbarStats.exe`"") 'it starts with Windows'
Check (Test-Path $desktop) 'it is on the desktop'
Start-Sleep 3

# An update, without the start with Windows this time.
AsUser "$PWD\update\TaskbarStats-Setup.exe"
Press 'Suivant'
Press 'Installer'
Press 'Lancer au démarrage de Windows'
Shot 'unticked'
Press 'Terminer'
Wait 'the start' { (Running).Count -eq 1 }
Check ((Running)[0].Path -eq "$folder\TaskbarStats.exe") 'an update stays in the chosen folder'
Check ((Entry).Count -eq 1) 'there is one installed app'
Check (-not (Autostart)) 'it does not start with Windows when unticked'
AsUser "`"$folder\unins000.exe`" /VERYSILENT"
Removed $folder
