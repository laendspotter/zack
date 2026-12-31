# tests für alles, was ohne oberfläche geht: zeiten verstehen und rechnen. aufruf: .\test.ps1
$dir = Join-Path $env:TEMP "zack-test"
New-Item -ItemType Directory -Force $dir | Out-Null
$src = Get-Content -Raw -Encoding UTF8 "$PSScriptRoot\merker.cs"
$a = $src.IndexOf('    public static bool Parse'); $b = $src.IndexOf('    public static string Stamp')
"using System; using System.Text.RegularExpressions; public static class Merker {`n$($src.Substring($a, $b - $a))}" | Set-Content -Encoding UTF8 "$dir\parse.cs"
@"
using System;
using System.Globalization;
public static class Sprache { public static string T(string s) { return s; } }
class Test
{
    static int bad, all;
    static readonly DateTime Now = new DateTime(2026, 12, 31, 17, 0, 0); // ein donnerstag

    static void Time(string line, string expected)
    {
        DateTime when; string what, every;
        var got = Merker.Parse(line, Now, out when, out what, out every) ? when.ToString("dd.MM HH:mm", CultureInfo.InvariantCulture) + " " + what + (every == "" ? "" : " /" + every) : "-";
        Check(line, expected, got.Trim());
    }
    static void Sum(string q, string expected)
    {
        string show, copy;
        Check(q, expected, Calc.Try(q, out show, out copy) ? show : "-");
    }
    static void Check(string q, string expected, string got)
    {
        all++;
        if (got == expected) return;
        bad++;
        Console.WriteLine("FALSCH  {0}: {1} statt {2}", q, got, expected);
    }
    static int Main()
    {
        CultureInfo.DefaultThreadCurrentCulture = System.Threading.Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        Time("in 10 min pizza", "31.12 17:10 pizza");
        Time("pizza in 2h", "31.12 19:00 pizza");
        Time("in einer stunde los", "31.12 18:00 los");
        Time("in 3 tagen müll", "03.01 17:00 müll");
        Time("um 18:30 zocken", "31.12 18:30 zocken");
        Time("um 9 wecken", "31.12 21:00 wecken");
        Time("um halb 9 zocken", "31.12 20:30 zocken");
        Time("heute abend um 8 uhr film", "31.12 20:00 film");
        Time("morgen 9 uhr mathe", "01.01 09:00 mathe");
        Time("übermorgen 10 uhr zahnarzt", "02.01 10:00 zahnarzt");
        Time("freitag 15 uhr training", "01.01 15:00 training");
        Time("donnerstag 18 uhr heute nicht", "31.12 18:00 donnerstag nicht");
        Time("jeden donnerstag 18 uhr probe", "31.12 18:00 probe /w");
        Time("jeden tag um 8 zähne", "31.12 20:00 zähne /d");
        Time("call mom at 5pm", "01.01 17:00 call mom");
        Time("3 eier kaufen", "-");
        Time("version 1.2.3 testen", "-");
        Time("um 25 uhr x", "-");
        Time("in 5 s-bahnen", "-");
        Sum("20% von 80", "16");
        Sum("wurzel(16)+1", "5");
        Sum("5 ft in m", "1.524 m");
        Sum("2 ha in m2", "20000 m2");
        Sum("kw", "kw 53");
        Sum("firefox", "-");
        Console.WriteLine("{0} von {1} ok", all - bad, all);
        return bad == 0 ? 0 : 1;
    }
}
"@ | Set-Content -Encoding UTF8 "$dir\test.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /out:"$dir\test.exe" "$dir\test.cs" "$dir\parse.cs" "$PSScriptRoot\calc.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& "$dir\test.exe"
exit $LASTEXITCODE
