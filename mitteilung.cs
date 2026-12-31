// mitteilungen wie beim mac: karten oben rechts. auch für fertige downloads und eingesteckte sticks
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public static class Karte
{
    public class Choice { public string Text; public Action Run; }
    public static Choice Button(string text, Action run) { return new Choice { Text = text, Run = run }; }

    static readonly List<Window> open = new List<Window>();

    // seconds = 0: bleibt, bis man was drückt. nimmt nie den fokus weg
    public static void Show(string head, string body, int seconds, params Choice[] choices)
    {
        var stack = new StackPanel();
        stack.Children.Add(Merker.Line(head, 11, 0.55));
        var text = Merker.Line(body, 15, 1);
        text.Margin = new Thickness(0, 4, 0, 10);
        text.MaxHeight = 62;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(text);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        stack.Children.Add(row);
        var card = Merker.Card(stack, 320);
        var window = Merker.Float(card);
        window.Title = "zack karte";
        window.ShowActivated = false;
        window.Left = SystemParameters.WorkArea.Right - 372;
        window.Top = SystemParameters.WorkArea.Top + 30;
        for (int i = 0; i < choices.Length; i++)
        {
            var choice = choices[i];
            var button = new Border
            {
                CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand,
                Background = i == choices.Length - 1 ? Config.Accent : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Child = Merker.Line(choice.Text, 12, 1),
            };
            button.MouseLeftButtonUp += delegate
            {
                window.Close();
                try { if (choice.Run != null) choice.Run(); }
                catch { } // datei schon weg o. ä.
            };
            row.Children.Add(button);
        }
        // rechtsklick = weg, wie wegwischen
        if (seconds > 0) card.MouseRightButtonUp += delegate { window.Close(); };
        if (seconds > 0)
        {
            var gone = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            gone.Tick += delegate
            {
                if (card.IsMouseOver) return; // wer grad liest, dem nix wegziehen
                gone.Stop();
                window.Close();
            };
            gone.Start();
            window.Closed += delegate { gone.Stop(); };
        }
        window.SizeChanged += delegate { Stack(); };
        window.Closed += delegate { open.Remove(window); Stack(); };
        open.Add(window);
        window.Show();
        Feder.FadeIn(card);
    }

    // untereinander, lücken rücken nach
    static void Stack()
    {
        double top = SystemParameters.WorkArea.Top + 30;
        foreach (var w in open)
        {
            w.Top = top;
            top += Math.Max(60, w.ActualHeight - 36);
        }
    }

    // ---------- tastenkürzel ----------

    static Window sheet;

    public static void Shortcuts(string search)
    {
        if (sheet != null) { sheet.Activate(); return; }
        var stack = new StackPanel();
        var head = Merker.Line(Sprache.T("tastenkürzel"), 17, 1);
        head.Margin = new Thickness(0, 0, 0, 10);
        stack.Children.Add(head);
        foreach (var row in new[]
        {
            new[] { search, "suche" }, new[] { "win", "launchpad" }, new[] { "strg+alt+↑", "mission control" },
            new[] { "strg+alt+n", "neue notiz / erinnerung" }, new[] { "leertaste", "vorschau im explorer" },
            new[] { "← → ↑ ↓ ↵", "mission control: fenster wählen" }, new[] { "w", "mission control: fenster schließen" },
        })
        {
            var line = new DockPanel { Margin = new Thickness(0, 5, 0, 0) };
            var keys = Merker.Line(Sprache.T(row[0]), 13, 0.6);
            keys.Width = 120;
            line.Children.Add(keys);
            line.Children.Add(Merker.Line(Sprache.T(row[1]), 13, 0.95));
            stack.Children.Add(line);
        }
        var card = Merker.Card(stack, 400);
        var window = Merker.Float(card);
        window.Title = "zack kürzel";
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        bool closing = false;
        window.Closing += delegate { closing = true; };
        window.Deactivated += delegate { if (!closing) window.Close(); };
        window.KeyDown += delegate { window.Close(); };
        card.MouseLeftButtonUp += delegate { window.Close(); };
        window.Closed += delegate { sheet = null; };
        sheet = window;
        window.Show();
        window.Activate();
        Feder.FadeIn(card);
    }

    // ---------- downloads ----------

    static FileSystemWatcher watcher;
    static string watched;
    static readonly Dictionary<string, long> waiting = new Dictionary<string, long>();
    static readonly List<DateTime> recent = new List<DateTime>();
    static List<string> drives;

    static bool Temporary(string path)
    {
        var name = Path.GetFileName(path).ToLowerInvariant();
        return name.StartsWith(".") || name.StartsWith("~") || name == "desktop.ini"
            || new[] { ".crdownload", ".part", ".tmp", ".opdownload", ".partial", ".download" }.Contains(Path.GetExtension(name));
    }

    static void Watch()
    {
        var folder = Ordner.Downloads;
        if (folder == watched) return;
        watched = folder;
        if (watcher != null) watcher.Dispose();
        watcher = null;
        waiting.Clear();
        try
        {
            watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName };
            var ui = Dispatcher.CurrentDispatcher;
            Action<string> seen = path => ui.BeginInvoke((Action)(() => { if (!Temporary(path) && File.Exists(path)) waiting[path] = -1; }));
            watcher.Created += (o, e) => seen(e.FullPath);
            // browser benennen am ende um: aus "x.crdownload" wird "x"
            watcher.Renamed += (o, e) => { if (Temporary(e.OldFullPath)) seen(e.FullPath); };
            watcher.EnableRaisingEvents = true;
        }
        catch { watcher = null; watched = null; } // ordner grad weg: gleich nochmal versuchen
    }

    // fertig ist eine datei, wenn sie nicht mehr wächst, nicht leer ist und keiner mehr dran schreibt
    static void Finished()
    {
        foreach (var path in waiting.Keys.ToList())
        {
            long size;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) { waiting.Remove(path); continue; }
                size = info.Length;
                if (size == 0 || size != waiting[path] || File.Exists(path + ".part")) { waiting[path] = size; continue; }
                using (info.Open(FileMode.Open, FileAccess.Read, FileShare.Read)) { }
            }
            catch { continue; }
            waiting.Remove(path);
            recent.RemoveAll(t => DateTime.Now - t > TimeSpan.FromSeconds(20));
            recent.Add(DateTime.Now);
            // entpackt da grad was hundert dateien aus, dann nicht zupflastern
            if (recent.Count > 3 || Config.Get("download-karte", "an") != "an" || Island.Fullscreen()) continue;
            var file = path;
            Show("⬇ " + Sprache.T("download fertig"), Path.GetFileName(file), 8,
                Button(Sprache.T("im ordner"), () => Process.Start("explorer.exe", "/select,\"" + file + "\"")),
                Button(Sprache.T("öffnen"), () => Process.Start(file)));
        }
    }

    // ---------- sticks und speicherkarten ----------

    static void Plugged()
    {
        List<DriveInfo> now;
        try { now = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Removable && d.IsReady).ToList(); }
        catch { return; }
        var names = now.Select(d => d.Name).ToList();
        if (drives != null && Config.Get("stick-karte", "an") == "an")
            foreach (var d in now.Where(d => !drives.Contains(d.Name)))
            {
                var root = d.Name;
                string label;
                try { label = d.VolumeLabel.Length > 0 ? d.VolumeLabel + " (" + root.TrimEnd('\\') + ")" : root.TrimEnd('\\'); label += " · " + (d.AvailableFreeSpace >> 30) + " GB " + Sprache.T("frei"); }
                catch { label = root; }
                Show("💾 " + Sprache.T("stick eingesteckt"), label, 12, Button(Sprache.T("öffnen"), () => Process.Start("explorer.exe", root)));
            }
        drives = names;
    }

    public static void Start()
    {
        var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        tick.Tick += delegate
        {
            Watch();
            Finished();
            Plugged();
        };
        tick.Start();
    }
}
