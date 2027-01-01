// zack: alt+space, tippen, enter. apps, befehle, rechnen, websuche + media-insel oben.
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using D = System.Drawing;
using WF = System.Windows.Forms;
using Path = System.IO.Path;

public class Entry
{
    public string Name;
    public string Id;      // app-id, rechenergebnis oder suchbegriff
    public string Kind;    // "app", "calc", "web", "cmd", "win", "note", "file", "clip", "limit"
    public IntPtr Window;  // bei "win": das offene fenster
    public string Words;   // zusätzliche suchwörter für befehle
    public string Target;  // ziel der verknüpfung (falls es eine gibt)
}

public partial class Zack : Window
{
    const double PanelW = 680, BarH = 60, RowH = 42, HeadH = 28, Pad = 60, Radius = 28;
    const int MaxRows = 7, BlurPad = 40;
    const double MaxH = BarH + 2 * HeadH + MaxRows * RowH + 10;

    readonly TextBox box = new TextBox();
    readonly TextBlock placeholder = new TextBlock();
    readonly StackPanel list = new StackPanel();
    readonly Grid root = new Grid();                 // das, was beim öffnen skaliert
    readonly Grid panel = new Grid();                // die glasfläche, höhe animiert
    readonly Image backdrop = new Image();
    readonly Rectangle tint = new Rectangle();
    readonly Border shadow = new Border(), rim = new Border(), divider = new Border();
    readonly ScaleTransform zoom = new ScaleTransform(1, 1);
    readonly List<Border> rows = new List<Border>();
    readonly Border marker = new Border { Width = PanelW - 16, Height = RowH, CornerRadius = new CornerRadius(12) };
    readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
    readonly Dictionary<string, int> usage = new Dictionary<string, int>();
    readonly string usageFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "usage.txt");
    List<Entry> apps = new List<Entry>();
    List<Entry> hits = new List<Entry>();
    List<Entry> windows = new List<Entry>(); // offene fenster, beim öffnen der suche eingesammelt
    int selected;
    bool closing;
    string noteKey, noteWho; // an wen der nächste zuruf geht (null = die zuletzt aktive ai)
    Point lastMouse;
    DateTime indexed = DateTime.MinValue;
    Action appsReady;
    readonly Island island = new Island();
    readonly string islandOffFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "insel-aus");
    readonly Skin skin = new Skin();
    WinKey winKey;
    QuickLook quickLook;
    readonly string skinOffFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skin-aus");
    WF.ToolStripMenuItem skinItem;
    string confirm;        // befehl, der auf das zweite enter wartet
    bool home;             // kleines popup (win-taste im vollbild): ohne tippen die meistgenutzten apps

    static readonly Entry[] Commands =
    {
        Cmd("toggle", Sprache.T("wiedergabe / pause"), "play pause musik stopp"),
        Cmd("next", Sprache.T("nächster titel"), "next skip weiter lied song"),
        Cmd("prev", Sprache.T("vorheriger titel"), "previous zurück lied song"),
        Cmd("skin", Sprache.T("mac-skin an / aus"), "skin dock leiste schreibtisch"),
        Cmd("settings", Sprache.T("zack einstellungen"), "einstellungen zack settings optionen anpassen schrift farbe hintergrund hotkey"),
        Cmd("umzug", Sprache.T("umzug: programme auf andere platte"), "umziehen verschieben auslagern platz speicher discord roblox laufwerk"),
        Cmd("wrapped", "pc wrapped", Sprache.T("wrapped rückblick statistik bildschirmzeit monat")),
        Cmd("focus", Sprache.T("fokus-modus an / aus"), "fokus focus konzentrieren abdunkeln dim"),
        Cmd("lock", Sprache.T("bildschirm sperren"), "lock sperren"),
        Cmd("sleep", "standby", "sleep schlafen energie sparen"),
        Cmd("mission", Sprache.T("mission control"), "mission control übersicht alle fenster exposé windows overview"),
        Cmd("merker", Sprache.T("neue notiz / erinnerung"), "notiz erinnerung erinnern merken note reminder timer wecker"),
        Cmd("aboutpc", Sprache.T("Über diesen PC"), "about pc specs hardware version zack version über diesen pc ueber"),
        Cmd("keys", Sprache.T("tastenkürzel"), "tastenkürzel hilfe shortcuts keyboard help hotkeys"),
        Cmd("restart", Sprache.T("neu starten"), "restart reboot neustart"),
        Cmd("shutdown", Sprache.T("herunterfahren"), "shutdown ausschalten aus herunterfahren"),
    };

    static Entry Cmd(string id, string name, string words) { return new Entry { Kind = "cmd", Id = id, Name = name, Words = words }; }
    WF.NotifyIcon tray;
    Brush fg, dim, line;

    static readonly Brush Accent = Config.Accent;

    static SolidColorBrush Solid(byte a, byte r, byte g, byte b)
    {
        var br = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        br.Freeze();
        return br;
    }

    public Zack()
    {
        Title = "zack";
        Guard.Keep(this);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = PanelW + 2 * Pad;
        Height = MaxH + 2 * Pad;
        FontFamily = Mac.Ui;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

        root.Width = PanelW;
        root.VerticalAlignment = VerticalAlignment.Top;
        root.HorizontalAlignment = HorizontalAlignment.Center;
        root.Margin = new Thickness(0, Pad, 0, 0);
        root.RenderTransform = zoom;
        root.RenderTransformOrigin = new Point(0.5, 0);

        shadow.CornerRadius = rim.CornerRadius = new CornerRadius(Radius);
        shadow.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 14, Direction = 270, Opacity = 0.35 };
        rim.BorderThickness = new Thickness(1);
        rim.IsHitTestVisible = false;

        panel.Height = BarH;
        panel.VerticalAlignment = VerticalAlignment.Top;
        panel.SizeChanged += delegate
        {
            panel.Clip = new RectangleGeometry(new Rect(0, 0, PanelW, panel.ActualHeight), Radius, Radius);
            shadow.Height = rim.Height = panel.ActualHeight;
        };
        shadow.Height = rim.Height = BarH;
        shadow.VerticalAlignment = rim.VerticalAlignment = VerticalAlignment.Top;

        // canvas, damit das unscharfe bild nicht vom layout gequetscht wird
        var canvas = new Canvas();
        backdrop.Stretch = Stretch.Fill;
        backdrop.Width = PanelW + 2 * BlurPad;
        backdrop.Height = MaxH + 2 * BlurPad;
        backdrop.Effect = new BlurEffect { Radius = 36 };
        Canvas.SetLeft(backdrop, -BlurPad);
        Canvas.SetTop(backdrop, -BlurPad);
        canvas.Children.Add(backdrop);
        panel.Children.Add(canvas);
        panel.Children.Add(tint);

        var content = new Canvas();
        var bar = new Grid { Width = PanelW, Height = BarH };
        var glass = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M10,3 A7,7 0 1 1 9.99,3 M15,15 L21,21"),
            StrokeThickness = 2.2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            Width = 24, Height = 24,
            Margin = new Thickness(22, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        placeholder.Text = Sprache.T("suchen");
        placeholder.FontSize = box.FontSize = 25;
        placeholder.FontWeight = box.FontWeight = FontWeights.Light;
        placeholder.Margin = new Thickness(62, 0, 20, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.IsHitTestVisible = false;
        box.Margin = new Thickness(60, 0, 20, 0);
        box.VerticalAlignment = VerticalAlignment.Center;
        box.Background = Brushes.Transparent;
        box.BorderThickness = new Thickness(0);
        box.TextChanged += delegate { Search(); };
        bar.Children.Add(glass);
        bar.Children.Add(placeholder);
        bar.Children.Add(box);
        content.Children.Add(bar);

        divider.Height = 1;
        divider.Width = PanelW - 40;
        Canvas.SetLeft(divider, 20);
        Canvas.SetTop(divider, BarH - 1);
        content.Children.Add(divider);

        marker.Background = Accent;
        Canvas.SetLeft(marker, 8);
        Canvas.SetTop(marker, BarH + HeadH); // animation braucht nen startwert, sonst crash
        content.Children.Add(marker);

        list.Width = PanelW - 16;
        Canvas.SetLeft(list, 8);
        Canvas.SetTop(list, BarH);
        content.Children.Add(list);
        panel.Children.Add(content);

        root.Children.Add(shadow);
        root.Children.Add(panel);
        root.Children.Add(rim);
        var edge = Glas.Edge(Radius, 9);
        edge.VerticalAlignment = VerticalAlignment.Top;
        edge.SetBinding(HeightProperty, new System.Windows.Data.Binding("ActualHeight") { Source = panel });
        root.Children.Add(edge);
        Content = root;
        glass.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { Source = placeholder });

        PreviewKeyDown += OnKey;
        Deactivated += delegate { Dismiss(); };
        LoadUsage();
        Clips.Start();
        Files.Update();
        Theme();
        Search();
    }

    // immer dunkel
    void Theme()
    {
        bool light = global::Skin.Light();
        fg = light ? Solid(255, 28, 28, 30) : Solid(255, 245, 245, 247);
        dim = light ? Solid(255, 110, 110, 116) : Solid(255, 160, 160, 168);
        line = light ? Solid(28, 0, 0, 0) : Solid(30, 255, 255, 255);
        tint.Fill = light ? Solid(165, 246, 246, 248) : Solid(145, 26, 26, 32);
        shadow.Background = light ? Solid(255, 240, 240, 242) : Solid(255, 30, 30, 32);
        rim.Background = Mac.Gloss(light ? (byte)50 : (byte)22);
        divider.Background = line;
        box.Foreground = box.CaretBrush = fg;
        placeholder.Foreground = dim;
    }

    // ---------- index ----------

    public void Index()
    {
        indexed = DateTime.Now;
        var t = new Thread(delegate()
        {
            List<Entry> found;
            try { found = ReadApps(); }
            catch (Exception ex) { Log(ex); indexed = DateTime.MinValue; return; } // beim nächsten öffnen nochmal
            Dispatcher.BeginInvoke((Action)delegate
            {
                apps = found;
                // neu einlesen darf die auswahl nicht wegspringen lassen
                var keep = selected > 0 && selected < hits.Count ? hits[selected].Id : null;
                Search();
                int at = keep == null ? -1 : hits.FindIndex(x => x.Id == keep);
                if (at > 0) { selected = at; Highlight(false); }
                if (appsReady != null) appsReady();
            });
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    // shell:AppsFolder = alles was im startmenü ist, inkl. store-apps
    public static List<Entry> ReadApps()
    {
        var found = new List<Entry>();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
        {
            try
            {
                string name = item.Name;
                string id = item.Path;
                if (Regex.IsMatch(name, "uninstall|deinstall", RegexOptions.IgnoreCase)) continue;
                if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) continue;
                if (Regex.IsMatch(id, @"\.(txt|html?|pdf|chm|url|md|rtf)$", RegexOptions.IgnoreCase)) continue;
                string target = item.ExtendedProperty("System.Link.TargetParsingPath") as string;
                found.Add(new Entry { Name = name, Id = id, Kind = "app", Target = target });
            }
            catch { }
        }
        return found.OrderBy(e => e.Name).ToList();
    }

    // ---------- suche ----------

    static int Score(string name, string q)
    {
        string n = name.ToLowerInvariant();
        if (n == q) return 160;
        if (n.StartsWith(q)) return 100;
        if (n.Contains(" " + q)) return 80;
        if (n.Contains(q)) return 60;
        string initials = new string(n.Split(new[] { ' ', '-' }, StringSplitOptions.RemoveEmptyEntries).Select(w => w[0]).ToArray());
        if (initials.StartsWith(q)) return 50;
        int i = 0;
        foreach (char c in n) if (i < q.Length && c == q[i]) i++;
        return i == q.Length && q.Length > 1 ? 20 : 0;
    }

    static int SearchScore(Entry a, string q)
    {
        if (a.Kind == "cmd") return 70;
        int score = Score(a.Name, q);
        return score > 0 && Launchpad.Junk(a) ? score - 15 : score;
    }

    int Used(string id) { int n; return usage.TryGetValue(id, out n) ? n : 0; }

    void Search()
    {
        string raw = box.Text.Trim();
        string q = raw.ToLowerInvariant();
        placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        if (q.Length == 0) hits = home ? Favorites() : new List<Entry>(); // wie spotlight: leer = nur die leiste
        else if (raw.StartsWith(">")) hits = NoteHits(raw.Substring(1).Trim());
        else if (q == "v" || q.StartsWith("v ")) hits = ClipHits(q.Substring(1).Trim());
        else if (q.StartsWith("f ")) hits = FileHits(q.Substring(2).Trim(), MaxRows);
        else if (q.StartsWith("limit")) hits = LimitHits();
        else
        {
            // befehle erst ab 2 zeichen und nur bei wortanfang, sonst landet man aus versehen bei "herunterfahren"
            var commands = Commands.Where(c => q.Length > 1 && (" " + c.Name + " " + c.Words).IndexOf(" " + q, StringComparison.OrdinalIgnoreCase) >= 0);
            hits = apps.Concat(commands).Select(a => new { a, score = SearchScore(a, q) })
                .Where(x => x.score > 0)
                .Concat(windows.Select(w => new { a = w, score = WindowScore(w, q) }).Where(x => x.score > 0).OrderByDescending(x => x.score).Take(3))
                .OrderByDescending(x => x.score + Math.Min(Used(x.a.Id), 20) * 2)
                .ThenBy(x => x.a.Name.Length)
                .Select(x => x.a).Take(MaxRows).ToList();

            if (q.Length >= 3 && hits.Count < MaxRows - 1) hits.AddRange(FileHits(q, 3).Take(Math.Max(0, MaxRows - 1 - hits.Count)));

            string shown, copy;
            if (Calc.Try(raw, out shown, out copy)) hits.Insert(0, new Entry { Name = "= " + shown, Id = copy, Kind = "calc" });
            var timer = System.Text.RegularExpressions.Regex.Match(q, @"^timer (\d{1,3})( ?m(in)?)?$");
            if (timer.Success && int.Parse(timer.Groups[1].Value) > 0)
                hits.Insert(0, new Entry { Name = Sprache.T("timer starten: ") + timer.Groups[1].Value + " min", Id = timer.Groups[1].Value, Kind = "timer" });
            DateTime at;
            string todo;
            if (Merker.Parse(raw, DateTime.Now, out at, out todo) && todo.Length > 0)
                hits.Insert(0, new Entry { Name = Sprache.T("erinnerung") + " " + Merker.Stamp(at) + ": " + todo, Id = raw, Kind = "remind" });
            if (hits.Count >= MaxRows) hits.RemoveRange(MaxRows - 1, hits.Count - MaxRows + 1);
            hits.Add(new Entry { Name = Sprache.T("im web suchen: ") + raw, Id = raw, Kind = "web" });
        }
        selected = 0;
        confirm = null;
        Render();
    }

    List<Entry> NoteHits(string text)
    {
        var latest = noteKey == null ? island.Latest : null;
        var key = noteKey ?? (latest == null ? null : latest.Key);
        var who = noteKey != null ? noteWho : latest == null ? null : latest.Who;
        var list = new List<Entry>();
        if (key != null && text != "") list.Add(new Entry { Kind = "note", Id = text, Target = key, Name = "an " + who + ": " + text });
        return list;
    }

    static List<Entry> FileHits(string q, int count)
    {
        return (Demo.Running ? new List<Files.Item>() : Files.Find(q, count)).Select(f => new Entry { Kind = "file", Id = f.Path, Name = f.Name + "   " + Path.GetDirectoryName(f.Path) }).ToList();
    }

    static List<Entry> ClipHits(string q)
    {
        var found = Clips.All.Where(c => c.ToLowerInvariant().Contains(q)).Take(MaxRows)
            .Select(c => new Entry { Kind = "clip", Id = c, Name = Regex.Replace(c.Length > 200 ? c.Substring(0, 200) : c, @"\s+", " ").Trim() }).ToList();
        if (found.Count == 0) found.Add(new Entry { Kind = "limit", Id = "", Name = Sprache.T("noch nix kopiert seit zack läuft") });
        return found;
    }

    static List<Entry> LimitHits()
    {
        Limits.Refresh();
        var found = Limits.All.Select(l => new Entry { Kind = "limit", Id = "", Name = l.Who + " " + l.Span + Sprache.T(": noch ") + (100 - l.Used) + " %" + (l.Reset == null ? "" : "   ·   " + l.Reset) }).ToList();
        if (Limits.ClaudeNote != null) found.Add(new Entry { Kind = "limit", Id = "", Name = Limits.ClaudeNote });
        if (found.Count == 0) found.Add(new Entry { Kind = "limit", Id = "", Name = Parts.On("limits") ? Sprache.T("limits werden geholt, gleich nochmal") : Sprache.T("ai-limits sind in den einstellungen aus") });
        return found.Take(MaxRows).ToList();
    }

    // vom "zuruf"-knopf in der insel
    void WriteNote(string key, string who)
    {
        Open();
        noteKey = key;
        noteWho = who;
        box.Text = "> ";
        box.CaretIndex = box.Text.Length;
    }

    // meistgenutzt zuerst, aufgefüllt mit installierten apps
    List<Entry> Favorites()
    {
        var real = apps.Where(a => !Launchpad.Junk(a)).ToList();
        return real.Where(a => Used(a.Id) > 0).OrderByDescending(a => Used(a.Id))
            .Concat(real.Where(a => Used(a.Id) == 0 && Launchpad.Installed(a))).Take(6).ToList();
    }

    bool Home { get { return home && box.Text.Trim().Length == 0; } }

    // ---------- zeichnen ----------

    void Render()
    {
        list.Children.Clear();
        rows.Clear();
        double h = BarH;
        for (int i = 0; i < hits.Count; i++)
        {
            string head = Home ? (i == 0 ? Sprache.T("Oft benutzt") : null) : i == 0 ? Sprache.T("Top-Treffer") : i == 1 ? Sprache.T("Weitere") : null;
            if (head != null)
            {
                list.Children.Add(new TextBlock
                {
                    Text = head, Height = HeadH, FontSize = 12, FontWeight = FontWeights.SemiBold,
                    Foreground = dim, Padding = new Thickness(14, 9, 0, 0)
                });
                h += HeadH;
            }
            var row = Row(i);
            rows.Add(row);
            list.Children.Add(row);
            h += RowH;
        }
        if (hits.Count > 0) h += 10;
        divider.Visibility = hits.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        Highlight(false); // neue liste: balken direkt hinsetzen
        Animate(panel, HeightProperty, h, 180);
    }

    Border Row(int i)
    {
        var hit = hits[i];
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        if (hit.Kind == "app" || hit.Kind == "win")
            g.Children.Add(new Image { Source = hit.Kind == "app" ? AppIcon(hit.Id) : WindowIcon(hit), Width = 32, Height = 32 });
        else
            g.Children.Add(new TextBlock
            {
                Text = hit.Kind == "file" ? (Directory.Exists(hit.Id) ? "\uE8B7" : "\uE8A5") : hit.Kind == "clip" ? "\uE77F" : hit.Kind == "limit" ? "\uE9D9" : hit.Kind == "calc" ? "\uE8EF" : hit.Kind == "remind" ? "\uE823" : hit.Kind == "timer" ? "\uE916" : hit.Kind == "note" ? "\uE724" : hit.Kind == "web" ? "\uE774" : Glyph(hit.Id), FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });
        var name = new TextBlock { Text = hit.Name, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Grid.SetColumn(name, 1);
        g.Children.Add(name);
        var hint = new TextBlock { Text = hit.Kind == "clip" ? Sprache.T("einfügen  ↵") : hit.Kind == "limit" ? "" : hit.Kind == "calc" ? Sprache.T("kopieren  ↵") : hit.Kind == "remind" ? Sprache.T("anlegen  ↵") : hit.Kind == "timer" ? Sprache.T("starten  ↵") : hit.Kind == "win" ? Sprache.T("wechseln  ↵") : hit.Kind == "note" ? Sprache.T("reinrufen  ↵") : hit.Kind != "cmd" ? Sprache.T("öffnen  ↵") : confirm == hit.Id ? Sprache.T("nochmal ↵ zum bestätigen") : Sprache.T("ausführen  ↵"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        Grid.SetColumn(hint, 2);
        g.Children.Add(hint);

        var row = new Border { Height = RowH, CornerRadius = new CornerRadius(12), Child = g };
        row.MouseMove += (o, e) =>
        {
            var p = e.GetPosition(this);
            if (p != lastMouse && selected != i) { selected = i; Highlight(); }
            lastMouse = p;
        };
        row.MouseLeftButtonUp += delegate { selected = i; Run(false); };
        return row;
    }

    static string Glyph(string cmd)
    {
        switch (cmd)
        {
            case "skin": return "\uE790";
            case "settings": return "\uE713";
            case "toggle": return "\uE768";
            case "next": return "\uE893";
            case "prev": return "\uE892";
            case "umzug": return "\uE8DE";
            case "wrapped": return "\uE9D2";
            case "focus": return "\uE7B3";
            case "aboutpc": return "\uE946";
            case "keys": return "\uE765";
            case "mission": return "\uE7C4";
            case "merker": return "\uE823";
            case "lock": return "\uE72E";
            case "sleep": return "\uE708";
            case "restart": return "\uE72C";
            default: return "\uE7E8";
        }
    }

    UmzugWindow umzug;

    void OpenUmzug()
    {
        if (umzug == null)
        {
            umzug = new UmzugWindow { FontFamily = Mac.Ui };
            umzug.Closed += delegate { umzug = null; };
            umzug.Show();
        }
        umzug.Activate();
    }

    void RunCommand(string id)
    {
        switch (id)
        {
            case "skin": SetSkin(!skin.Active); break;
            case "settings": if (openSettings != null) openSettings(); break;
            case "umzug": OpenUmzug(); break;
            case "wrapped": Wrapped.Show(); break;
            case "focus": Fokus.Toggle(); break;
            case "aboutpc": Dispatcher.BeginInvoke((Action)UeberPc.Show); break;
            case "keys": Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)(() => Karte.Shortcuts(SettingsWindow.Hotkeys.First(k => k[0] == Config.Get("hotkey", "alt"))[1]))); break;
            case "mission": Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)Mission.Toggle); break; // erst muss die suche weg sein
            case "merker": Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)Merker.Ask); break;
            case "lock": LockWorkStation(); break;
            case "sleep": WF.Application.SetSuspendState(WF.PowerState.Suspend, false, false); break;
            case "restart": Process.Start(new ProcessStartInfo("shutdown", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            case "shutdown": Process.Start(new ProcessStartInfo("shutdown", "/s /t 0") { CreateNoWindow = true, UseShellExecute = false }); break;
            default: island.Command(id); break;
        }
    }

    void Highlight(bool glide = true)
    {
        marker.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        // position: leiste + überschriften + zeilen davor
        double y = BarH + (selected == 0 || Home ? HeadH : 2 * HeadH) + selected * RowH;
        Animate(marker, Canvas.TopProperty, y, glide ? 140 : 0);

        for (int i = 0; i < rows.Count; i++)
        {
            bool on = i == selected;
            rows[i].Background = Brushes.Transparent; // bleibt klickbar
            var g = (Grid)rows[i].Child;
            foreach (var t in g.Children.OfType<TextBlock>())
                t.Foreground = on ? Brushes.White : Grid.GetColumn(t) == 2 ? Brushes.Transparent : fg;
        }
    }

    static void Animate(IAnimatable target, DependencyProperty prop, double to, int ms, Action done = null)
    {
        Feder.To(target, prop, to, ms * 1.4 / 1000, 1, done);
    }

    // ---------- icons ----------

    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr hbm); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    static extern void SHCreateItemFromParsingName(string path, IntPtr bc, [In] ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    // logo für einen anruf: am liebsten die installierte app, sonst das icon vom laufenden programm
    ImageSource CallLogo(string name, int pid)
    {
        var app = apps.Where(a => a.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && !Launchpad.Junk(a)).OrderBy(a => a.Name.Length).FirstOrDefault();
        if (app != null) return AppIcon(app.Id);
        try { using (var p = Process.GetProcessById(pid)) return ShellIcon(p.MainModule.FileName, 64); }
        catch { return null; } // kein zugriff oder grad beendet
    }

    ImageSource AppIcon(string id)
    {
        ImageSource img;
        if (icons.TryGetValue(id, out img)) return img;
        var app = apps.FirstOrDefault(a => a.Id == id);
        img = Icons.For(app == null ? "" : app.Name, id, () => ShellIcon("shell:AppsFolder\\" + id, 128));
        icons[id] = img;
        return img;
    }

    public static ImageSource ShellIcon(string path, int size)
    {
        ImageSource img = null;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory f;
            SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out f);
            IntPtr h;
            if (f.GetImage(new SIZE { cx = size, cy = size }, 0x4 /* nur icon */, out h) == 0)
            {
                // Image.FromHbitmap behält die pixel, aber "vergisst" alpha: als PArgb neu lesen
                using (var src = D.Image.FromHbitmap(h))
                {
                    var data = src.LockBits(new D.Rectangle(0, 0, src.Width, src.Height), D.Imaging.ImageLockMode.ReadOnly, src.PixelFormat);
                    // stride kann negativ sein (bild steht im speicher kopf), deshalb zeile für zeile
                    int row = src.Width * 4;
                    var px = new byte[row * src.Height];
                    for (int y = 0; y < src.Height; y++) Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), px, y * row, row);
                    img = BitmapSource.Create(src.Width, src.Height, 96, 96, PixelFormats.Pbgra32, null, px, row);
                    src.UnlockBits(data);
                }
                DeleteObject(h);
            }
            Marshal.ReleaseComObject(f);
        }
        catch { } // ohne icon gehts auch
        return img;
    }

    // ---------- glas ----------

    // screenshot der stelle hinterm fenster: verkleinern, sättigung hoch, blur macht wpf
    public static BitmapSource Grab(int x, int y, int w, int h)
    {
        using (var full = new D.Bitmap(w, h))
        using (var small = new D.Bitmap(Math.Max(1, w / 6), Math.Max(1, h / 6), D.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var g = D.Graphics.FromImage(full)) g.CopyFromScreen(x, y, 0, 0, full.Size);
            using (var g = D.Graphics.FromImage(small))
            {
                g.InterpolationMode = D.Drawing2D.InterpolationMode.HighQualityBilinear;
                g.DrawImage(full, 0, 0, small.Width, small.Height);
            }
            var data = small.LockBits(new D.Rectangle(0, 0, small.Width, small.Height), D.Imaging.ImageLockMode.ReadOnly, small.PixelFormat);
            var px = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, px, 0, px.Length);
            small.UnlockBits(data);
            for (int i = 0; i < px.Length; i += 4)
            {
                double gray = 0.11 * px[i] + 0.59 * px[i + 1] + 0.3 * px[i + 2];
                for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Max(0, Math.Min(255, gray + (px[i + c] - gray) * 1.7));
                px[i + 3] = 255;
            }
            return BitmapSource.Create(small.Width, small.Height, 96, 96, PixelFormats.Bgra32, null, px, data.Stride);
        }
    }

    // ---------- öffnen & schließen ----------

    void Open() { Open(false); }

    void Open(bool small)
    {
        home = small;
        noteKey = null;
        var front = GetForegroundWindow(); // dahin wird aus der zwischenablage eingefügt
        if (PresentationSource.FromVisual(this) == null || front != new WindowInteropHelper(this).Handle) before = front;
        Files.Update();
        windows = OpenWindows().Select(w => new Entry { Kind = "win", Name = w.Title, Id = "win:" + w.Process, Window = w.Handle, Target = w.Path }).ToList();
        if ((DateTime.Now - indexed).TotalMinutes > 5) Index();
        closing = false;
        Feder.Set(this, OpacityProperty, 1);
        Hide(); // nie das eigene fenster mit ins glas knipsen
        Theme();
        box.Clear();
        Search();
        Feder.Set(panel, HeightProperty, BarH);

        double s = PresentationSource.FromVisual(this) != null
            ? PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11
            : D.Graphics.FromHwnd(IntPtr.Zero).DpiX / 96.0;
        var area = WF.Screen.FromPoint(WF.Cursor.Position).WorkingArea;
        Left = (area.X + area.Width / 2.0) / s - Width / 2;
        Top = (area.Y + area.Height * 0.2) / s - Pad;
        try
        {
            backdrop.Source = Grab((int)((Left + Pad - BlurPad) * s), (int)((Top + Pad - BlurPad) * s),
                (int)((PanelW + 2 * BlurPad) * s), (int)((MaxH + 2 * BlurPad) * s));
        }
        catch { backdrop.Source = null; } // z.b. gesperrter bildschirm, dann halt ohne blur

        Opacity = 0;
        Show();
        Activate();
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
        box.Focus();
        Animate(this, OpacityProperty, 1, 120);
        Feder.Set(zoom, ScaleTransform.ScaleXProperty, 0.94);
        Feder.Set(zoom, ScaleTransform.ScaleYProperty, 0.94);
        Feder.Scale(zoom, 1, 0.32, 0.76);
    }

    void Dismiss()
    {
        if (closing || !IsVisible) return;
        closing = true;
        Feder.Scale(zoom, 0.97, 0.2);
        Animate(this, OpacityProperty, 0, 110, delegate { if (closing) { closing = false; Hide(); } });
    }

    // ---------- tasten & starten ----------

    void OnKey(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool ctrlShift = Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift);
        bool down = key == Key.Down || (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.None);
        bool up = key == Key.Up || (key == Key.Tab && Keyboard.Modifiers == ModifierKeys.Shift);
        if (key == Key.Escape) { if (box.Text.Length > 0) box.Clear(); else Dismiss(); } // wie spotlight: erst leeren, dann zu
        else if (down || up) { if (hits.Count > 0) { selected = (selected + (down ? 1 : hits.Count - 1)) % hits.Count; Highlight(); } } // tab darf den fokus nie wegnehmen
        else if (key == Key.Enter) { if (!e.IsRepeat) Run(ctrlShift); }
        else if (Keyboard.Modifiers == ModifierKeys.None && (key == Key.PageUp || key == Key.PageDown) && hits.Count > 0)
        {
            selected = key == Key.PageUp ? 0 : hits.Count - 1;
            Highlight();
        }
        else return;
        e.Handled = true;
    }

    void Run(bool admin)
    {
        if (selected >= hits.Count) return;
        var hit = hits[selected];
        if (hit.Kind == "limit") return; // nur info, die suche bleibt offen
        if ((hit.Id == "restart" || hit.Id == "shutdown") && hit.Kind == "cmd" && confirm != hit.Id)
        {
            confirm = hit.Id;
            int keep = selected;
            Render();
            selected = keep;
            Highlight(false);
            return;
        }
        Dismiss();
        try
        {
            if (hit.Kind == "calc") Clipboard.SetText(hit.Id);
            else if (hit.Kind == "remind") Merker.Add(hit.Id);
            else if (hit.Kind == "timer") island.StartTimer(int.Parse(hit.Id));
            else if (hit.Kind == "clip") Clips.Paste(hit.Id, before);
            else if (hit.Kind == "file") Process.Start("explorer.exe", (admin ? "/select," : "") + "\"" + hit.Id + "\""); // strg+shift+enter = im ordner zeigen
            else if (hit.Kind == "cmd") RunCommand(hit.Id);
            else if (hit.Kind == "win") SwitchTo(hit.Window);
            else if (hit.Kind == "note") island.SetNote(hit.Target, hit.Id);
            else if (hit.Kind == "web") Process.Start(Config.SearchUrl + Uri.EscapeDataString(hit.Id));
            else
            {
                Start(hit, admin);
            }
        }
        catch (Exception ex) { tray.ShowBalloonTip(3000, "zack", Sprache.T("ging nicht: ") + ex.Message, WF.ToolTipIcon.Warning); }
    }

    void Start(Entry app, bool admin)
    {
        try
        {
            if (admin) Process.Start(new ProcessStartInfo("shell:AppsFolder\\" + app.Id) { Verb = "runas", UseShellExecute = true });
            else Process.Start("explorer.exe", "\"shell:AppsFolder\\" + app.Id + "\"");
            usage[app.Id] = Used(app.Id) + 1;
            try { File.WriteAllLines(usageFile, usage.Select(p => p.Value + "\t" + p.Key).ToArray()); }
            catch (Exception ex) { Log(ex); }
        }
        catch (Exception ex) { tray.ShowBalloonTip(3000, "zack", Sprache.T("ging nicht: ") + ex.Message, WF.ToolTipIcon.Warning); }
    }

    void LoadUsage()
    {
        if (!File.Exists(usageFile)) return;
        foreach (var l in File.ReadAllLines(usageFile))
        {
            var p = l.Split('\t');
            int n;
            if (p.Length == 2 && int.TryParse(p[0], out n)) usage[p[1]] = n;
        }
    }

    // klick auf ein untermenü oder einen haken darin lässt das menü offen, sonst muss man jedes mal neu rein
    static void KeepOpen(WF.ContextMenuStrip menu, params WF.ToolStripMenuItem[] subs)
    {
        bool keep = false;
        WF.ToolStripDropDownClosingEventHandler stay = (o, e) => { if (keep && e.CloseReason == WF.ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };
        menu.Closing += stay;
        menu.MouseDown += (o, e) => { var item = menu.GetItemAt(e.Location) as WF.ToolStripMenuItem; keep = item != null && item.HasDropDownItems; };
        foreach (var sub in subs)
        {
            sub.DropDown.Closing += stay;
            sub.DropDown.MouseDown += delegate { keep = true; };
        }
    }

    // ---------- hotkey, tray, autostart ----------

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    IntPtr before;
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [DllImport("user32.dll")] static extern bool LockWorkStation();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string name);

    void SetSkin(bool on)
    {
        try
        {
            if (on) skin.On(); else skin.Off();
            if (on) File.Delete(skinOffFile); else File.WriteAllText(skinOffFile, "");
        }
        catch (Exception ex)
        {
            skin.Abort();
            Log(ex);
            tray.ShowBalloonTip(5000, "zack", Sprache.T("skin ging nicht: ") + ex.Message, WF.ToolTipIcon.Warning);
        }
        skinItem.Checked = skin.Active;
        island.Rest = 2; // ein bisschen luft zum oberen rand (die pille selbst hat nochmal 6)
    }

    // die großen bitmaps vom aufbauen liegen sonst ewig rum: einmal aufräumen, wenn alles steht
    static void Trim()
    {
        var later = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        later.Tick += delegate
        {
            later.Stop();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        };
        later.Start();
    }

    // fehler landen neben der exe, damit man sie weiterschicken kann
    static void Log(Exception ex)
    {
        try
        {
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fehler.txt");
            if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
            File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + ex + Environment.NewLine);
        }
        catch { } // nix zu machen
    }

    // eigenes tray-icon: weiße lupe auf blau
    static D.Icon MakeIcon()
    {
        using (var bmp = new D.Bitmap(32, 32))
        using (var g = D.Graphics.FromImage(bmp))
        using (var blue = new D.SolidBrush(D.Color.FromArgb(10, 100, 230)))
        using (var pen = new D.Pen(D.Color.White, 3f) { StartCap = D.Drawing2D.LineCap.Round, EndCap = D.Drawing2D.LineCap.Round })
        {
            g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
            g.FillEllipse(blue, 0, 0, 31, 31);
            g.DrawEllipse(pen, 8, 8, 11, 11);
            g.DrawLine(pen, 18, 18, 23, 23);
            return D.Icon.FromHandle(bmp.GetHicon());
        }
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static bool IsAutoStart()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("zack") != null;
    }

    static void SetAutoStart(bool on)
    {
        if (on == IsAutoStart()) return; // nix anfassen, was schon stimmt
        using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (on) k.SetValue("zack", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\"");
            else k.DeleteValue("zack", false);
        }
    }

    Action openSettings;
    bool hotkeys;

    // skin mit ladescreen: der deckt alles ab, bis leiste, dock und apps fertig sind
    void StartSkin(Launchpad launchpad)
    {
        var intro = Intro.On && SystemParameters.ClientAreaAnimation && !Island.Fullscreen() ? Intro.Show() : null;
        if (intro == null) { SetSkin(true); return; }
        bool skinDone = false, appsDone = false;
        Action check = () =>
        {
            if (!skinDone || !appsDone) return;
            // erst wischen, wenn nix mehr zu tun ist, sonst ruckelt die animation
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)intro.Ready);
        };
        appsReady = delegate { launchpad.Prepare(); appsDone = true; intro.Progress(0.85); check(); };
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)delegate
        {
            intro.Progress(0.55);
            SetSkin(true);
            skinDone = true;
            check();
        });
        // falls das app-einlesen hängt, trotzdem weiter
        var late = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        late.Tick += delegate { late.Stop(); intro.Ready(); };
        late.Start();
    }

    // vorschau aus den einstellungen und von zackctl
    public void DrawPath() { IntroPath.Draw(PreviewIntro); }

    public void PreviewIntro()
    {
        var intro = Intro.Show();
        if (intro != null) intro.Ready();
    }

    // false = die kombi ist schon belegt, dann bleibt die alte
    bool Register(IntPtr h, string key)
    {
        uint mod = key == "strg" ? 0x2u : key == "strgalt" ? 0x3u : 0x1u;
        UnregisterHotKey(h, 1);
        return RegisterHotKey(h, 1, mod | 0x4000, 0x20);
    }

    static IntPtr keyWindow;

    // strg+alt+pfeil hoch und strg+alt+n, abschaltbar in den einstellungen
    public static void ExtraKeys()
    {
        UnregisterHotKey(keyWindow, 2);
        UnregisterHotKey(keyWindow, 3);
        if (Config.Get("mission-taste", "an") == "an") RegisterHotKey(keyWindow, 2, 0x4003, 0x26);
        if (Config.Get("merker-taste", "an") == "an") RegisterHotKey(keyWindow, 3, 0x4003, 0x4E);
    }

    bool Setup()
    {
        var h = new WindowInteropHelper(this).EnsureHandle(); // handle ohne fenster zu zeigen
        // die gewählte kombi, sonst was grad frei ist
        var order = new[] { Config.Get("hotkey", "alt"), "alt", "strg", "strgalt" };
        var used = order.Distinct().FirstOrDefault(k => SettingsWindow.Hotkeys.Any(v => v[0] == k) && Register(h, k));
        if (used == null) return false;
        string hotkey = SettingsWindow.Hotkeys.First(k => k[0] == used)[1];
        hotkeys = true;

        HwndSource.FromHwnd(h).AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg == 0x0312 && (int)wp == 2) { Mission.Toggle(); handled = true; }
            else if (msg == 0x0312 && (int)wp == 3) { Merker.Ask(); handled = true; }
            else if (msg == 0x0312) // WM_HOTKEY
            {
                if (IsVisible && !closing) Dismiss(); else Open();
                handled = true;
            }
            return IntPtr.Zero;
        });

        keyWindow = h;
        ExtraKeys();

        Action rebuild = null; // bildschirm-umbau, wird weiter unten gesetzt
        var menu = new WF.ContextMenuStrip();
        menu.Items.Add(Sprache.T("öffnen (") + hotkey + ")", null, delegate { Open(); });
        var auto = new WF.ToolStripMenuItem("mit windows starten");
        auto.Checked = IsAutoStart();
        auto.Click += delegate
        {
            SetAutoStart(!auto.Checked);
            auto.Checked = !auto.Checked;
        };
        menu.Items.Add(auto);
        var show = new WF.ToolStripMenuItem("insel oben anzeigen") { Checked = !File.Exists(islandOffFile) };
        show.Click += delegate
        {
            show.Checked = !show.Checked;
            island.Enabled = show.Checked;
            if (show.Checked) File.Delete(islandOffFile); else File.WriteAllText(islandOffFile, "");
        };
        menu.Items.Add(show);
        var inside = new WF.ToolStripMenuItem(Sprache.T("in der insel"));
        foreach (var p in Parts.All)
        {
            var key = p[0];
            var item = new WF.ToolStripMenuItem(p[1]) { Checked = Parts.On(key), Tag = key };
            item.Click += delegate
            {
                item.Checked = !item.Checked;
                Parts.Set(key, item.Checked);
                island.PartsChanged();
            };
            inside.DropDownItems.Add(item);
        }
        menu.Items.Add(inside);
        skinItem = new WF.ToolStripMenuItem("mac-skin (leiste, dock, schreibtisch)");
        skinItem.Click += delegate { SetSkin(!skin.Active); };
        menu.Items.Add(skinItem);
        var walls = new WF.ToolStripMenuItem("hintergrund");
        foreach (var s in Scene.All)
        {
            var key = s[0];
            var item = new WF.ToolStripMenuItem(s[1]) { Checked = Scene.Choice == key, Tag = key };
            item.Click += delegate
            {
                Scene.Choice = key;
                foreach (WF.ToolStripMenuItem other in walls.DropDownItems) other.Checked = (string)other.Tag == key;
                if (!skin.Active) tray.ShowBalloonTip(3000, "zack", Sprache.T("den hintergrund siehst du mit eingeschaltetem mac-skin"), WF.ToolTipIcon.None);
                else if (rebuild != null) rebuild();
            };
            walls.DropDownItems.Add(item);
        }
        menu.Items.Add(walls);
        menu.Items.Add(Sprache.T("mission control"), null, delegate { Mission.Toggle(); });
        menu.Items.Add(Sprache.T("neue notiz / erinnerung"), null, delegate { Merker.Ask(); });
        menu.Items.Add(Sprache.T("fokus-modus an / aus"), null, delegate { Fokus.Toggle(); });
        menu.Items.Add(Sprache.T("taskleiste kurz zeigen"), null, delegate { skin.PeekTaskbar(); });
        menu.Items.Add(Sprache.T("demo für videos (esc stoppt)"), null, delegate { StartDemo(); });
        menu.Items.Add(Sprache.T("apps neu einlesen"), null, delegate { icons.Clear(); Icons.Forget(); Index(); });
        KeepOpen(menu, inside, walls);
        SettingsWindow settings = null;
        var hooks = new Hooks
        {
            ActiveKey = () => used,
            AutoStart = IsAutoStart,
            SetAutoStart = on => { SetAutoStart(on); auto.Checked = on; },
            Skin = () => skin.Active,
            SetSkin = SetSkin,
            Island = () => !File.Exists(islandOffFile),
            SetIsland = on =>
            {
                show.Checked = island.Enabled = on;
                if (on) File.Delete(islandOffFile); else File.WriteAllText(islandOffFile, "");
            },
            SetHotkey = key =>
            {
                if (key == used) { Config.Set("hotkey", key); return true; }
                if (!Register(h, key)) { Register(h, used); return false; }
                used = key;
                hotkey = SettingsWindow.Hotkeys.First(k => k[0] == used)[1];
                Config.Set("hotkey", key);
                tray.Text = "zack (" + hotkey + ")";
                menu.Items[0].Text = Sprache.T("öffnen (") + hotkey + ")";
                return true;
            },
            PartsChanged = () =>
            {
                foreach (WF.ToolStripMenuItem item in inside.DropDownItems) item.Checked = Parts.On((string)item.Tag);
                island.PartsChanged();
            },
            TimersChanged = () => island.TimerChips(),
            TestAi = () => island.Report("test/ai", "gpt", "frage", Sprache.T("testmeldung von zack ") + DateTime.Now.ToString("HH:mm:ss"), -1, Sprache.T("so sieht das aus, wenn eine ai dich braucht")),
            Intro = PreviewIntro,
            Umzug = OpenUmzug,
            DrawPath = DrawPath,
            WallChanged = () =>
            {
                foreach (WF.ToolStripMenuItem item in walls.DropDownItems) item.Checked = (string)item.Tag == Scene.Choice;
                if (skin.Active && rebuild != null) rebuild();
            },
            Rebuild = () => { if (skin.Active && rebuild != null) rebuild(); },
            FontChanged = () =>
            {
                Mac.ForgetFont();
                Mac.Style(menu);
                foreach (Window w in Application.Current.Windows) w.FontFamily = Mac.Ui;
                if (skin.Active && rebuild != null) rebuild();
            },
        };
        openSettings = () =>
        {
            if (settings == null)
            {
                settings = new SettingsWindow(hooks);
                settings.Closed += delegate { settings = null; };
                settings.Show();
            }
            settings.Activate();
        };
        Widgets.Customize = id => { openSettings(); settings.ShowWidget(id); };
        menu.Items.Add(Sprache.T("einstellungen …"), null, delegate { openSettings(); });
        menu.Items.Add(Sprache.T("über zack"), null, delegate
        {
            MessageBox.Show(UeberPc.VersionLabel + "\n" + UeberPc.Signature + "\n\n" + Sprache.T(hotkey) + Sprache.T(": suche\nanleitung: LIESMICH.txt im zack-ordner"), "zack");
        });
        menu.Items.Add(Sprache.T("beenden"), null, delegate { skin.Off(); Audio.UnmuteIfOurs(); tray.Visible = false; Application.Current.Shutdown(); });

        Mac.Style(menu);
        tray = new WF.NotifyIcon { Icon = MakeIcon(), Text = "zack (" + hotkey + ")", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (o, a) => { if (a.Button == WF.MouseButtons.Left) Open(); };
        tray.ShowBalloonTip(3000, Sprache.T("zack läuft"), hotkey + Sprache.T(" drücken"), WF.ToolTipIcon.None);
        Index();
        island.Enabled = !File.Exists(islandOffFile);
        island.Start();
        StartAi();
        skin.Search = Open;
        var launchpad = new Launchpad(() => apps, AppIcon, a => Start(a, false));
        var center = new ControlCenter(island);
        skin.Launchpad = launchpad.Toggle;
        launchpad.Raise = skin.RaiseDock;
        appsReady = launchpad.Prepare;
        skin.Center = center.Toggle;
        // nur mit skin. füllt ein fenster den bildschirm, kommt das kleine popup statt launchpad
        quickLook = new QuickLook();
        bool firstSetup = SettingsWindow.NewUser;
        if (!firstSetup) Widgets.Start(island);
        Schnappschuss.Start();
        Merker.Start();
        Karte.Start();
        SelbstUpdate.Start();
        winKey = new WinKey(() => skin.Active, () => Dispatcher.BeginInvoke((Action)delegate
        {
            if (launchpad.Shown) { launchpad.Toggle(); return; }
            if (IsVisible && !closing) { Dismiss(); return; }
            var screen = WF.Screen.FromPoint(WF.Cursor.Position);
            if (Skin.IsCovered(screen) || Island.Fullscreen(screen)) Open(true);
            else launchpad.Toggle();
        }));
        skin.Menu = () => menu;
        island.AskNote = WriteNote;
        island.AppLogo = CallLogo;
        skin.Tuck = island.Tuck;
        skin.IslandHovered = () => island.Hovered;
        skin.LaunchpadShown = () => launchpad.Shown;
        skin.PanelOpen = () => Mac.MenuOpen || menu.Visible || center.IsVisible;
        // bildschirme oder explorer haben sich geändert: kurz warten, dann neu aufbauen
        var again = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        again.Tick += delegate
        {
            again.Stop();
            launchpad.Forget();
            try { skin.Rebuild(); }
            catch (Exception ex) { skin.Abort(); Log(ex); }
            Trim();
        };
        Action later = () => { again.Stop(); again.Start(); };
        rebuild = later;
        Func<string> screens = () => string.Join(";", WF.Screen.AllScreens.Select(x => x.DeviceName + x.Bounds + x.Primary)) + Skin.Scale();
        string known = screens();
        SystemEvents.DisplaySettingsChanged += delegate
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                var now = screens();
                if (now == known) return;
                known = now;
                later();
            });
        };
        uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        HwndSource.FromHwnd(h).AddHook((IntPtr w, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg == (int)taskbarCreated) later();
            return IntPtr.Zero;
        });
        AppDomain.CurrentDomain.UnhandledException += (o, a) => { Log(a.ExceptionObject as Exception); Skin.Restore(); };
        // beim abmelden oder crash alles zurückstellen
        Application.Current.SessionEnding += (o, a) => { skin.Off(); XpSounds.Bye(a.ReasonSessionEnding); };
        Application.Current.DispatcherUnhandledException += (o, a) => { Log(a.Exception); a.Handled = true; }; // ein fehler reißt nicht gleich alles um
        // beim allerersten start nix ungefragt umstellen: erst die einführung
        if (firstSetup)
        {
            var setup = new SettingsWindow(hooks, true);
            setup.Closed += delegate { Widgets.Start(island); };
            setup.Show();
        }
        else
        {
            // nach einem update: schwarz, die neuen sachen einrichten, alles lädt dahinter, dann reveal
            if (SettingsWindow.HasNews)
            {
                new SettingsWindow(hooks, false).Show();
                if (!File.Exists(skinOffFile)) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)(() => SetSkin(true)));
            }
            else if (!File.Exists(skinOffFile)) StartSkin(launchpad);
        }
        XpSounds.Hello();
        Trim();
        return true;
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Contains("--restore")) { SetProcessDPIAware(); Skin.Restore(); return; }
        bool first;
        using (new Mutex(true, "zack-launcher", out first))
        {
            // läuft schon: dem laufenden zack sagen, dass es die suche zeigen soll
            var show = new EventWaitHandle(false, EventResetMode.AutoReset, "zack-zeig-suche");
            if (!first) { show.Set(); return; }
            SetProcessDPIAware();
            // zack braucht kaum cpu, muss aber sofort drankommen: sonst ruckelt die insel, sobald der pc voll ausgelastet ist
            try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; }
            catch { }
            // ohne grafikkarte zeichnen: ist die voll (spiel, blender), werden durchsichtige fenster gern schwarz
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var z = new Zack();
            Stall.Watch();
            if (!z.Setup())
            {
                if (!z.hotkeys) MessageBox.Show(Sprache.T("alt+leertaste und strg+leertaste sind beide schon belegt."), "zack");
                return;
            }
            var wait = new Thread(delegate() { while (show.WaitOne()) z.Dispatcher.BeginInvoke((Action)z.Open); }) { IsBackground = true };
            wait.Start();
            app.Run();
        }
    }
}
