# Installs the app, updates it while it runs, then removes it. Ends with the machine as it was.
$ErrorActionPreference = 'Stop'
$installed = "$env:LOCALAPPDATA\Programs\TaskbarStats"
$shortcut = "$([Environment]::GetFolderPath('Programs'))\TaskbarStats.lnk"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

# /qb- shows only a progress bar, as a double click does, and starts the app at the end.
function Msi($action, $file) {
    $log = "$PWD\msi.log"
    $p = Start-Process msiexec "$action `"$file`" /qb- /norestart /l*v `"$log`"" -Wait -PassThru
    if ($p.ExitCode) { Get-Content $log -Tail 80; throw "msiexec $action ended with code $($p.ExitCode)" }
    Start-Sleep 5
}
function Entry { @(Get-ItemProperty HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\* | Where-Object DisplayName -eq 'TaskbarStats') }
function Running { @(Get-Process TaskbarStats -ErrorAction SilentlyContinue) }
function Check($ok, $what) { if (-not $ok) { throw "Failed: $what" }; Write-Host "ok: $what" }

Msi '/i' "$PWD\dist\TaskbarStats.msi"
Check (Test-Path $installed\TaskbarStats.exe) 'the app is installed'
Check (Test-Path $shortcut) 'it is in the Start menu'
Check ((Entry).Count -eq 1) 'it is in the installed apps of this user'
Check ((Running).Count -eq 1 -and (Running)[0].Path -eq "$installed\TaskbarStats.exe") 'it has started'
$before = (Running)[0].Id

Set-ItemProperty $run TaskbarStats "`"$installed\TaskbarStats.exe`""
dotnet build installer -c Release -o update -p:Version=99.0.0 --nologo -v quiet
if ($LASTEXITCODE) { throw 'The update did not build' }
Msi '/i' "$PWD\update\TaskbarStats.msi"
Check ((Entry).Count -eq 1 -and (Entry)[0].DisplayVersion -eq '99.0.0') 'the update replaces the old version'
Check ((Running).Count -eq 1 -and (Running)[0].Id -ne $before) 'the update restarts the app'
Check ((Get-ItemProperty $run).TaskbarStats) 'the update keeps the start with Windows'

Msi '/x' "$PWD\update\TaskbarStats.msi"
Check ((Running).Count -eq 0) 'removing it closes the app'
Check (-not (Test-Path $installed)) 'its folder is gone'
Check (-not (Test-Path $shortcut)) 'its shortcut is gone'
Check ((Entry).Count -eq 0) 'it is no longer an installed app'
Check (-not (Get-ItemProperty $run).TaskbarStats) 'it no longer starts with Windows'
