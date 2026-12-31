// localsend: was vom handy ankommt, erscheint neben der insel. dateien von dort kann man auch zurückschicken.
// zack liest nur den empfangs-verlauf aus localsends einstellungen, der schlüssel darin wird nicht angefasst
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Threading;

public static class LocalSend
{
    static readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"LocalSend\settings.json");
    static readonly HashSet<string> seen = new HashSet<string>();
    static DateTime stamp = DateTime.MinValue;
    static bool primed;
    static DispatcherTimer tick;
    public static Action<string, string> Received; // pfad, absender
    public static string Exe { get; private set; }

    public static void Start()
    {
        Exe = Find();
        Check();
        tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        tick.Tick += delegate { Check(); };
        tick.Start();
    }

    static void Check()
    {
        try
        {
            if (!File.Exists(file)) return;
            var changed = File.GetLastWriteTimeUtc(file);
            if (changed == stamp) return;
            var json = new JavaScriptSerializer { MaxJsonLength = 20000000 };
            var all = json.DeserializeObject(File.ReadAllText(file)) as Dictionary<string, object>;
            stamp = changed;
            object raw;
            var list = all != null && all.TryGetValue("flutter.ls_receive_history", out raw) ? raw as IEnumerable : null;
            if (list != null)
                foreach (string line in list)
                {
                    var e = json.DeserializeObject(line) as Dictionary<string, object>;
                    if (e == null || !seen.Add(Text(e, "id")) || !primed) continue;
                    var path = Text(e, "path");
                    if (path == "" || !Parts.On("localsend") || Received == null) continue;
                    path = Path.GetFullPath(path);
                    if (File.Exists(path)) Received(path, Text(e, "senderAlias"));
                }
            primed = true; // was schon da war, ist nicht neu
        }
        catch { } // localsend schreibt grad: beim nächsten mal
    }

    static string Text(Dictionary<string, object> e, string key)
    {
        object v;
        return e.TryGetValue(key, out v) && v != null ? v.ToString() : "";
    }

    // über die startmenü-verknüpfung, localsend kann überall installiert sein
    static string Find()
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                foreach (var link in Links(Environment.GetFolderPath(folder), 3))
                {
                    string target = shell.CreateShortcut(link).TargetPath;
                    if (target != null && target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(target)) return target;
                }
        }
        catch { }
        return null;
    }

    // ordner einzeln: im startmenü liegen gesperrte verknüpfungen, die sonst die ganze suche abbrechen
    static IEnumerable<string> Links(string folder, int depth)
    {
        var found = new List<string>();
        try
        {
            found.AddRange(Directory.GetFiles(folder, "*LocalSend*.lnk"));
            if (depth > 0) foreach (var sub in Directory.GetDirectories(folder)) found.AddRange(Links(sub, depth - 1));
        }
        catch { }
        return found;
    }

    public static void Send(string path)
    {
        if (Exe == null) return;
        try { Process.Start(new ProcessStartInfo(Exe, "\"" + path + "\"") { UseShellExecute = false }); }
        catch { }
    }
}
