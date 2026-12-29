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
