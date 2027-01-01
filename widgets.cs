// desktop-widgets: glaskacheln, die direkt auf dem hintergrund liegen
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;

public static partial class Widgets
{
    const int Side = 170, Gap = 6, Pad = 14;
    public static readonly string[][] Kinds =
    {
        new[] { "uhr", "uhr" }, new[] { "kalender", "kalender" }, new[] { "musik", "musik" },
        new[] { "system", "system" }, new[] { "speicher", "speicher" }, new[] { "notiz", "notiz" }, new[] { "erinnerung", "erinnerungen" },
        // ab hier neu: erst da, wenn man sie einschaltet
        new[] { "wetter", "wetter" }, new[] { "foto", "foto" }, new[] { "timer", "timer" }, new[] { "countdown", "countdown" }, new[] { "netz", "netz" },
        new[] { "weltuhr", "weltuhr" }, new[] { "jahr", "jahr" }, new[] { "limits", "ai-limits" }, new[] { "akku", "akkus" },
    };

    static readonly Dictionary<string, Window> open = new Dictionary<string, Window>();
    static readonly Dictionary<string, Action> refresh = new Dictionary<string, Action>();
    static readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
    static Island island;
    public static Action<string> Customize; // einstellungen für ein widget öffnen

    public static bool Shown(string id) { return Config.Get("widget-" + id, Array.FindIndex(Kinds, k => k[0] == id) < 7 ? "an" : "aus") == "an"; }

    public static void Set(string id, bool on)
    {
        Config.Set("widget-" + id, on ? "an" : "aus");
        Window w;
        if (on) { Open(id); Flow(); }
        else if (open.TryGetValue(id, out w)) { w.Close(); open.Remove(id); refresh.Remove(id); }
    }

    // eigener wert vom widget, sonst der für alle
    public static string Opt(string id, string key, string fallback)
    {
        var own = Config.Get("widget-" + id + "-" + key, "");
        return own != "" ? own : Config.Get("widget-" + key, fallback);
    }

    static double Zoom(string id) { var v = Opt(id, "groesse", "mittel"); return v == "klein" ? 0.8 : v == "gross" ? 1.25 : v == "riesig" ? 1.6 : 1; }
    static double Round(string id) { var v = Opt(id, "ecken", "rund"); return v == "eckig" ? 8 : v == "weich" ? 17 : v == "kreis" ? 46 : 26; }
    static byte Dark(string id) { var v = Opt(id, "deckkraft", "mittel"); return v == "leicht" ? (byte)50 : v == "dunkel" ? (byte)215 : (byte)110; }
    static double Gap2 { get { var v = Config.Get("widget-abstand", "normal"); return v == "eng" ? -12 : v == "weit" ? 14 : 0; } }

    // eigene farbe, sonst der akzent-pinsel (der wechselt live mit dem theme)
    public static SolidColorBrush Tint(string id)
    {
        var c = Config.Parse(Opt(id, "farbe", "akzent"));
        return c == null ? Config.Accent : new SolidColorBrush(c.Value);
    }

    static Brush Ink(string id) { return Opt(id, "stil", "normal") == "hell" ? new SolidColorBrush(Color.FromRgb(28, 28, 30)) : Brushes.White; }

    // farbe für balken und zeiger: auf dem verlauf wäre die eigene farbe unsichtbar
    static Brush Paint(string id) { return Opt(id, "stil", "normal") == "verlauf" ? Brushes.White : (Brush)Tint(id); }

    // bunte überschrift, auf hellen und farbigen kacheln so, dass man sie lesen kann
    static Brush Title(string id, byte r, byte g, byte b)
    {
        var look = Opt(id, "stil", "normal");
        if (look == "verlauf") return Brushes.White;
        double f = look == "hell" ? 0.68 : 1;
        return new SolidColorBrush(Color.FromRgb((byte)(r * f), (byte)(g * f), (byte)(b * f)));
    }

    static FontFamily Font(string id)
    {
        var v = Opt(id, "schrift", "zack");
        return v == "serif" ? new FontFamily("Georgia") : v == "mono" ? new FontFamily("Cascadia Mono, Consolas") : v == "schmal" ? new FontFamily("Bahnschrift SemiCondensed, Bahnschrift") : v == "hand" ? new FontFamily("Segoe Print") : null;
    }

    // ---------- fertige looks ----------

    public static readonly string[] Own = { "stil", "farbe", "groesse", "ecken", "deckkraft", "schrift" };
    static readonly string[] Candy = { "#FF375F", "#FF9F0A", "#BF5AF2", "#0A84FF", "#30D158", "#E0A800", "#5E5CE6" };

    public static readonly string[][] Looks =
    {
        new[] { "standard", "standard", "stil=normal", "deckkraft=mittel", "ecken=rund", "schrift=zack", "farbe=akzent" },
        new[] { "klar", "klares glas", "stil=klar", "ecken=rund", "schrift=zack", "farbe=akzent" },
        new[] { "papier", "papier", "stil=hell", "deckkraft=dunkel", "ecken=weich", "schrift=serif", "farbe=akzent" },
        new[] { "nacht", "nacht", "stil=schwarz", "ecken=rund", "schrift=zack", "farbe=akzent" },
        new[] { "neon", "neon", "stil=neon", "ecken=rund", "schrift=schmal", "farbe=akzent" },
        new[] { "bonbon", "bonbon", "stil=verlauf", "deckkraft=dunkel", "ecken=kreis", "schrift=zack", "farbe=bunt" },
        new[] { "terminal", "terminal", "stil=schwarz", "ecken=eckig", "schrift=mono", "farbe=#30D158" },
        new[] { "pur", "ohne kachel", "stil=ohne", "schrift=zack", "farbe=akzent" },
    };

