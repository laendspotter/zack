# tests für alles, was ohne oberfläche geht: zeiten verstehen, rechnen und einrasten. aufruf: .\test.ps1
$dir = Join-Path $env:TEMP "zack-test"
New-Item -ItemType Directory -Force $dir | Out-Null
$src = Get-Content -Raw -Encoding UTF8 "$PSScriptRoot\merker.cs"
$a = $src.IndexOf('    public static bool Parse'); $b = $src.IndexOf('    public static string Stamp')
"using System; using System.Text.RegularExpressions; public static class Merker {`n$($src.Substring($a, $b - $a))}" | Set-Content -Encoding UTF8 "$dir\parse.cs"
$src = Get-Content -Raw -Encoding UTF8 "$PSScriptRoot\widgetarten.cs"
$a = $src.IndexOf('    public static DateTime? Goal'); $b = $src.IndexOf('    static Action DaysUntil')
"using System; using System.Globalization; public static class Ziel {`n$($src.Substring($a, $b - $a))}" | Set-Content -Encoding UTF8 "$dir\ziel.cs"
@"
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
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
    static string At(Rect r) { return r.X + ";" + r.Y; }
    static void Snap()
    {
        var area = new Rect(8, 36, 1904, 1036);
        var none = new List<Rect>();
        var one = new List<Rect> { new Rect(500, 400, 194, 194) };
        Magnet.Line a, b;
        Check("frei", "300;700", At(Magnet.Pull(new Rect(300, 700, 194, 194), none, area, 0, 12, out a, out b)));
        Check("ecke", "8;36", At(Magnet.Pull(new Rect(15, 30, 194, 194), none, area, 0, 12, out a, out b)));
        Check("daneben", "694;400", At(Magnet.Pull(new Rect(701, 395, 194, 194), one, area, 0, 12, out a, out b)));
        Check("linien", "694 400", (a == null ? "-" : a.At + "") + " " + (b == null ? "-" : b.At - Magnet.Rim + ""));
        Check("eng", "682;400", At(Magnet.Pull(new Rect(688, 404, 194, 194), one, area, -12, 12, out a, out b)));
        Check("andere groesse", "694;358", At(Magnet.Pull(new Rect(690, 361, 236, 236), one, area, 0, 12, out a, out b)));
        Check("raster", "1718;133", At(Magnet.Grid(new Rect(1700, 120, 194, 194), area, 97)));
        Check("platz frei", "694;400", At(Magnet.Free(new Rect(694, 400, 194, 194), one, area, 0)));
        Check("ausweichen", "694;410", At(Magnet.Free(new Rect(650, 410, 194, 194), one, area, 0)));
        Check("negativer bildschirm", "-1912;8", At(Magnet.Pull(new Rect(-1905, 12, 194, 194), one, new Rect(-1912, 8, 1904, 1064), 0, 12, out a, out b)));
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
        Snap();
        foreach (var g in new[] { "24.12.=24.12.2027", "31.12=31.12.2026", "29.2.=29.02.2028", "1.1.2030=01.01.2030", "quatsch=-" })
        {
            var p = g.Split('=');
            var d = Ziel.Goal(p[0], new DateTime(2026, 12, 31));
            Check("datum " + p[0], p[1], d == null ? "-" : d.Value.ToString("dd.MM.yyyy"));
        }
        Console.WriteLine("{0} von {1} ok", all - bad, all);
        return bad == 0 ? 0 : 1;
    }
}
"@ | Set-Content -Encoding UTF8 "$dir\test.cs"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /r:"$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll" /out:"$dir\test.exe" "$dir\test.cs" "$dir\ziel.cs" "$PSScriptRoot\magnet.cs" "$dir\parse.cs" "$PSScriptRoot\calc.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& "$dir\test.exe"
exit $LASTEXITCODE
