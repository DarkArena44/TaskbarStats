# Installs the app, updates it while it runs, then removes it.
$ErrorActionPreference = 'Stop'
$installed = "$env:LOCALAPPDATA\Programs\TaskbarStats"
$shortcut = "$([Environment]::GetFolderPath('Programs'))\TaskbarStats.lnk"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# Windows Server refuses installations by non-administrators; Windows 10 and 11 allow them. This machine is a server.
$policy = 'HKLM:\Software\Policies\Microsoft\Windows\Installer'
if (-not (Test-Path $policy)) { New-Item $policy -Force | Out-Null }
Set-ItemProperty $policy DisableMSI 0 -Type DWord

# /qb- shows only a progress bar, as a double click does, and starts the app at the end.
# The trust level takes the administrator rights away: nobody should need them.
function Msi($action, $file) {
    $log = "$PWD\msi.log"
    Remove-Item $log -ErrorAction SilentlyContinue
    runas /trustlevel:0x20000 "msiexec $action $file /qb- /norestart /l*v $log" | Out-Null
    $code = $null
    for ($i = 0; $i -lt 90 -and $null -eq $code; $i++) {
        Start-Sleep 1
        $code = Get-Content $log -ErrorAction SilentlyContinue | Select-String 'MainEngineThread is returning (\d+)' | ForEach-Object { $_.Matches[0].Groups[1].Value } | Select-Object -Last 1
    }
    if ($code -ne '0') { Get-Content $log -Tail 80; throw "msiexec $action ended with code '$code'" }
    Start-Sleep 5
}
# Windows Installer keeps the entry under one of these keys; 2 = installed for this user only.
function Entry { @(Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue | Where-Object DisplayName -eq 'TaskbarStats') }
function UserProducts { @((New-Object -ComObject WindowsInstaller.Installer).ProductsEx('', '', 2) | Where-Object { $_.InstallProperty('InstalledProductName') -eq 'TaskbarStats' }) }
function Running { @(Get-Process TaskbarStats -ErrorAction SilentlyContinue) }
function Check($ok, $what) { if (-not $ok) { throw "Failed: $what" }; Write-Host "ok: $what" }

Msi '/i' "$PWD\dist\TaskbarStats.msi"
Check (Test-Path $installed\TaskbarStats.exe) 'the app is installed'
Check (Test-Path $shortcut) 'it is in the Start menu'
Entry | ForEach-Object { Write-Host "Entry: $($_.PSPath)" }
Check ((Entry).Count -eq 1) 'it is in the installed apps'
Check ((UserProducts).Count -eq 1) 'it is installed for this user only'
Check ((Running).Count -eq 1 -and (Running)[0].Path -eq "$installed\TaskbarStats.exe") 'it has started'
$before = (Running)[0].Id

