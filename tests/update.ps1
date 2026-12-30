# Clicks the update button of an old version: the latest release must replace it. Then clicks it in this version.
$ErrorActionPreference = 'Stop'
. $PSScriptRoot\desktop.ps1
$releases = 'https://github.com/DarkArena44/TaskbarStats/releases'
$page = Invoke-WebRequest "$releases/latest" -Method Head
$latest = $page.BaseResponse.RequestMessage.RequestUri.Segments[-1].TrimStart('v')
$file = Invoke-WebRequest "$releases/latest/download/TaskbarStats-Setup.exe" -Method Head -SkipHttpErrorCheck
if ($file.StatusCode -eq 404) { Write-Host "Skipped: $latest has no installer yet"; exit 0 }
$installed = "$env:LOCALAPPDATA\Programs\TaskbarStats"

function Running { @(Get-Process TaskbarStats -ErrorAction SilentlyContinue) }
# Without administrator rights, as for most users. Returns the place of the button.
function Open($exe) {
    runas /trustlevel:0x20000 $exe | Out-Null
    for ($i = 0; $i -lt 60 -and -not ((Running).Count -eq 1 -and [Win]::Visible((Running)[0].Id).Count -eq 1); $i++) { Start-Sleep -Milliseconds 500 }
    Start-Sleep 2
    $bar = [Win]::Visible((Running)[0].Id)[0]
    [Win]::SetCursorPos($bar.L + 30, [int](($bar.T + $bar.B) / 2)) | Out-Null
    [Win]::Click()
    Start-Sleep 2
    $panel = [Win]::Visible((Running)[0].Id) | Where-Object { $_.B - $_.T -gt 200 }
    if (-not $panel) { throw 'The panel did not open' }
    [Win]::SetCursorPos($panel.R - 30, $panel.T + 21) | Out-Null
}

dotnet publish TaskbarStats.csproj -c Release -o update\old -p:Version=1.0.0 --nologo -v quiet
if ($LASTEXITCODE) { throw 'The old version did not build' }
Open "$PWD\update\old\TaskbarStats.exe"
Shot 'update-button'
[Win]::Click()
$new = $null
for ($i = 0; $i -lt 90 -and -not $new; $i++) {
    if ($i -lt 6) { Shot "update-$i" }
    Start-Sleep 1
    $new = Running | Where-Object Path -eq "$installed\TaskbarStats.exe"
}
if (-not $new) { Shot 'update-failed'; throw 'The update did not start the new version' }
Write-Host "ok: updated to $($new.MainModule.FileVersionInfo.ProductVersion) in $i s"
if ($new.MainModule.FileVersionInfo.ProductVersion -notlike "$latest*") { throw "Expected $latest" }
if ((Running).Count -ne 1) { throw 'The old version still runs' }
Stop-Process $new.Id -Force
Start-Sleep 2

Open "$PWD\dist\TaskbarStats.exe"
$before = (Running)[0].Id
[Win]::Click()
Start-Sleep 2
Shot 'update-current'
Start-Sleep 8
if ((Running)[0].Id -ne $before) { throw 'It replaced the current version' }
Write-Host 'ok: the current version stays'
Stop-Process $before -Force
Start-Process "$installed\unins000.exe" /VERYSILENT -Wait
