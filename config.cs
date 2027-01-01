// alles, was man selber einstellen kann. eine zeile pro wert in einstellungen.txt
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

public static class Config
{
    static readonly object gate = new object();
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "einstellungen.txt");
    static readonly Dictionary<string, string> values = Load();

    static Dictionary<string, string> Load()
    {
        var found = new Dictionary<string, string>();
        try
        {
            if (File.Exists(file))
                foreach (var line in File.ReadAllLines(file))
                {
                    int at = line.IndexOf('=');
                    if (at > 0) found[line.Substring(0, at)] = line.Substring(at + 1);
                }
        }
        catch { } // dann halt alles auf standard
        return found;
    }

    public static string Get(string key, string fallback)
    {
        string v;
        lock (gate) return values.TryGetValue(key, out v) ? v : fallback;
    }

    public static void Set(string key, string value)
    {
        lock (gate)
        {
            values[key] = value;
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(temp, values.Select(p => p.Key + "=" + p.Value).ToArray());
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.WriteLine(ex.Message);
                try { File.Delete(temp); } catch { }
            }
        }
    }

    // ---------- akzentfarbe ----------

    public const string Blue = "#0A64E6";

    // ein einziger pinsel: farbe ändern = überall sofort neu
    public static readonly SolidColorBrush Accent = new SolidColorBrush(Parse(Get("akzent", Blue)) ?? Parse(Blue).Value);

    public static void SetAccent(Color c)
    {
        Accent.Color = c;
        Set("akzent", Hex(c));
    }

    public static string Hex(Color c) { return "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"); }

    // "#f60", "ff6600", "255, 102, 0" oder "rgb(255,102,0)"; null = versteht man nicht
    public static Color? Parse(string text)
    {
        var t = (text ?? "").Trim().ToLowerInvariant();
        var rgb = Regex.Match(t, @"^(?:rgb\s*\()?\s*(\d{1,3})[\s,;]+(\d{1,3})[\s,;]+(\d{1,3})\s*\)?$");
        if (rgb.Success)
        {
            var n = new[] { 1, 2, 3 }.Select(i => int.Parse(rgb.Groups[i].Value)).ToArray();
            if (n.Any(v => v > 255)) return null;
            return Color.FromRgb((byte)n[0], (byte)n[1], (byte)n[2]);
        }
        t = t.TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => new string(c, 2)));
        int hex;
        if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hex)) return null;
        return Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
    }

    // ---------- dock ----------

    public static double DockSize { get { var v = Get("dock-groesse", "mittel"); return v == "klein" ? 46 : v == "gross" ? 68 : 58; } }
    public static double DockZoom { get { var v = Get("dock-lupe", "normal"); return v == "aus" ? 1 : v == "stark" ? 2.1 : 1.75; } }

    // ---------- suche ----------

    public static readonly string[][] Engines =
    {
        new[] { "duckduckgo", "duckduckgo", "https://duckduckgo.com/?q=" }, new[] { "google", "google", "https://www.google.com/search?q=" },
        new[] { "bing", "bing", "https://www.bing.com/search?q=" }, new[] { "startpage", "startpage", "https://www.startpage.com/do/search?q=" },
    };

    public static string SearchUrl
    {
        get
        {
            var key = Get("suchmaschine", "duckduckgo");
            return (Engines.FirstOrDefault(e => e[0] == key) ?? Engines[0])[2];
        }
    }

    // ---------- timer ----------

    public static int[] Timers
    {
        get
        {
            var v = Get("timer", "5,10,25");
            return v == "1,3,5" ? new[] { 1, 3, 5 } : v == "15,30,60" ? new[] { 15, 30, 60 } : new[] { 5, 10, 25 };
        }
    }
}