if (-not (Test-Path $run)) { New-Item $run | Out-Null }
Set-ItemProperty $run TaskbarStats "`"$installed\TaskbarStats.exe`""
dotnet build installer -c Release --no-incremental -o update -p:Version=99.0.0 --nologo -v quiet
if ($LASTEXITCODE) { throw 'The update did not build' }
Msi '/i' "$PWD\update\TaskbarStats.msi"
Check ((Entry).Count -eq 1 -and (Entry)[0].DisplayVersion -eq '99.0.0') 'the update replaces the old version'
Check ((Running).Count -eq 1 -and (Running)[0].Id -ne $before) 'the update restarts the app'
Check ((Get-ItemProperty $run -ErrorAction SilentlyContinue).TaskbarStats) 'the update keeps the start with Windows'

Msi '/x' "$PWD\update\TaskbarStats.msi"
Check ((Running).Count -eq 0) 'removing it closes the app'
Check (-not (Test-Path $installed)) 'its folder is gone'
Check (-not (Test-Path $shortcut)) 'its shortcut is gone'
Check ((Entry).Count -eq 0) 'it is no longer an installed app'
Check (-not (Get-ItemProperty $run -ErrorAction SilentlyContinue).TaskbarStats) 'it no longer starts with Windows'

# The same with the windows of the installer, in another folder. Pictures go to shots.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Child {
    delegate bool Callback(IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr p, Callback c, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr w, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageW(IntPtr w, uint m, IntPtr a, string s);
    [DllImport("user32.dll")] static extern IntPtr SendMessageW(IntPtr w, uint m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr w, uint m, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    public static void Click(int parent, int button) {
        SetForegroundWindow((IntPtr)parent);
        PostMessageW((IntPtr)button, 0xF5, IntPtr.Zero, IntPtr.Zero);
    }
    // Replaces the text of the only edit field, as a user who selects all and types.
    public static void Type(int parent, string text) {
        IntPtr edit = IntPtr.Zero; string classes = "";
        EnumChildWindows((IntPtr)parent, (w, l) => { var s = new StringBuilder(99); GetClassNameW(w, s, 99); classes += s + " ";
            if (s.ToString().ToLower().Contains("edit")) edit = w; return true; }, IntPtr.Zero);
        if (edit == IntPtr.Zero) throw new Exception("No edit field among: " + classes);
        SendMessageW(edit, 0x7, IntPtr.Zero, IntPtr.Zero);
        SendMessageW(edit, 0xB1, IntPtr.Zero, (IntPtr)(-1));
        SendMessageW(edit, 0xC2, (IntPtr)1, text);
        SendMessageW(edit, 0x8, IntPtr.Zero, IntPtr.Zero);
    }
}
'@
$ui = [System.Windows.Automation.AutomationElement]
New-Item shots -ItemType Directory -Force | Out-Null
function Child($parent, $scope, $name) { $parent.FindFirst($scope, (New-Object System.Windows.Automation.PropertyCondition $ui::NameProperty, $name)) }
function Setup { Child $ui::RootElement 'Children' 'Installation de TaskbarStats' }
# Each page is a new window, so look for the window again too.
function Control($name) {
    for ($i = 0; $i -lt 60; $i++) {
        $window = Setup
        $found = if ($window) { Child $window 'Descendants' $name }
        if ($found) { return $found }
        Start-Sleep -Milliseconds 500
    }
    Shot 'missing'
    throw "Not found: $name"
}
function Press($name) { [Child]::Click((Setup).Current.NativeWindowHandle, (Control $name).Current.NativeWindowHandle) }
function Shot($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    [System.Drawing.Graphics]::FromImage($bmp).CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)
    $bmp.Save("$PWD\shots\setup-$name.png")
}
function Open($file) { runas /trustlevel:0x20000 "msiexec /i $file /l*v $PWD\msi.log" | Out-Null }
$folder = "$env:LOCALAPPDATA\Mes apps\TaskbarStats"

Open "$PWD\dist\TaskbarStats.msi"
Control 'Installer' | Out-Null
Shot 'choose'
[Child]::Type((Setup).Current.NativeWindowHandle, $folder)
Start-Sleep 1
Shot 'folder'
Press 'Installer'
Start-Sleep -Milliseconds 1200
Shot 'progress'
Control 'Terminer' | Out-Null
Shot 'done'
Check ((Running).Count -eq 0) 'the app waits for the end of the installer'
Press 'Terminer'
Start-Sleep 5
Check ((Running).Count -eq 1 -and (Running)[0].Path -eq "$folder\TaskbarStats.exe") 'it starts from the chosen folder'
Check ((Get-ItemProperty $run).TaskbarStats -eq "`"$folder\TaskbarStats.exe`"") 'it starts with Windows'

Msi '/i' "$PWD\update\TaskbarStats.msi"
Check ((Running).Count -eq 1 -and (Running)[0].Path -eq "$folder\TaskbarStats.exe") 'an update stays in the chosen folder'
Check ((Entry).Count -eq 1) 'there is one installed app'

Open "$PWD\update\TaskbarStats.msi"
Control 'Réparer' | Out-Null
Shot 'installed'
Press 'Désinstaller'
Control 'TaskbarStats est désinstallé.' | Out-Null
Shot 'removed'
Press 'Terminer'
Start-Sleep 2
Check ((Running).Count -eq 0 -and -not (Test-Path $folder) -and (Entry).Count -eq 0) 'the installer removes it too'
Check (-not (Get-ItemProperty $run -ErrorAction SilentlyContinue).TaskbarStats) 'nothing is left in the start of Windows'