    // größe bleibt, sonst müssten alle umziehen
    public static void UseLook(string name)
    {
        var look = Array.Find(Looks, l => l[0] == name);
        foreach (var k in Kinds) foreach (var key in Own) if (key != "groesse") Clear(k[0], key);
        for (int i = 2; i < look.Length; i++)
        {
            var pair = look[i].Split('=');
            if (pair[1] != "bunt") { Config.Set("widget-" + pair[0], pair[1]); continue; }
            Config.Set("widget-farbe", "akzent");
            for (int n = 0; n < Kinds.Length; n++) Config.Set("widget-" + Kinds[n][0] + "-farbe", Candy[n % Candy.Length]);
        }
        Reload();
    }

    static void Clear(string id, string key)
    {
        if (Config.Get("widget-" + id + "-" + key, "") != "") Config.Set("widget-" + id + "-" + key, "");
    }

    // id leer = für alle, und einzelne abweichungen fallen weg
    public static void Style(string id, string key, string value)
    {
        if (id == "")
        {
            Config.Set("widget-" + key, value);
            foreach (var k in Kinds) Clear(k[0], key);
            if (key == "groesse") Resize(); else Reload();
            return;
        }
        Config.Set("widget-" + id + "-" + key, value);
        Redo(id, key == "groesse");
    }

    public static void LikeAll(string id)
    {
        foreach (var key in Own) Clear(id, key);
        Redo(id, true);
    }

    // nur ein widget neu bauen
    public static void Redo(string id, bool resized)
    {
        Window w;
        if (!open.TryGetValue(id, out w)) return;
        w.Close();
        open.Remove(id);
        refresh.Remove(id);
        Open(id);
        if (resized) Flow();
        if (resized && Config.Get("widget-" + id + "-pos", "") != "") Settle(id);
    }

    // neue größe für alle = neues raster: gemerkte plätze würden sich sonst überlappen
    public static void Resize()
    {
        foreach (var k in Kinds) Config.Set("widget-" + k[0] + "-pos", "");
        Reload();
    }

    // nach änderungen am aussehen alles neu aufbauen
    public static void Reload()
    {
        foreach (var w in open.Values) w.Close();
        open.Clear();
        refresh.Clear();
        foreach (var k in Kinds) if (Shown(k[0])) Open(k[0]);
    }

    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

