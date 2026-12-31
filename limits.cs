// wie viel claude und codex noch übrig ist. gefragt werden nur die offiziellen programme, zack fasst keine logins an
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

public class Limit
{
    public string Who, Span, Reset;
    public int Used;
}

public static class Limits
{
    static volatile List<Limit> codex = new List<Limit>(), claude = new List<Limit>();
    static readonly Dictionary<string, int> warned = new Dictionary<string, int>();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static Thread worker;
    static DateTime asked = DateTime.MinValue;

    public static string ClaudeNote; // warum bei claude nix kommt
    public static Action<string> Warn; // kommt vom hintergrund-thread

    public static List<Limit> All { get { return claude.Concat(codex).ToList(); } }

    public static void Start()
    {
        if (worker != null) return;
        worker = new Thread(Run) { IsBackground = true };
        worker.Start();
    }

    // beim suchen nach "limit": frisch holen, aber höchstens alle 30 sekunden
    public static void Refresh()
    {
        if ((DateTime.Now - asked).TotalSeconds > 30) wake.Set();
    }

    static void Run()
    {
        while (true)
        {
            asked = DateTime.Now;
            if (Parts.On("limits"))
            {
                try { codex = Codex() ?? codex; } catch { }
                try { claude = Claude() ?? claude; } catch { }
                Check();
            }
            wake.WaitOne(TimeSpan.FromMinutes(5));
        }
    }

    // einmal pro schwelle melden
    static void Check()
    {
        foreach (var l in All)
        {
            int step = l.Used >= 95 ? 95 : l.Used >= 80 ? 80 : 0, before;
            warned.TryGetValue(l.Who + l.Span, out before);
            warned[l.Who + l.Span] = step;
            if (step > before && Warn != null) Warn(l.Who + " " + l.Span + Sprache.T(": noch ") + (100 - l.Used) + " %");
        }
    }

    // "claude 60 % · codex 88 %" = was beim knappsten fenster noch übrig ist
    public static string Line()
    {
        return string.Join("   ·   ", All.GroupBy(l => l.Who).Select(g => g.Key + " " + (100 - g.Max(l => l.Used)) + Sprache.T(" % übrig")).ToArray());
    }

