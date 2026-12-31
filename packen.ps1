# baut das zip zum weitergeben. nur diese dateien kommen rein, nix persönliches
$ErrorActionPreference = 'Stop'
$dist = "$PSScriptRoot\dist"
$out = "$dist\zack"
if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force "$out\fonts", "$out\quellcode" | Out-Null
Copy-Item "$PSScriptRoot\zack.exe", "$PSScriptRoot\zackctl.exe", "$PSScriptRoot\LIESMICH.txt", "$PSScriptRoot\zuruecksetzen.cmd" $out
Copy-Item "$PSScriptRoot\fonts\*" "$out\fonts"
# AGENTS.md ohne den abschnitt, der nur für diesen pc gilt
$agents = [IO.File]::ReadAllText("$PSScriptRoot\AGENTS.md")
[IO.File]::WriteAllText("$out\AGENTS.md", (($agents -split '(?m)^## zack \(Status')[0].TrimEnd() + "`n"))
Copy-Item "$PSScriptRoot\*.cs", "$PSScriptRoot\build.ps1", "$PSScriptRoot\zack.ico", "$PSScriptRoot\app.manifest" "$out\quellcode"
# build.ps1 legt die exe neben sich ab, die schrift muss dann auch dort liegen
Copy-Item -Recurse "$PSScriptRoot\fonts" "$out\quellcode\fonts"
if (Test-Path "$dist\zack.zip") { Remove-Item -Force "$dist\zack.zip" }
Compress-Archive -Path $out -DestinationPath "$dist\zack.zip"
"fertig: $dist\zack.zip ($([Math]::Round((Get-Item "$dist\zack.zip").Length / 1MB, 1)) MB)"
