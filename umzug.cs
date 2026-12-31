// umzug: programm-ordner von c: auf eine andere platte schieben. am alten platz bleibt eine
// verknüpfung (junction), die programme merken nix. steckt in zack und baut auch allein (L:\umzug)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WF = System.Windows.Forms;

public static class Umzug
{
    const string Alt = ".umzug-alt", Neu = ".umzug-neu";

    // bekannte programme: name, ordner
    public static readonly string[][] Known =
    {
        new[] { "discord", @"%LOCALAPPDATA%\Discord" },
        new[] { Sprache.T("discord (daten)"), @"%APPDATA%\discord" },
        new[] { "roblox", @"%LOCALAPPDATA%\Roblox" },
        new[] { Sprache.T("epic games launcher (daten)"), @"%LOCALAPPDATA%\EpicGamesLauncher" },
        new[] { "modrinth (minecraft)", @"%APPDATA%\ModrinthApp" },
        new[] { "minecraft", @"%APPDATA%\.minecraft" },
        new[] { "curseforge", @"%USERPROFILE%\curseforge" },
        new[] { "spotify", @"%APPDATA%\Spotify" },
        new[] { "whatsapp / teams cache", @"%APPDATA%\Microsoft\Teams" },
    };

    static string ListFile
    {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"zack-umzug\liste.txt"); }
    }

    // umgezogene ordner: [0] = alter platz (jetzt verknüpfung), [1] = wo die dateien liegen
    public static List<string[]> Moved()
    {
        if (!File.Exists(ListFile)) return new List<string[]>();
        return File.ReadAllLines(ListFile, Encoding.UTF8).Select(l => l.Split('\t')).Where(p => p.Length == 2).ToList();
    }

    static void Remember(string source, string dest)
    {
        var all = Moved().Where(p => !Same(p[0], source)).ToList();
        if (dest != null) all.Add(new[] { source, dest });
        Directory.CreateDirectory(Path.GetDirectoryName(ListFile));
        File.WriteAllLines(ListFile, all.Select(p => p[0] + "\t" + p[1]).ToArray(), Encoding.UTF8);
    }

    static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool Inside(string child, string parent) { return (child + "\\").StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }

    public static string Full(string path) { return Path.GetFullPath(Environment.ExpandEnvironmentVariables(path)).TrimEnd('\\'); }

    public static bool IsLink(string path)
    {
        return Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }

    // warum dieser ordner nicht geht, null = geht
    public static string Blocked(string source)
    {
        if (source.StartsWith(@"\\") || source.Contains("%")) return Sprache.T("netzwerkpfade und pfade mit % gehen nicht");
        if (Path.GetPathRoot(source).TrimEnd('\\').Length >= source.Length) return Sprache.T("ein ganzes laufwerk geht nicht");
        if (!Directory.Exists(source)) return Sprache.T("den ordner gibts nicht");
        if (IsLink(source)) return Sprache.T("ist schon eine verknüpfung (wahrscheinlich schon umgezogen)");

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (Inside(source, windows)) return Sprache.T("am windows-ordner wird nix rumgeschoben");
        // diese ordner selbst (und alles darüber) bleiben, wo sie sind
        var keep = new[]
        {
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments,
        }.Select(f => Environment.GetFolderPath(f)).Where(p => p.Length > 0).ToList();
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        keep.AddRange(new[] { Path.Combine(local, "Microsoft"), Path.Combine(local, "Packages"), Path.Combine(local, "Programs"), Path.Combine(local, "Temp"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft") });
        if (keep.Any(k => Inside(k, source))) return Sprache.T("das ist ein systemordner. nimm den ordner vom einzelnen programm darin");
        if (Inside(source, Path.Combine(local, "Packages")) || source.IndexOf(@"\WindowsApps", StringComparison.OrdinalIgnoreCase) >= 0)
            return Sprache.T("store-apps verschiebt man in den windows-einstellungen, nicht hier");
        if (Inside(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'), source)) return Sprache.T("darin läuft dieses tool selber");
        return null;
    }

    // ---------- dateien durchgehen (auch pfade über 260 zeichen) ----------

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Find
    {
        public uint Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        public uint SizeHigh, SizeLow, Reserved0, Reserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string Short;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileW(string path, out Find data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool FindNextFileW(IntPtr h, out Find data);
    [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);

    // relativer pfad -> größe. links = gefundene verknüpfungen darin
    static Dictionary<string, long> Walk(string root, List<string> links)
    {
        var files = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var todo = new Stack<string>();
        todo.Push("");
        while (todo.Count > 0)
        {
            var rel = todo.Pop();
            Find data;
            var h = FindFirstFileW(@"\\?\" + root + rel + @"\*", out data);
            if (h == new IntPtr(-1)) throw new IOException(Sprache.T("kann nicht lesen: ") + root + rel);
            try
            {
                do
                {
                    if (data.Name == "." || data.Name == "..") continue;
                    var name = rel + "\\" + data.Name;
                    bool dir = (data.Attributes & 0x10) != 0;
                    // nur echte verknüpfungen (junction, symlink), nicht z. b. komprimierte dateien
                    bool link = (data.Attributes & 0x400) != 0 && (data.Reserved0 == 0xA0000003 || data.Reserved0 == 0xA000000C);
                    if (link) { links.Add(name); continue; }
                    if (dir) todo.Push(name);
                    else files[name] = ((long)data.SizeHigh << 32) | data.SizeLow;
                } while (FindNextFileW(h, out data));
            }
            finally { FindClose(h); }
        }
        return files;
    }

    public static long Size(string path) { return Walk(path, new List<string>()).Values.Sum(); }

    public static string Nice(long bytes)
    {
        return bytes >= 1L << 30 ? (bytes / (double)(1L << 30)).ToString("0.0") + " gb" : Math.Max(1, bytes >> 20) + " mb";
    }

    // ---------- werkzeug ----------

    static int Run(string exe, string args)
    {
        var p = Process.Start(new ProcessStartInfo(exe, args) { CreateNoWindow = true, UseShellExecute = false });
        p.WaitForExit();
        return p.ExitCode;
    }

    static string Cmd { get { return Path.Combine(Environment.SystemDirectory, "cmd.exe"); } }

    static void Copy(string from, string to)
    {
        int code = Run(Path.Combine(Environment.SystemDirectory, "robocopy.exe"),
            "\"" + from + "\" \"" + to + "\" /E /COPY:DAT /DCOPY:DAT /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP");
        if (code >= 8) throw new IOException(Sprache.T("kopieren ging schief (robocopy ") + code + ")");
        var a = Walk(from, new List<string>());
        var b = Walk(to, new List<string>());
        long size;
        if (a.Any(f => !b.TryGetValue(f.Key, out size) || size != f.Value)) throw new IOException(Sprache.T("die kopie ist nicht vollständig"));
    }

    static void Delete(string path)
    {
        Run(Cmd, "/d /c rmdir /s /q \"" + path + "\"");
    }

    // programme, die aus dem ordner laufen
    static List<Process> Running(string folder)
    {
        var found = new List<Process>();
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.Id != Process.GetCurrentProcess().Id && Inside(p.MainModule.FileName, folder)) found.Add(p); }
            catch (Exception) { } // systemprozesse lassen sich nicht anschauen
        }
        return found;
    }

    static void Stop(string folder)
    {
        for (int round = 0; round < 3; round++)
        {
            var running = Running(folder);
            if (running.Count == 0) return;
            foreach (var p in running)
            {
                try { p.Kill(); p.WaitForExit(5000); }
                catch (Exception) { } // schon weg
            }
            Thread.Sleep(700);
        }
    }

    static void Rename(string from, string to)
    {
        for (int i = 0; ; i++)
        {
            try { Directory.Move(from, to); return; }
            catch (Exception)
            {
                if (i >= 5) throw new IOException(Sprache.T("der ordner wird noch benutzt. programm komplett beenden (auch unten rechts) und nochmal"));
                Thread.Sleep(600);
            }
        }
    }

    static void Alone(Action work)
    {
        bool first;
        using (new Mutex(true, "zack-umzug", out first))
        {
            if (!first) throw new InvalidOperationException(Sprache.T("es läuft schon ein umzug"));
            work();
        }
    }

    // ---------- umziehen und zurück ----------

    // verschiebt source nach <ziel>\<ordnername>. bei jedem fehler bleibt alles, wie es war
    public static void Move(string source, string target, Action<string> step)
    {
        Alone(() =>
        {
            source = Full(source);
            target = Full(target);
            var why = Blocked(source);
            if (why != null) throw new InvalidOperationException(why);
            if (target.StartsWith(@"\\") || target.Contains("%")) throw new InvalidOperationException(Sprache.T("ziel muss eine platte in diesem pc sein"));
            var dest = Path.Combine(target, Path.GetFileName(source));
            if (Inside(dest, source) || Inside(source, dest)) throw new InvalidOperationException(Sprache.T("ziel und quelle liegen ineinander"));
            if (Directory.Exists(dest) || File.Exists(dest)) throw new InvalidOperationException(Sprache.T("am ziel gibts schon: ") + dest);
            var old = source + Alt;
            if (Directory.Exists(old)) throw new InvalidOperationException(Sprache.T("von einem abgebrochenen umzug liegt noch da: ") + old);

            step(Sprache.T("schaue den ordner an …"));
            var links = new List<string>();
            long size = Walk(source, links).Values.Sum();
            if (links.Count > 0) throw new InvalidOperationException(Sprache.T("darin sind selber verknüpfungen, das wäre nicht sicher: ") + links[0]);
            var drive = new DriveInfo(Path.GetPathRoot(dest));
            if (drive.DriveType == DriveType.Network) throw new InvalidOperationException(Sprache.T("netzlaufwerke gehen nicht"));
            if (drive.AvailableFreeSpace < size + (200L << 20)) throw new InvalidOperationException(Sprache.T("am ziel ist zu wenig platz (") + Nice(size) + Sprache.T(" nötig)"));

            step(Sprache.T("beende das programm …"));
            Stop(source);
            Rename(source, old); // klappt nur, wenn nix mehr darin offen ist
            bool linked = false;
            try
            {
                step(Sprache.T("kopiere ") + Nice(size) + " …");
                Directory.CreateDirectory(target);
                Copy(old, dest);
                step(Sprache.T("setze die verknüpfung …"));
                Run(Cmd, "/d /c mklink /J \"" + source + "\" \"" + dest + "\"");
                if (!IsLink(source)) throw new IOException(Sprache.T("verknüpfung ging nicht (das quell-laufwerk muss ntfs sein)"));
                linked = true;
                Remember(source, dest);
            }
            catch (Exception)
            {
                if (linked || IsLink(source)) Directory.Delete(source);
                if (Directory.Exists(dest)) Delete(dest);
                Rename(old, source);
                throw;
            }
            step(Sprache.T("räume auf …"));
            Delete(old);
        });
    }

    public static void Back(string source, Action<string> step)
    {
        Alone(() =>
        {
            source = Full(source);
            var entry = Moved().FirstOrDefault(p => Same(p[0], source));
            if (entry == null) throw new InvalidOperationException(Sprache.T("der ordner steht nicht in der liste"));
            var dest = entry[1];
            if (!Directory.Exists(dest)) throw new InvalidOperationException(Sprache.T("die dateien sind nicht da (platte dran?): ") + dest);
            if (Directory.Exists(source) && !IsLink(source)) throw new InvalidOperationException(Sprache.T("am alten platz liegt wieder ein echter ordner (neu installiert?): ") + source);
            var fresh = source + Neu;
            if (Directory.Exists(fresh)) Delete(fresh);
            var drive = new DriveInfo(Path.GetPathRoot(source));
            var links = new List<string>();
            long size = Walk(dest, links).Values.Sum();
            if (links.Count > 0) throw new InvalidOperationException(Sprache.T("darin liegen inzwischen verknüpfungen, die gingen beim kopieren verloren: ") + links[0]);
            if (drive.AvailableFreeSpace < size + (200L << 20)) throw new InvalidOperationException(Sprache.T("zu wenig platz zum zurückholen (") + Nice(size) + ")");

            step(Sprache.T("beende das programm …"));
            Stop(source);
            Stop(dest);
            step(Sprache.T("hole ") + Nice(size) + Sprache.T(" zurück …"));
            try { Copy(dest, fresh); }
            catch (Exception) { if (Directory.Exists(fresh)) Delete(fresh); throw; }
            if (Directory.Exists(source)) Directory.Delete(source); // nur die verknüpfung, nicht der inhalt
            Rename(fresh, source);
            Remember(source, null);
            step(Sprache.T("räume auf …"));
            Delete(dest);
        });
    }
}

public class UmzugWindow : Window
{
    readonly Brush fg = Solid("#F5F5F7"), dim = Solid("#A0A0A8"), card = Solid("#16FFFFFF"), accent = Solid("#0A84FF");
    readonly StackPanel apps = new StackPanel(), moved = new StackPanel();
    readonly TextBlock targetText = new TextBlock(), status = new TextBlock();
    readonly List<string[]> extra = new List<string[]>(); // selber ausgewählte ordner
    readonly HashSet<string> chosen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string target = "";
    bool busy;

    static SolidColorBrush Solid(string hex) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); }

    public UmzugWindow()
    {
        Title = "umzug";
        Width = 600;
        Height = Math.Min(640, SystemParameters.WorkArea.Height - 40);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.CanMinimize;
        Background = Solid("#1E1E24");
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.DriveType == DriveType.Fixed && d.IsReady
            && !d.Name.StartsWith(Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase));
        if (drive != null) target = drive.Name + "Programme";

        var page = new StackPanel { Margin = new Thickness(24, 18, 24, 18) };
        page.Children.Add(Text("umzug", 22, fg, true));
        page.Children.Add(Text(Sprache.T("schiebt programme auf eine andere platte. am alten platz bleibt eine verknüpfung, die programme merken nix."), 12.5, dim, false));
        page.Children.Add(Head(Sprache.T("1. was")));
        page.Children.Add(apps);
        page.Children.Add(Button(Sprache.T("anderer ordner …"), card, PickSource));
        page.Children.Add(Head(Sprache.T("2. wohin")));
        targetText.Foreground = fg;
        targetText.FontSize = 13.5;
        targetText.Margin = new Thickness(0, 0, 0, 6);
        page.Children.Add(targetText);
        page.Children.Add(Button(Sprache.T("ziel wählen …"), card, PickTarget));
        var go = Button("umziehen", accent, Start);
        go.Margin = new Thickness(0, 18, 0, 0);
        page.Children.Add(go);
        status.Foreground = dim;
        status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(0, 8, 0, 0);
        page.Children.Add(status);
        page.Children.Add(Head(Sprache.T("schon umgezogen")));
        page.Children.Add(moved);
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        Closing += (o, e) =>
        {
            if (!busy) return;
            e.Cancel = true; // mitten im kopieren nicht zumachen
            status.Text = Sprache.T("erst fertig werden lassen");
        };
        Fill();
    }

    TextBlock Text(string text, double size, Brush color, bool bold)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
    }

    TextBlock Head(string text)
    {
        var t = Text(text, 12, dim, true);
        t.Margin = new Thickness(0, 16, 0, 6);
        return t;
    }

    Border Button(string text, Brush back, Action click)
    {
        var label = Text(text, 13.5, fg, false);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { MinHeight = 32, CornerRadius = new CornerRadius(9), Background = back, Padding = new Thickness(14, 0, 14, 0), Cursor = Cursors.Hand, Child = label };
        b.MouseLeftButtonUp += delegate { if (!busy) click(); };
        return b;
    }

    void Fill()
    {
        targetText.Text = target.Length == 0 ? Sprache.T("noch kein ziel") : target;
        apps.Children.Clear();
        var rows = Umzug.Known.Concat(extra).Select(k => new[] { k[0], Umzug.Full(k[1]) })
            .Where(k => Directory.Exists(k[1]) && !Umzug.IsLink(k[1])).ToList();
        foreach (var k in rows)
        {
            string path = k[1];
            var size = Text("…", 12, dim, false);
            var line = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(size, System.Windows.Controls.Dock.Right);
            line.Children.Add(size);
            var box = new CheckBox { IsChecked = chosen.Contains(path), Foreground = fg, VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = path, Content = k[0] };
            box.Checked += delegate { chosen.Add(path); };
            box.Unchecked += delegate { chosen.Remove(path); };
            line.Children.Add(box);
            apps.Children.Add(new Border { Background = card, CornerRadius = new CornerRadius(9), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 0, 4), Child = line });
            ThreadPool.QueueUserWorkItem(delegate
            {
                string s;
                try { s = Umzug.Nice(Umzug.Size(path)); }
                catch (Exception) { s = "?"; }
                Dispatcher.BeginInvoke((Action)(() => size.Text = s));
            });
        }
        if (rows.Count == 0) apps.Children.Add(Text(Sprache.T("nix bekanntes gefunden, nimm „anderer ordner“"), 12.5, dim, false));

        moved.Children.Clear();
        foreach (var m in Umzug.Moved())
        {
            string source = m[0];
            var back = Button(Sprache.T("zurückholen"), card, () => Work(new[] { source }, true));
            var line = new DockPanel();
            DockPanel.SetDock(back, System.Windows.Controls.Dock.Right);
            line.Children.Add(back);
            line.Children.Add(Text(source + "\n→ " + m[1], 12, fg, false));
            moved.Children.Add(new Border { Margin = new Thickness(0, 0, 0, 8), Child = line });
        }
        if (moved.Children.Count == 0) moved.Children.Add(Text(Sprache.T("noch nix"), 12.5, dim, false));
    }

    static string Browse(string title, string start)
    {
        using (var dialog = new WF.FolderBrowserDialog { Description = title, SelectedPath = start })
            return dialog.ShowDialog() == WF.DialogResult.OK ? dialog.SelectedPath : null;
    }

    void PickSource()
    {
        var path = Browse(Sprache.T("welchen ordner umziehen?"), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if (path == null) return;
        path = Umzug.Full(path);
        var why = Umzug.Blocked(path);
        status.Text = why ?? "";
        if (why != null) return;
        if (!Umzug.Known.Concat(extra).Any(k => string.Equals(Umzug.Full(k[1]), path, StringComparison.OrdinalIgnoreCase)))
            extra.Add(new[] { Path.GetFileName(path), path });
        chosen.Add(path);
        Fill();
    }

    void PickTarget()
    {
        var path = Browse(Sprache.T("wohin damit? der ordner vom programm kommt da rein"), target);
        if (path == null) return;
        target = path;
        Fill();
    }

    void Start()
    {
        if (chosen.Count == 0) { status.Text = Sprache.T("erst oben was anhaken"); return; }
        if (target.Length == 0) { status.Text = Sprache.T("erst ein ziel wählen"); return; }
        var list = chosen.ToArray();
        if (MessageBox.Show(this, Sprache.T("diese ordner nach ") + target + Sprache.T(" umziehen?\n\n") + string.Join("\n", list) + Sprache.T("\n\nlaufende programme daraus werden beendet."),
            "umzug", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        Work(list, false);
    }

    void Work(string[] sources, bool back)
    {
        busy = true;
        var to = target;
        var thread = new Thread(() =>
        {
            var errors = new List<string>();
            foreach (var source in sources)
            {
                var name = Path.GetFileName(source);
                Action<string> step = s => Dispatcher.BeginInvoke((Action)(() => status.Text = name + ": " + s));
                try
                {
                    if (back) Umzug.Back(source, step);
                    else Umzug.Move(source, to, step);
                }
                catch (Exception ex) { errors.Add(name + ": " + ex.Message); }
            }
            Dispatcher.BeginInvoke((Action)(() =>
            {
                busy = false;
                chosen.Clear();
                Fill();
                status.Text = errors.Count == 0 ? Sprache.T("fertig ✓") : string.Join("\n", errors);
            }));
        });
        thread.Start(); // kein hintergrund-thread: beim beenden läuft der umzug noch zu ende
    }

#if ALLEINE
    // ohne fenster: umzug.exe --umziehen <ordner> <ziel>  |  umzug.exe --zurueck <ordner>
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0) { new Application().Run(new UmzugWindow()); return 0; }
        try
        {
            if (args.Length == 3 && args[0] == "--umziehen") Umzug.Move(args[1], args[2], Console.WriteLine);
            else if (args.Length == 2 && args[0] == "--zurueck") Umzug.Back(args[1], Console.WriteLine);
            else { Console.WriteLine("umzug.exe --umziehen <ordner> <ziel> | --zurueck <ordner>"); return 2; }
            Console.WriteLine("fertig");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
    }
#endif
}
