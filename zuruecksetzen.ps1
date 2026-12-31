# notfall: skin weg, taskleiste und altes hintergrundbild wieder her
Get-Process zack -ErrorAction SilentlyContinue | Where-Object Path -eq "$PSScriptRoot\zack.exe" | Stop-Process
Start-Sleep 1
Start-Process "$PSScriptRoot\zack.exe" -ArgumentList '--restore' -Wait
