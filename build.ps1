# Builds the installer, dist\TaskbarStats-Setup.exe. Needs the .NET 10 SDK and Inno Setup 6.7 or later.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

dotnet publish TaskbarStats.csproj -c Release -o dist
if ($LASTEXITCODE) { exit $LASTEXITCODE }

# The exe contains these works; their licences must travel with it.
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME\.nuget\packages" }
$parts = @('Microsoft.Diagnostics.Tracing.TraceEvent (MIT)', (Get-Content licenses\TraceEvent.txt -Raw))
foreach ($pack in 'microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64') {
    $files = Get-ChildItem "$packages\$pack" -Directory | Sort-Object LastWriteTime | Select-Object -Last 1 |
        Get-ChildItem -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)'
    if (-not $files) { throw "No licence found for $pack" }
    foreach ($file in $files) { $parts += "$pack, $($file.Name)", (Get-Content $file -Raw) }
}
$parts -join "`n`n----------------------------------------`n`n" | Set-Content dist\THIRD-PARTY-NOTICES.txt -Encoding utf8

[xml]$props = Get-Content Directory.Build.props
& "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /Qp "/DVersion=$($props.Project.PropertyGroup.Version)" /DOutput=dist installer\setup.iss
if ($LASTEXITCODE) { exit $LASTEXITCODE }