    static ProcessStartInfo Hidden(string file, string args)
    {
        var info = new ProcessStartInfo(file, args)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath(),
            RedirectStandardInput = true, RedirectStandardOutput = true,
        };
        // wurde zack aus einer claude-session gestartet, würden die variablen das anmelden verhindern
        foreach (var key in info.EnvironmentVariables.Keys.Cast<string>().ToList())
            if (key.StartsWith("claude", StringComparison.OrdinalIgnoreCase)) info.EnvironmentVariables.Remove(key);
        return info;
    }

    // notbremse: hängt das programm, samt kindprozessen beenden
    static Timer Deadline(Process p, int seconds)
    {
        return new Timer(delegate
        {
            try
            {
                if (!p.HasExited) Process.Start(new ProcessStartInfo("taskkill", "/T /F /PID " + p.Id) { UseShellExecute = false, CreateNoWindow = true });
            }
            catch { }
        }, null, seconds * 1000, Timeout.Infinite);
    }

    // ---------- codex ----------

    static List<Limit> Codex()
    {
        using (var p = Process.Start(Hidden("cmd.exe", "/d /s /c \"codex app-server --stdio\"")))
        using (Deadline(p, 25))
        {
            var json = new JavaScriptSerializer();
            p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"zack\",\"version\":\"1.0\"}}}");
            p.StandardInput.Flush();
            List<Limit> found = null;
            string line;
            while ((line = p.StandardOutput.ReadLine()) != null)
            {
                Dictionary<string, object> m;
                try { m = json.Deserialize<Dictionary<string, object>>(line); }
                catch { continue; }
                object id;
                if (m == null || !m.TryGetValue("id", out id)) continue;
                if (Convert.ToInt32(id) == 1)
                {
                    p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"method\":\"initialized\"}");
                    p.StandardInput.WriteLine("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"account/rateLimits/read\"}");
                    p.StandardInput.Flush();
                    continue;
                }
                var limits = Dig(Dig(m, "result"), "rateLimits");
                if (limits != null)
                {
                    found = new List<Limit>();
                    foreach (var key in new[] { "primary", "secondary" })
                    {
                        var w = Dig(limits, key);
                        object used, mins, reset;
                        if (w == null || !w.TryGetValue("usedPercent", out used) || used == null) continue;
                        int minutes = w.TryGetValue("windowDurationMins", out mins) && mins != null ? Convert.ToInt32(mins) : 0;
                        var l = new Limit { Who = "codex", Used = Percent(Convert.ToDouble(used)), Span = minutes >= 1440 ? "woche" : minutes > 0 ? minutes / 60 + " h" : key };
                        if (w.TryGetValue("resetsAt", out reset) && reset != null)
                        {
                            var at = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(Convert.ToDouble(reset)).ToLocalTime();
                            l.Reset = Sprache.T("neu ") + (at.Date == DateTime.Today ? at.ToString("HH:mm") : at.ToString("d.M. HH:mm"));
                        }
                        found.Add(l);
                    }
                }
                break;
            }
            p.StandardInput.Close(); // dann beendet sich der app-server selber
            p.WaitForExit(5000);
            return found;
        }
    }

    static Dictionary<string, object> Dig(Dictionary<string, object> from, string key)
    {
        object v;
        return from != null && from.TryGetValue(key, out v) ? v as Dictionary<string, object> : null;
    }

    static int Percent(double v) { return (int)Math.Round(Math.Max(0, Math.Min(100, v))); }

    // ---------- claude ----------

    // die desktop-app bringt ihre eigene claude.exe mit, sonst die normal installierte
    static string FindClaude()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var own = Path.Combine(home, @".local\bin\claude.exe");
        if (File.Exists(own)) return own;
        var roots = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Claude\claude-code") };
        var packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
        if (Directory.Exists(packages))
            roots.AddRange(Directory.GetDirectories(packages, "Claude_*").Select(d => Path.Combine(d, @"LocalCache\Roaming\Claude\claude-code")));
        // liegt die app auf einer anderen platte, zeigt dieser ordner dorthin
        var moved = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data");
        if (Directory.Exists(moved))
            roots.AddRange(Directory.GetDirectories(moved).Select(d => Path.Combine(d, "claude-code")));
        foreach (var root in roots.Where(Directory.Exists))
            foreach (var version in Directory.GetDirectories(root).OrderByDescending(d => AsVersion(Path.GetFileName(d))))
            {
                var direct = Path.Combine(version, "claude.exe");
                if (File.Exists(direct)) return direct;
                var nested = Directory.GetDirectories(version).Select(d => Path.Combine(d, "claude.exe")).FirstOrDefault(File.Exists);
                if (nested != null) return nested;
            }
        return null;
    }

    static Version AsVersion(string name)
    {
        Version v;
        return Version.TryParse(name, out v) ? v : new Version(0, 0);
    }

    static List<Limit> Claude()
    {
        var exe = FindClaude();
        if (exe == null) { ClaudeNote = Sprache.T("claude code nicht gefunden"); return null; }
        // ohne hooks, sonst meldet sich die abfrage selber in der insel
        var info = Hidden(exe, "-p /usage --no-session-persistence --settings \"{\\\"disableAllHooks\\\":true}\"");
        using (var p = Process.Start(info))
        using (Deadline(p, 45))
        {
            p.StandardInput.Close();
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit(5000);
            var found = Parse(text);
            ClaudeNote = found.Count > 0 ? null
                // ohne abo-login kommt nur eine leere kostenrechnung
                : text.IndexOf("Not logged in", StringComparison.OrdinalIgnoreCase) >= 0 || text.Contains("Estimated cost") || text.Contains("Total cost") ? Sprache.T("claude: einmal im terminal anmelden")
                : Sprache.T("claude: antwort nicht verstanden");
            return found;
        }
    }

    // zeilen wie "Current session: 22% used · 1h 58m of 5h · resets Dec 29, 5:50pm (Europe/Berlin)"
    static List<Limit> Parse(string text)
    {
        var found = new List<Limit>();
        foreach (Match m in Regex.Matches(text, @"Current ([^:\r\n]+):\s*(\d+(?:\.\d+)?)% used(?:[^\r\n]*?resets ([^\r\n(]+))?"))
        {
            var span = m.Groups[1].Value.Trim().ToLowerInvariant();
            found.Add(new Limit
            {
                Who = "claude",
                Span = span == "session" ? "5 h" : span.Replace("week", "woche").Replace("all models", "alle"),
                Used = Percent(double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture)),
                Reset = m.Groups[3].Success ? Sprache.T("neu ") + German(m.Groups[3].Value.Trim()) : null,
            });
        }
        return found;
    }

    // "Dec 29, 5:50pm" -> "17:50", "Jan 4, 2027, 5am" -> "4.1. 05:00". unbekanntes bleibt wie es ist
    static string German(string when)
    {
        DateTime at;
        var formats = new[] { "MMM d, h:mmtt", "MMM d, htt", "MMM d, yyyy, h:mmtt", "MMM d, yyyy, htt", "h:mmtt", "htt" };
        if (!DateTime.TryParseExact(when, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AllowWhiteSpaces, out at))
            return when;
        return at.Date == DateTime.Today ? at.ToString("HH:mm") : at.ToString("d.M. HH:mm");
    }
}
