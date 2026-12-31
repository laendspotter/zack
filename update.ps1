# neueste version holen, bauen, starten
Set-Location $PSScriptRoot
git pull --ff-only
if ($LASTEXITCODE) { Write-Host "pull ging nicht, nix geändert"; exit 1 }
if (Test-Path .\zack.exe) { & .\zuruecksetzen.ps1 }
& .\build.ps1
if ($LASTEXITCODE) { Write-Host "build ging nicht, starte die alte version"; explorer.exe "$PSScriptRoot\zack.exe"; exit 1 }
explorer.exe "$PSScriptRoot\zack.exe"