    public static void Start(Island from)
    {
        island = from;
        // eins nach dem anderen: sechs fenster auf einmal haben den start über eine sekunde eingefroren
        var next = 0;
        var one = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(180) };
        one.Tick += delegate
        {
            while (next < Kinds.Length && !Shown(Kinds[next][0])) next++;
            if (next < Kinds.Length) Open(Kinds[next++][0]);
            else one.Stop();
        };
        one.Start();
        tick.Tick += delegate
        {
            // explorer neu gestartet: mit dem schreibtisch sind auch die daran hängenden widgets weg
            foreach (var w in open.Values)
                if (!IsWindow(new WindowInteropHelper(w).Handle)) { Reload(); return; }
            foreach (var r in new List<Action>(refresh.Values)) r();
            foreach (var w in open.Values) Down(w);
        };
        tick.Start();
    }

    // ganz nach unten: widgets gehören zum schreibtisch und liegen nie über einem fenster
    static void Down(Window w)
    {
        Native.SetWindowPos(new WindowInteropHelper(w).Handle, (IntPtr)1, 0, 0, 0, 0, 0x13);
    }

    static void Open(string id)
    {
        if (open.ContainsKey(id)) return;
        var content = new Grid { Margin = new Thickness(Pad) };
        var font = Font(id);
        if (font != null) global::System.Windows.Documents.TextElement.SetFontFamily(content, font);
        var piece = Tile(id, content);
        piece.LayoutTransform = new ScaleTransform(Zoom(id), Zoom(id));
        piece.Width = piece.Height = Side;
        piece.Margin = new Thickness(Gap + 6);
        var w = new Window
        {
            Title = "zack widget " + id, WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = piece,
        };
        w.Foreground = Ink(id);
        w.FontFamily = Mac.Ui;
        Place(w, id);
        w.SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(w).Handle;
            // nie den fokus holen, nicht in alt+tab, und am schreibtisch hängen (bleibt bei win+d liegen)
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);
            Native.SetWindowLong(h, -8, (int)Native.FindWindow("Progman", null));
        };
        Point grab = new Point(), from = new Point();
        bool down = false, moved = false;
        Action click = Fill(id, content);
        piece.MouseLeftButtonDown += (o, e) => { if (e.Handled) return; grab = Mouse(w); from = new Point(w.Left, w.Top); down = true; moved = false; piece.CaptureMouse(); };
        piece.MouseMove += (o, e) =>
        {
            if (!down || Config.Get("widget-fest", "aus") == "an") return;
            var by = Mouse(w) - grab;
            if (!moved && by.Length < 4) return;
            moved = true;
            Drag(id, w, from.X + by.X, from.Y + by.Y);
        };
        piece.MouseLeftButtonUp += delegate
        {
            if (!down) return;
            down = false;
            piece.ReleaseMouseCapture();
            if (moved) Settle(id);
            else if (click != null) click();
        };
        // maus mitten im ziehen verloren (uac, sperrbildschirm): platz merken, linien weg
        piece.LostMouseCapture += delegate { if (!down) return; down = false; if (moved && open.ContainsKey(id)) Settle(id); };
        piece.MouseRightButtonUp += (o, e) =>
        {
            e.Handled = true;
            var items = new List<Tuple<string, Action>>();
            if (Customize != null) { items.Add(Tuple.Create<string, Action>("widget anpassen …", () => Customize(id))); items.Add(null); }
            foreach (var s in new[] { new[] { "klein", "klein" }, new[] { "mittel", "mittel" }, new[] { "gross", "groß" }, new[] { "riesig", "riesig" } })
            {
                var size = s[0];
                items.Add(Tuple.Create<string, Action>((Opt(id, "groesse", "mittel") == size ? "✓  " : "     ") + Sprache.T(s[1]), () => Style(id, "groesse", size)));
            }
            items.Add(null);
            items.Add(Tuple.Create<string, Action>(Sprache.T("alle neu anordnen"), Arrange));
            items.Add(Tuple.Create<string, Action>(Sprache.T("widget entfernen"), () => Set(id, false)));
            Mac.Menu(WF.Cursor.Position, items.ToArray());
        };
        open[id] = w;
        w.Show();
        Down(w);
        Feder.FadeIn(piece);
        if (Config.Get("widget-hover", "an") == "an")
        {
            var lift = new ScaleTransform(1, 1);
            piece.RenderTransform = lift;
            piece.RenderTransformOrigin = new Point(0.5, 0.5);
            Action<double> to = s => { Feder.To(lift, ScaleTransform.ScaleXProperty, s, 0.35, 0.6); Feder.To(lift, ScaleTransform.ScaleYProperty, s, 0.35, 0.6); };
            piece.MouseEnter += delegate { to(1.04); };
            piece.MouseLeave += delegate { to(1); };
        }
    }

    // die kachel selbst, je nach stil
    static Grid Tile(string id, Grid content)
    {
        var look = Opt(id, "stil", "normal");
        double round = Round(id);
        byte dark = look == "klar" ? (byte)14 : Dark(id);
        var corner = new CornerRadius(round);
        if (look == "ohne")
        {
            // fast unsichtbare fläche: ganz durchsichtig würde windows die klicks durchreichen
            content.Effect = Shadow(6, 1);
            var bare = new Grid { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)) };
            bare.Children.Add(content);
            return bare;
        }
        Brush back = new SolidColorBrush(Color.FromArgb((byte)(dark + 10), 40, 46, 66));
        var tint = Color.FromArgb(dark, 18, 20, 30);
        byte solid = dark == 50 ? (byte)120 : dark == 110 ? (byte)205 : (byte)255;
        if (look == "hell") { back = new SolidColorBrush(Color.FromArgb(solid, 246, 246, 249)); tint = Colors.Transparent; }
        if (look == "schwarz") { back = Brushes.Black; tint = Colors.Transparent; }
        if (look == "neon") { back = new SolidColorBrush(Color.FromArgb(solid, 10, 10, 18)); tint = Colors.Transparent; }
        if (look == "verlauf") { back = Brushes.Transparent; tint = Colors.Transparent; }
        var piece = Glas.Piece(round, look == "schwarz" || look == "neon" ? 2 : 7, back, new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)), tint, content);
        int under = piece.Children.IndexOf(content.Parent as UIElement);
        // getönt: farbe als schicht hinter dem inhalt, der akzent wechselt mit dem theme live mit
        if (look == "getoent") piece.Children.Insert(under, new Border { CornerRadius = corner, Background = Tint(id), Opacity = 0.38 });
        if (look == "verlauf")
        {
            var fill = new Grid { Opacity = solid / 255.0 };
            fill.Children.Add(new Border { CornerRadius = corner, Background = Tint(id) });
            fill.Children.Add(new Border { CornerRadius = corner, Background = new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(120, 20, 0, 60), 60) });
            piece.Children.Insert(under, fill);
        }
        if (look == "neon")
        {
            piece.Children.Insert(0, new Border { CornerRadius = corner, BorderThickness = new Thickness(5), BorderBrush = Tint(id), Effect = new global::System.Windows.Media.Effects.BlurEffect { Radius = 14 } });
            piece.Children.Add(new Border { CornerRadius = corner, BorderThickness = new Thickness(2), BorderBrush = Tint(id), IsHitTestVisible = false });
        }
        if (look != "schwarz" && look != "neon") piece.Children.Add(Glas.Part(new Border
        {
            CornerRadius = corner, IsHitTestVisible = false,
            Background = new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(Color.FromArgb(34, 255, 255, 255), 0), new GradientStop(Color.FromArgb(8, 255, 255, 255), 0.4),
                new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.41), new GradientStop(Color.FromArgb(14, 255, 255, 255), 1),
            }, new Point(0, 0), new Point(0.35, 1)),
        }));
        return piece;
    }

    // ---------- plätze und einrasten ----------

    static int CellSize(string id) { return (int)(Side * Zoom(id)) + 2 * (Gap + 6); }

    static Rect Box(string id, Window w) { return new Rect(w.Left, w.Top, CellSize(id), CellSize(id)); }

    static List<Rect> Others(string id)
    {
        var all = new List<Rect>();
        foreach (var o in open) if (o.Key != id) all.Add(Box(o.Key, o.Value));
        return all;
    }

    // platz auf dem bildschirm an diesem punkt (in pixeln), oben rechts mit luft für leiste und insel
    static Rect Area(Window w, global::System.Drawing.Point at)
    {
        var screen = WF.Screen.FromPoint(at);
        var a = screen.WorkingArea;
        var m = PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice;
        var r = new Rect(m.Transform(new Point(a.Left, a.Top)), m.Transform(new Point(a.Right, a.Bottom)));
        double top = screen.Primary ? 36 : 8;
        return new Rect(r.Left + 8, r.Top + top, r.Width - 16, r.Height - top - 8);
    }

    static Point Mouse(Window w)
    {
        var p = WF.Cursor.Position;
        return PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(new Point(p.X, p.Y));
    }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool Loose { get { return Config.Get("widget-rasten", "magnet") == "aus" || GetAsyncKeyState(0x12) < 0; } } // alt halten = frei schieben

    static void Drag(string id, Window w, double x, double y)
    {
        var me = new Rect(x, y, CellSize(id), CellSize(id));
        Magnet.Line upright = null, flat = null;
        if (!Loose)
        {
            var area = Area(w, WF.Cursor.Position);
            if (Config.Get("widget-rasten", "magnet") == "raster") me = Magnet.Grid(me, area, (Side + 2 * (Gap + 6) + Gap2) / 2.0);
            else me = Magnet.Pull(me, Others(id), area, Gap2, 12, out upright, out flat);
        }
        w.Left = me.X;
        w.Top = me.Y;
        Guide(ref guideUp, upright, true);
        Guide(ref guideFlat, flat, false);
    }

    static Window guideUp, guideFlat;

    // zwei hauchdünne fenster statt einem über den ganzen bildschirm: das kostet fast nix
    static void Guide(ref Window g, Magnet.Line line, bool up)
    {
        if (line == null) { if (g != null) { g.Close(); g = null; } return; }
        if (g == null)
        {
            g = new Window { Title = "zack hilfslinie", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Config.Accent, ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false, Topmost = true, MinWidth = 0, MinHeight = 0 };
            var self = g;
            g.SourceInitialized += delegate
            {
                var h = new WindowInteropHelper(self).Handle;
                Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x20 | 0x08000000);
            };
        }
        double length = Math.Max(1, line.To - line.From);
        g.Left = up ? line.At - 1 : line.From;
        g.Top = up ? line.From : line.At - 1;
        g.Width = up ? 2 : length;
        g.Height = up ? length : 2;
        if (!g.IsVisible) g.Show();
    }

    // loslassen: nie übereinander, dann den platz merken
    static void Settle(string id)
    {
        var w = open[id];
        Guide(ref guideUp, null, true);
        Guide(ref guideFlat, null, false);
        var me = Box(id, w);
        if (!Loose)
        {
            var m = PresentationSource.FromVisual(w).CompositionTarget.TransformToDevice;
            var mid = m.Transform(new Point(me.X + me.Width / 2, me.Y + me.Height / 2));
            me = Magnet.Free(me, Others(id), Area(w, new global::System.Drawing.Point((int)mid.X, (int)mid.Y)), Gap2);
        }
        w.Left = Math.Round(me.X);
        w.Top = Math.Round(me.Y);
        Config.Set("widget-" + id + "-pos", ((int)w.Left).ToString() + ";" + (int)w.Top);
    }

    public static void Arrange()
    {
        foreach (var k in Kinds) Config.Set("widget-" + k[0] + "-pos", "");
        Flow();
    }

    // alle ohne festen platz der reihe nach neu einsortieren
    static void Flow()
    {
        foreach (var k in Kinds) if (open.ContainsKey(k[0]) && Config.Get("widget-" + k[0] + "-pos", "") == "") Place(open[k[0]], k[0]);
    }

    // gemerkter platz, sonst rechts oben in zwei spalten
    static void Place(Window w, string id)
    {
        var area = SystemParameters.WorkArea;
        var saved = Config.Get("widget-" + id + "-pos", "").Split(';');
        double x, y;
        if (saved.Length == 2 && double.TryParse(saved[0], out x) && double.TryParse(saved[1], out y)
            && x > SystemParameters.VirtualScreenLeft - 100 && x < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 60
            && y > SystemParameters.VirtualScreenTop - 100 && y < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60)
        {
            w.Left = x;
            w.Top = y;
            return;
        }
        double cell = 0;
        foreach (var k in Kinds) if (Shown(k[0])) cell = Math.Max(cell, CellSize(k[0]));
        cell += Gap2;
        int i = Array.FindIndex(Kinds, k => k[0] == id), rows = Math.Max(1, (int)((area.Height - 44) / cell));
        // passt es nicht mehr drunter, gehts links daneben weiter
        int column = i / 2 / rows * 2 + 1 - i % 2;
        if (i / 2 >= rows && i % 2 == 0 && (i + 1 == Kinds.Length || !Shown(Kinds[i + 1][0]))) column--; // das letzte allein: kein loch lassen
        w.Left = area.Right - 8 - column * cell - CellSize(id);
        w.Top = area.Top + 36 + i / 2 % rows * cell;
        // hat schon jemand den platz, daneben: die früheren in der liste und alle von hand gelegten gehen vor
        var taken = new List<Rect>();
        foreach (var o in open)
            if (o.Key != id && (Array.FindIndex(Kinds, k => k[0] == o.Key) < i || Config.Get("widget-" + o.Key + "-pos", "") != "")) taken.Add(Box(o.Key, o.Value));
        var free = Magnet.Free(Box(id, w), taken, new Rect(area.Left + 8, area.Top + 36, area.Width - 16, area.Height - 44), Gap2);
        w.Left = free.X;
        w.Top = free.Y;
    }

    // farbe kommt vom fenster, damit sie auf hellen kacheln dunkel ist
    static TextBlock Text(string text, double size, double alpha, bool bold)
    {
        return new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Opacity = alpha, TextTrimming = TextTrimming.CharacterEllipsis,
        };
    }

    static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Sprache.En ? "en-US" : "de-DE"); } }

    static void Start(string what)
    {
        try { Process.Start(what); }
        catch { }
    }

    // baut den inhalt und gibt zurück, was ein klick auf die kachel macht
    static Action Fill(string id, Grid content)
    {
        if (id == "uhr") return Clock(content);
        if (id == "kalender") return Calendar(content);
        if (id == "musik") return Music(content);
        if (id == "system") return System(content);
        if (id == "speicher") return Disks(content);
        if (id == "erinnerung") return Reminders(content);
        if (id == "wetter") return Weather(content);
        if (id == "foto") return Picture(content);
        if (id == "timer") return Countdown(content);
        if (id == "countdown") return DaysUntil(content);
        if (id == "netz") return Network(content);
        if (id == "weltuhr") return World(content);
        if (id == "jahr") return Year(content);
        if (id == "limits") return AiLimits(content);
        if (id == "akku") return Batteries(content);
        return Note(content);
    }

    static Action Reminders(Grid content)
    {
        var box = new StackPanel();
        content.Children.Add(box);
        string seen = null;
        Action draw = delegate
        {
            var next = new List<Merker.Item>(Merker.All);
            next.Sort((a, b) => a.When.CompareTo(b.When));
            var key = DateTime.Today.Day + ";" + string.Join(";", next.ConvertAll(i => i.When.Ticks + i.Text).ToArray());
            if (key == seen) return;
            seen = key;
            box.Children.Clear();
            var head = Text(Sprache.T("erinnerungen"), 11, 1, true);
            head.Foreground = Title("erinnerung", 255, 159, 10);
            head.Margin = new Thickness(0, 0, 0, 4);
            box.Children.Add(head);
            foreach (var i in next.GetRange(0, Math.Min(3, next.Count)))
            {
                var what = Text(i.Text, 13, 0.95, false);
                what.Margin = new Thickness(0, 4, 0, 0);
                box.Children.Add(what);
                box.Children.Add(Text(Merker.Stamp(i.When), 11, 0.55, false));
            }
            if (next.Count == 0) box.Children.Add(Text(Sprache.T("klicken zum anlegen"), 13, 0.55, false));
        };
        draw();
        refresh["erinnerung"] = draw;
        return Merker.Ask;
    }

    static Line Hand(Canvas face, double length, double tail, double width, Brush color)
    {
        var line = new Line { X1 = 71, Y1 = 71 + tail, X2 = 71, Y2 = 71 - length, Stroke = color, StrokeThickness = width, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(0, 71, 71) };
        face.Children.Add(line);
        return line;
    }

    static System.Windows.Media.Effects.DropShadowEffect Shadow(double blur, double depth)
    {
        return new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 290, Opacity = 0.35 };
    }

    static void Dot(Canvas face, double x, double y, double size, Brush color)
    {
        var dot = new Ellipse { Width = size, Height = size, Fill = color };
        Canvas.SetLeft(dot, x - size / 2);
        Canvas.SetTop(dot, y - size / 2);
        face.Children.Add(dot);
    }

    // wie die uhr auf dem iphone: weißes zifferblatt, zahlen, oranger sekundenzeiger
    static Action Clock(Grid content)
    {
        var kind = Config.Get("uhr-blatt", "hell");
        if (kind == "digital") return Digital(content);
        bool night = kind != "hell", plain = kind == "minimal", tinted = kind == "farbe";
        var sweep = Config.Get("uhr-sekunden", "gleiten");
        var ink = plain ? Ink("uhr") : new SolidColorBrush(night ? Color.FromRgb(240, 240, 244) : Color.FromRgb(28, 28, 30));
        Brush orange = tinted ? Brushes.White : plain ? Paint("uhr") : new SolidColorBrush(Color.FromRgb(255, 149, 0));
        var face = new Canvas { Width = 142, Height = 142 };
        // metallrand: oben hell, unten dunkel, darin das leicht gewölbte zifferblatt
        if (!plain) Dot(face, 71, 71, 142, new LinearGradientBrush(Color.FromRgb(235, 238, 244), Color.FromRgb(96, 100, 110), 60));
        if (!plain) Dot(face, 71, 71, 137, new LinearGradientBrush(Color.FromRgb(120, 124, 134), Color.FromRgb(225, 228, 234), 60));
        var dial = new RadialGradientBrush { GradientOrigin = new Point(0.42, 0.34), Center = new Point(0.5, 0.45), RadiusX = 0.62, RadiusY = 0.62 };
        dial.GradientStops.Add(new GradientStop(night ? Color.FromRgb(52, 52, 58) : Color.FromRgb(255, 255, 255), 0));
        dial.GradientStops.Add(new GradientStop(night ? Color.FromRgb(34, 34, 40) : Color.FromRgb(246, 246, 249), 0.7));
        dial.GradientStops.Add(new GradientStop(night ? Color.FromRgb(16, 16, 20) : Color.FromRgb(218, 220, 227), 1));
        if (tinted) { Dot(face, 71, 71, 133, Tint("uhr")); dial = new RadialGradientBrush(Color.FromArgb(50, 255, 255, 255), Color.FromArgb(70, 0, 0, 0)); }
        if (!plain) Dot(face, 71, 71, 133, dial);
        for (int i = 0; i < 60; i++)
            face.Children.Add(new Line { X1 = 71, Y1 = 4, X2 = 71, Y2 = i % 5 == 0 ? (plain ? 16 : 10) : 7, Stroke = ink, Opacity = i % 5 == 0 ? 0.85 : 0.25, StrokeThickness = i % 5 == 0 ? (plain ? 3 : 1.8) : 1, RenderTransform = new RotateTransform(i * 6, 71, 71) });
        for (int n = 1; n <= 12 && !plain; n++)
        {
            var number = new TextBlock { Text = n.ToString(), FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = ink, Width = 22, Height = 18, TextAlignment = TextAlignment.Center };
            Canvas.SetLeft(number, 71 + 50 * Math.Sin(n * Math.PI / 6) - 11);
            Canvas.SetTop(number, 71 - 50 * Math.Cos(n * Math.PI / 6) - 9);
            face.Children.Add(number);
        }
        var hour = Hand(face, 32, 0, 5, ink);
        var minute = Hand(face, 52, 0, 3.5, ink);
        Dot(face, 71, 71, 9, ink);
        var second = Hand(face, 60, 14, 1.5, orange);
        Dot(face, 71, 71, 6, orange);
        // zeiger werfen schatten, der sekundenzeiger liegt am höchsten
        hour.Effect = Shadow(3, 2.5);
        minute.Effect = Shadow(4, 3.5);
        second.Effect = Shadow(5, 5);
        // das glas vor dem zifferblatt: ein weicher reflex in der oberen hälfte
        var shine = new Ellipse { Width = 112, Height = 62, IsHitTestVisible = false, Fill = new LinearGradientBrush(Color.FromArgb(night ? (byte)30 : (byte)105, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90) };
        Canvas.SetLeft(shine, 15);
        Canvas.SetTop(shine, 7);
        if (!plain) face.Children.Add(shine);
        if (sweep == "aus") second.Visibility = Visibility.Collapsed;
        content.Children.Add(face);
        Action draw = delegate
        {
            var t = DateTime.Now;
            ((RotateTransform)hour.RenderTransform).Angle = (t.Hour % 12 + t.Minute / 60.0) * 30;
            ((RotateTransform)minute.RenderTransform).Angle = (t.Minute + t.Second / 60.0) * 6;
            var hand = (RotateTransform)second.RenderTransform;
            if (sweep != "gleiten") { hand.Angle = t.Second * 6; return; }
            // gleitet bis zur nächsten sekunde, statt zu springen
            var from = (t.Second + t.Millisecond / 1000.0) * 6;
            var glide = new global::System.Windows.Media.Animation.DoubleAnimation(from, from + 6.3, TimeSpan.FromSeconds(1.05));
            global::System.Windows.Media.Animation.Timeline.SetDesiredFrameRate(glide, 10); // spart cpu
            hand.BeginAnimation(RotateTransform.AngleProperty, glide);
        };
        draw();
        refresh["uhr"] = draw;
        return null;
    }

    static Action Digital(Grid content)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var day = Text("", 13, 0.7, true);
        var time = Text("", 52, 1, true);
        var fit = new Viewbox { Child = time, StretchDirection = StretchDirection.DownOnly, Height = 66, HorizontalAlignment = HorizontalAlignment.Left };
        var track = new Grid { Height = 4, Width = Side - 2 * Pad, Margin = new Thickness(0, 6, 0, 0) };
        track.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(80, 140, 140, 150)), CornerRadius = new CornerRadius(2) });
        var fill = new Border { Background = Paint("uhr"), CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(fill);
        box.Children.Add(day);
        box.Children.Add(fit);
        if (Config.Get("uhr-sekunden", "gleiten") != "aus") box.Children.Add(track);
        content.Children.Add(box);
        bool half = Config.Get("leiste-stunden", Sprache.En ? "12" : "24") == "12";
        Action draw = delegate
        {
            var t = DateTime.Now;
            time.Text = t.ToString(half ? "h:mm" : "HH:mm", CultureInfo.InvariantCulture);
            day.Text = t.ToString(Sprache.En ? "ddd, MMM d" : "ddd, d. MMM", Culture);
            fill.Width = track.Width * t.Second / 59.0;
        };
        draw();
        refresh["uhr"] = draw;
        return null;
    }

    static Action Calendar(Grid content)
    {
        var box = new StackPanel();
        content.Children.Add(box);
        string drawn = null;
        Action draw = delegate
        {
            var today = DateTime.Today;
            var busy = new HashSet<int>();
            foreach (var i in Merker.All) if (i.When.Year == today.Year && i.When.Month == today.Month) busy.Add(i.When.Day);
            var key = today.Day + ":" + string.Join(",", new List<int>(busy).ConvertAll(x => x.ToString()).ToArray());
            if (key == drawn) return;
            drawn = key;
            box.Children.Clear();
            var head = Text(today.ToString("MMMM", Culture).ToUpper(Culture), 11, 1, true);
            head.Foreground = Title("kalender", 255, 105, 97);
            head.Margin = new Thickness(4, 0, 0, 4);
            box.Children.Add(head);
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7 };
            foreach (var d in Sprache.En ? new[] { "M", "T", "W", "T", "F", "S", "S" } : new[] { "M", "D", "M", "D", "F", "S", "S" })
                grid.Children.Add(Cell(d, 0.45, false));
            var first = new DateTime(today.Year, today.Month, 1);
            for (int i = 0; i < ((int)first.DayOfWeek + 6) % 7; i++) grid.Children.Add(Cell("", 0, false));
            for (int day = 1; day <= DateTime.DaysInMonth(today.Year, today.Month); day++)
            {
                var cell = (Border)Cell(day.ToString(), 0.95, day == today.Day);
                if (busy.Contains(day) && day != today.Day) { cell.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 159, 10)); cell.BorderThickness = new Thickness(0, 0, 0, 2); }
                grid.Children.Add(cell);
            }
            box.Children.Add(grid);
        };
        draw();
        refresh["kalender"] = draw;
        return () => Start("outlookcal:");
    }

    static UIElement Cell(string text, double alpha, bool now)
    {
        var t = Text(text, 10, alpha, now);
        if (now) t.Foreground = Brushes.White;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.VerticalAlignment = VerticalAlignment.Center;
        return new Border { Height = 17.5, Width = 17.5, CornerRadius = new CornerRadius(9), Background = now ? new SolidColorBrush(Color.FromRgb(255, 69, 58)) : Brushes.Transparent, Child = t };
    }

    static Action Music(Grid content)
    {
        var cover = new ImageBrush { Stretch = Stretch.UniformToFill };
        var box = new StackPanel();
        box.Children.Add(new Border { Width = 58, Height = 58, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Left, Background = new SolidColorBrush(Color.FromArgb(70, 140, 140, 150)), Child = new Border { CornerRadius = new CornerRadius(12), Background = cover } });
        var title = Text("", 13, 1, true);
        title.Margin = new Thickness(0, 8, 0, 0);
        var artist = Text("", 11, 0.6, false);
        box.Children.Add(title);
        box.Children.Add(artist);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) };
        TextBlock play = null;
        foreach (var b in new[] { new[] { "\uF8AC", "prev" }, new[] { "\uF5B0", "toggle" }, new[] { "\uF8AD", "next" } })
        {
            var what = b[1];
            var glyph = Mac.Glyph(b[0], what == "toggle" ? 18 : 14, null);
            glyph.ClearValue(TextBlock.ForegroundProperty);
            var button = new Border { Width = 42, Height = 26, Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = glyph };
            // nicht als ziehen oder klick auf die kachel zählen
            button.MouseLeftButtonDown += (o, e) => e.Handled = true;
            button.MouseLeftButtonUp += (o, e) => { e.Handled = true; island.Command(what); };
            if (what == "toggle") play = glyph;
            buttons.Children.Add(button);
        }
        box.Children.Add(buttons);
        content.Children.Add(box);
        Action draw = delegate
        {
            var now = island.NowTitle;
            title.Text = now ?? Sprache.T("gerade läuft nix");
            artist.Text = now == null ? "" : island.NowArtist;
            cover.ImageSource = now == null ? null : island.NowCover;
            play.Text = now != null && island.NowPlaying ? "\uF8AE" : "\uF5B0";
        };
        draw();
        refresh["musik"] = draw;
        return null;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORY { public int Length, Load; public long Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    // aktivitätsringe wie auf der watch: außen cpu, mitte ram, innen alle lokalen volumes
    static Action System(Grid content)
    {
        var rings = new Canvas { Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        content.Children.Add(rings);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        content.Children.Add(legend);
        var colors = new[] { Color.FromRgb(250, 17, 79), Color.FromRgb(164, 255, 0), Color.FromRgb(0, 215, 255) };
        var names = new[] { "cpu", "ram", "disk" };
        var palette = Config.Get("system-ringe", "bunt");
        Brush paint = palette == "schlicht" ? Ink("system") : Paint("system");
        var arcs = new Path[3];
        var values = new TextBlock[3];
        for (int i = 0; i < 3; i++)
        {
            double r = 43 - i * 12.5;
            var back = new Ellipse { Width = 2 * r + 10, Height = 2 * r + 10, StrokeThickness = 10, Stroke = new SolidColorBrush(Color.FromArgb(55, colors[i].R, colors[i].G, colors[i].B)) };
            Canvas.SetLeft(back, 48 - r - 5);
            Canvas.SetTop(back, 48 - r - 5);
            rings.Children.Add(back);
            bool own = palette != "bunt";
            if (own) { back.Stroke = paint; back.Opacity = 0.22; }
            arcs[i] = new Path { Effect = Shadow(5, 1.5), Stroke = own ? paint : new LinearGradientBrush(Color.Multiply(colors[i], 0.72f), colors[i], 45), Opacity = own ? 1 - i * 0.27 : 1, StrokeThickness = 10, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            rings.Children.Add(arcs[i]);
            var column = new StackPanel { Width = 46 };
            var name = Text(names[i], 10, 1, true);
            name.Foreground = arcs[i].Stroke;
            values[i] = Text("", 12, 1, true);
            name.HorizontalAlignment = values[i].HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(name);
            column.Children.Add(values[i]);
            legend.Children.Add(column);
        }
        Action<int, double> ring = (i, part) =>
        {
            part = Math.Max(0.001, Math.Min(0.999, part));
            double r = 43 - i * 12.5, a = part * 2 * Math.PI;
            var figure = new PathFigure { StartPoint = new Point(48, 48 - r) };
            figure.Segments.Add(new ArcSegment(new Point(48 + r * Math.Sin(a), 48 - r * Math.Cos(a)), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true));
            arcs[i].Data = new PathGeometry(new[] { figure });
            values[i].Text = (int)Math.Round(part * 100) + "%";
        };
        long idle0 = 0, all0 = 0;
        int wait = 0;
        Action draw = async delegate
        {
            long idle, kernel, user;
            if (GetSystemTimes(out idle, out kernel, out user))
            {
                long all = kernel + user, span = all - all0; // kernel enthält die leerlaufzeit
                if (all0 > 0 && span > 0) ring(0, 1 - (idle - idle0) / (double)span);
                idle0 = idle;
                all0 = all;
            }
            var m = new MEMORY { Length = Marshal.SizeOf(typeof(MEMORY)) };
            if (GlobalMemoryStatusEx(ref m)) ring(1, m.Load / 100.0);
            if (wait-- > 0) return;
            wait = 29;
            try
            {
                var storage = await StorageSnapshot.Get();
                if (storage.Size > 0) ring(2, 1 - storage.Free / (double)storage.Size);
                else { arcs[2].Data = null; values[2].Text = "—"; }
                legend.ToolTip = storage.Summary;
            }
            catch { arcs[2].Data = null; values[2].Text = "—"; }
        };
        draw();
        refresh["system"] = draw;
        return () => Start("taskmgr.exe");
    }

    static Action Disks(Grid content)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(box);
        StorageSnapshot data = null;
        int offset = 0, wait = 0;
        Action render = delegate
        {
            box.Children.Clear();
            if (data == null || data.Size == 0) { box.Children.Add(Text("—",12,0.8,false)); return; }
            var summary = Text(data.Summary,10.5,1,true);
            summary.ToolTip = data.Summary;
            box.Children.Add(summary);
            int pages = (data.Volumes.Count + 2) / 3;
            offset = Math.Min(offset,pages-1);
            for (int i = offset*3; i < Math.Min(offset*3+3,data.Volumes.Count); i++)
            {
                var v = data.Volumes[i];
                var head = new DockPanel { Margin = new Thickness(0,7,0,3) };
                var free = Text(StorageSnapshot.Format(v.Free) + (Sprache.En ? " free" : " frei"),11.5,.84,false);
                DockPanel.SetDock(free,global::System.Windows.Controls.Dock.Right);
                head.Children.Add(free);
                var name = Text(v.Name,12,1,true);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                head.Children.Add(name);
                head.ToolTip = v.Name + "   " + free.Text + " / " + StorageSnapshot.Format(v.Size);
                box.Children.Add(head);
                var track = new Grid { Height = 6, Width = Side - 2*Pad };
                track.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(80,140,140,150)), CornerRadius = new CornerRadius(3) });
                track.Children.Add(new Border { Background = Paint("speicher"), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = track.Width * Math.Max(0,1-v.Free/(double)v.Size) });
                box.Children.Add(track);
            }
            if (pages > 1) box.Children.Add(Text((Sprache.En ? "Scroll  " : "Scrollen  ") + (offset+1) + " / " + pages,10,.75,false));
        };
        content.MouseWheel += (o,e) =>
        {
            if (data == null || data.Volumes.Count <= 3) return;
            int pages = (data.Volumes.Count+2)/3;
            offset = (offset + pages - Math.Sign(e.Delta)) % pages;
            render();
            e.Handled = true;
        };
        Action draw = async delegate
        {
            if (wait-- > 0) return;
            wait = 29;
            try { data = await StorageSnapshot.Get(); }
            catch { data = null; }
            render();
        };
        draw();
        refresh["speicher"] = draw;
        return () => Start("ms-settings:storagesense");
    }

    static Action Note(Grid content)
    {
        var file = global::System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notiz.txt");
        var box = new StackPanel();
        var head = Text(Sprache.T("notiz"), 11, 1, true);
        head.Foreground = Title("notiz", 255, 214, 10);
        head.Margin = new Thickness(0, 0, 0, 6);
        box.Children.Add(head);
        var text = Text("", 13, 0.95, false);
        text.TextWrapping = TextWrapping.Wrap;
        text.MaxHeight = 118;
        box.Children.Add(text);
        content.Children.Add(box);
        var seen = DateTime.MinValue;
        bool first = true;
        Action draw = delegate
        {
            try
            {
                var changed = File.Exists(file) ? File.GetLastWriteTimeUtc(file) : DateTime.MinValue;
                if (!first && changed == seen) return;
                first = false;
                seen = changed;
                var s = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
                text.Text = s.Length == 0 ? Sprache.T("klicken zum schreiben") : s;
                text.Opacity = s.Length == 0 ? 0.55 : 1;
            }
            catch { }
        };
        draw();
        refresh["notiz"] = draw;
        return () =>
        {
            try
            {
                if (!File.Exists(file)) File.WriteAllText(file, "");
                Process.Start("notepad.exe", "\"" + file + "\"");
            }
            catch { }
        };
    }
}
