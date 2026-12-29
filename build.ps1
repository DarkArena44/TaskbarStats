# Builds the installer, dist\TaskbarStats.msi. Needs the .NET 10 SDK.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

# Inter (SIL Open Font License) is the free font closest to the one macOS uses.
if (-not (Test-Path fonts\Inter-Regular.ttf)) {
    $zip = Join-Path ([IO.Path]::GetTempPath()) 'Inter-4.1.zip'
    $folder = Join-Path ([IO.Path]::GetTempPath()) 'Inter-4.1'
    Invoke-WebRequest 'https://github.com/rsms/inter/releases/download/v4.1/Inter-4.1.zip' -OutFile $zip
    $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
    if ($hash -ne '9883FDD4A49D4FB66BD8177BA6625EF9A64AA45899767DDE3D36AA425756B11E') { throw "Unexpected Inter-4.1.zip: $hash" }
    Expand-Archive $zip $folder -Force
    New-Item fonts -ItemType Directory -Force | Out-Null
    foreach ($weight in 'Regular', 'Medium', 'SemiBold', 'Bold') { Copy-Item "$folder\extras\ttf\Inter-$weight.ttf" fonts }
    Copy-Item "$folder\LICENSE.txt" fonts\Inter-LICENSE.txt
}

dotnet publish TaskbarStats.csproj -c Release -o dist
if ($LASTEXITCODE) { exit $LASTEXITCODE }

# The exe contains these works; their licences must travel with it.
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { "$HOME\.nuget\packages" }
$parts = @('Inter font', (Get-Content fonts\Inter-LICENSE.txt -Raw), 'Microsoft.Diagnostics.Tracing.TraceEvent (MIT)', (Get-Content licenses\TraceEvent.txt -Raw))
foreach ($pack in 'microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64') {
    $files = Get-ChildItem "$packages\$pack" -Directory | Sort-Object LastWriteTime | Select-Object -Last 1 |
        Get-ChildItem -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)'
    if (-not $files) { throw "No licence found for $pack" }
    foreach ($file in $files) { $parts += "$pack, $($file.Name)", (Get-Content $file -Raw) }
}
$parts -join "`n`n----------------------------------------`n`n" | Set-Content dist\THIRD-PARTY-NOTICES.txt -Encoding utf8

dotnet build installer -c Release -o dist
if ($LASTEXITCODE) { exit $LASTEXITCODE }
