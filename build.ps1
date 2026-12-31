$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'System.dll', 'System.Core.dll', 'System.Data.dll', 'System.Xml.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Xaml.dll', 'Microsoft.CSharp.dll', 'System.Web.Extensions.dll',
        "$fw\WPF\WindowsBase.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\PresentationFramework.dll" | ForEach-Object { "/r:$_" }
# windows-api für die media-insel
$winmd = "$env:WINDIR\System32\WinMetadata"
$runtime = (Get-ChildItem "$env:WINDIR\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1).FullName
$refs += "/r:$runtime", "/r:$fw\System.Runtime.WindowsRuntime.dll", "/r:$winmd\Windows.Foundation.winmd", "/r:$winmd\Windows.Media.winmd", "/r:$winmd\Windows.Storage.winmd", "/r:$winmd\Windows.Devices.winmd", "/r:$winmd\Windows.Graphics.winmd", "/r:$winmd\Windows.Globalization.winmd"
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:"$PSScriptRoot\zack.ico" /win32manifest:"$PSScriptRoot\app.manifest" /out:"$PSScriptRoot\zack.exe" $refs "$PSScriptRoot\zack.cs" "$PSScriptRoot\island.cs" "$PSScriptRoot\skin.cs" "$PSScriptRoot\calls.cs" "$PSScriptRoot\mac.cs" "$PSScriptRoot\winkey.cs" "$PSScriptRoot\icons.cs" "$PSScriptRoot\lyrics.cs" "$PSScriptRoot\immersive.cs" "$PSScriptRoot\guard.cs" "$PSScriptRoot\version.cs" "$PSScriptRoot\extras.cs" "$PSScriptRoot\wall.cs" "$PSScriptRoot\config.cs" "$PSScriptRoot\settings.cs" "$PSScriptRoot\ai.cs" "$PSScriptRoot\sounds.cs" "$PSScriptRoot\intro.cs" "$PSScriptRoot\path.cs" "$PSScriptRoot\themes.cs" "$PSScriptRoot\welcome.cs" "$PSScriptRoot\tutorial.cs" "$PSScriptRoot\demo.cs" "$PSScriptRoot\aisetup.cs" "$PSScriptRoot\umzug.cs" "$PSScriptRoot\calc.cs" "$PSScriptRoot\fenster.cs" "$PSScriptRoot\team.cs" "$PSScriptRoot\limits.cs" "$PSScriptRoot\finden.cs" "$PSScriptRoot\ablage.cs" "$PSScriptRoot\geraete.cs" "$PSScriptRoot\vitals.cs" "$PSScriptRoot\parken.cs" "$PSScriptRoot\localsend.cs" "$PSScriptRoot\wrapped.cs" "$PSScriptRoot\punkt.cs" "$PSScriptRoot\mini.cs" "$PSScriptRoot\fuehler.cs" "$PSScriptRoot\feder.cs" "$PSScriptRoot\haenger.cs" "$PSScriptRoot\glass.cs" "$PSScriptRoot\sprache.cs" "$PSScriptRoot\radio.cs" "$PSScriptRoot\quicklook.cs" "$PSScriptRoot\widgets.cs" "$PSScriptRoot\shot.cs" "$PSScriptRoot\ocr.cs" "$PSScriptRoot\focus.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
# kommandozeile für ai-agenten
# läuft zackctl grad (z. b. als mcp-server in codex), ist die datei gesperrt. umbenennen geht trotzdem
Get-ChildItem "$PSScriptRoot\zackctl.alt*.exe" | Remove-Item -ErrorAction SilentlyContinue
if (Test-Path "$PSScriptRoot\zackctl.exe") { Move-Item "$PSScriptRoot\zackctl.exe" "$PSScriptRoot\zackctl.alt-$PID.exe" }
& "$fw\csc.exe" /nologo /codepage:65001 /target:exe /optimize+ /out:"$PSScriptRoot\zackctl.exe" /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll "$PSScriptRoot\zackctl.cs" "$PSScriptRoot\mcp.cs" "$PSScriptRoot\version.cs"
exit $LASTEXITCODE
