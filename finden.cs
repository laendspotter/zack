// dateisuche und zwischenablage-verlauf für die suche
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

// eigene kleine liste aller dateinamen. windows-suche kennt nur die benutzerordner, die spiele-platten fehlen da
public static class Files
{
    public class Item { public string Path, Name, Lower; }

    static volatile List<Item> all = new List<Item>();
    static DateTime built = DateTime.MinValue;
    static int building;
    const int Max = 150000;

    static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "windows", "program files", "program files (x86)", "programdata", "appdata", "node_modules", "$recycle.bin",
        "system volume information", "steamlibrary", "steamapps", "windowsapps", "temp", "cache", "__pycache__", "obj",
    };

    // höchstens alle 10 minuten neu, im hintergrund
    public static void Update()
    {
        if ((DateTime.Now - built).TotalMinutes < 10 || Interlocked.Exchange(ref building, 1) == 1) return;
        var t = new Thread(delegate()
        {
            try { all = Read(); built = DateTime.Now; }
            catch { }
            finally { Interlocked.Exchange(ref building, 0); }
        }) { IsBackground = true, Priority = ThreadPriority.Lowest };
        t.Start();
    }

    static List<Item> Read()
    {
        var found = new List<Item>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        // erst die eigenen ordner (tief), dann die anderen platten (flacher)
        foreach (var dir in new[] { "Desktop", "Downloads", "Documents", "Pictures", "Videos", "Music", "OneDrive" })
            Walk(new DirectoryInfo(Path.Combine(home, dir)), 7, found, seen);
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
            if (!drive.Name.StartsWith(Path.GetPathRoot(home), StringComparison.OrdinalIgnoreCase))
                Walk(drive.RootDirectory, 4, found, seen);
        return found;
    }

    static void Walk(DirectoryInfo dir, int depth, List<Item> found, HashSet<string> seen)
    {
        if (found.Count >= Max) return;
        try
        {
            foreach (var e in dir.EnumerateFileSystemInfos())
            {
                if (found.Count >= Max) return;
                if ((e.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0 || e.Name.StartsWith(".")) continue;
                var sub = e as DirectoryInfo;
                if (sub != null && (Skip.Contains(e.Name) || (e.Attributes & FileAttributes.ReparsePoint) != 0)) continue;
                if (!seen.Add(e.FullName)) continue;
                found.Add(new Item { Path = e.FullName, Name = e.Name, Lower = e.Name.ToLowerInvariant() });
                if (sub != null && depth > 1) Walk(sub, depth - 1, found, seen);
            }
        }
        catch { } // kein zugriff
    }

    // alle wörter müssen im namen vorkommen, anfangs-treffer zuerst
    public static List<Item> Find(string q, int count)
    {
        var words = q.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return new List<Item>();
        return all.Where(i => words.All(w => i.Lower.Contains(w)))
            .OrderByDescending(i => i.Lower.StartsWith(words[0], StringComparison.Ordinal))
            .ThenBy(i => i.Name.Length)
            .Take(count).ToList();
    }
}

// die letzten 30 kopierten texte. nur im arbeitsspeicher, nix landet auf der platte
public static class Clips
{
    public static readonly List<string> All = new List<string>();
    static HwndSource window;

    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);

    public static void Start()
    {
        if (window != null) return;
        window = new HwndSource(new HwndSourceParameters(Sprache.T("zack zwischenablage")) { Width = 0, Height = 0, WindowStyle = 0 });
        window.AddHook(Hook);
        AddClipboardFormatListener(window.Handle);
    }

    static IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == 0x031D) Later(80, Read); // kurz warten, die kopierende app hält sie oft noch fest
        return IntPtr.Zero;
    }

    static void Later(int ms, Action what)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += delegate { t.Stop(); what(); };
        t.Start();
    }

    static void Read()
    {
        try
        {
            var data = Clipboard.GetDataObject();
            if (data == null || Secret(data) || !Clipboard.ContainsText()) return;
            var text = Clipboard.GetText();
            if (text.Trim().Length == 0 || text.Length > 100000) return;
            All.Remove(text);
            All.Insert(0, text);
            if (All.Count > 30) All.RemoveAt(30);
        }
        catch { } // belegt: dann halt nicht
    }

    // passwort-manager markieren ihre einträge so, die merken wir uns nicht
    static bool Secret(IDataObject data)
    {
        if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
        if (!data.GetDataPresent("CanIncludeInClipboardHistory")) return false;
        var s = data.GetData("CanIncludeInClipboardHistory") as MemoryStream;
        return s != null && s.ReadByte() == 0;
    }

    // rein in die zwischenablage und im vorherigen fenster einfügen
    public static void Paste(string text, IntPtr target)
    {
        Clipboard.SetDataObject(text, true);
        if (target == IntPtr.Zero) return;
        Later(160, delegate
        {
            SetForegroundWindow(target);
            keybd_event(0x11, 0, 0, IntPtr.Zero);
            keybd_event(0x56, 0, 0, IntPtr.Zero);
            keybd_event(0x56, 0, 2, IntPtr.Zero);
            keybd_event(0x11, 0, 2, IntPtr.Zero);
        });
    }
}
