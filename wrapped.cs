// pc wrapped: zählt mit, welche programme vorne sind, was läuft und wie oft die ai was wollte.
// bleibt alles in wrapped-jjjj-mm.txt im zack-ordner, nix geht ins netz
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public static class Wrapped
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint size, time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    const int Step = 5;
    static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    static Dictionary<string, long> data;
    static string month;
    static string lastSong;
    static int ticks;
    static DispatcherTimer tick;

    static string FileFor(string m) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wrapped-" + m + ".txt"); }

    static Dictionary<string, long> Load(string m)
    {
        var found = new Dictionary<string, long>();
        try
        {
            if (File.Exists(FileFor(m)))
                foreach (var line in File.ReadAllLines(FileFor(m)))
                {
                    int at = line.LastIndexOf('=');
                    long n;
                    if (at > 0 && long.TryParse(line.Substring(at + 1), out n)) found[line.Substring(0, at)] = n;
                }
        }
        catch { }
        return found;
    }

    static void Save()
    {
        if (data == null) return;
        var file = FileFor(month);
        var lines = data.Select(p => p.Key + "=" + p.Value).ToArray();
        // nebenbei schreiben: eine schlafende festplatte hat sonst die ganze oberfläche eingefroren
        System.Threading.ThreadPool.QueueUserWorkItem(delegate { Write(file, lines); });
    }

    static void Write(string file, string[] lines)
    {
        lock (German)
        {
            try { File.WriteAllLines(file, lines); }
            catch { }
        }
    }

    static void Add(string key, long n)
    {
        if (!Parts.On("wrapped")) return;
        var now = DateTime.Now.ToString("yyyy-MM");
        if (now != month) { Save(); month = now; data = Load(now); }
        long v;
        data.TryGetValue(key, out v);
        data[key] = v + n;
    }

    public static void Count(string what) { Add("zahl|" + what, 1); }

    public static void Start(Island island)
    {
        tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Step) };
        tick.Tick += delegate
        {
            try { Sample(island); }
            catch { }
            if (++ticks % (60 / Step) == 0) Save();
        };
        tick.Start();
        Application.Current.Exit += delegate { if (data != null) Write(FileFor(month), data.Select(p => p.Key + "=" + p.Value).ToArray()); };
    }

    static void Sample(Island island)
    {
        var input = new LASTINPUT { size = 8 };
        bool away = GetLastInputInfo(ref input) && unchecked((uint)Environment.TickCount - input.time) > 180000;
        if (!away)
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            using (var p = Process.GetProcessById((int)pid))
            {
                var name = p.ProcessName.ToLowerInvariant();
                // sperrbildschirm und desktop zählen nicht
                if (name != "lockapp" && name != "explorer" && name != "idle" && name != "zack") { Add("app|" + name, Step); Add("tag|" + DateTime.Now.ToString("dd"), Step); }
            }
        }
        if (Parts.On("musik") && island.NowPlaying && island.NowIsMusic && island.NowTitle != null)
        {
            var song = (island.NowTitle + " – " + island.NowArtist).Replace("=", "-").Replace("\r", "").Replace("\n", " ");
            Add("zahl|musik", Step);
            if (song != lastSong) { lastSong = song; Add("song|" + song, 1); }
        }
    }

    static string Span(long seconds)
    {
        return seconds >= 3600 ? (seconds / 3600) + " h " + (seconds % 3600 / 60) + " min" : Math.Max(0, seconds / 60) + " min";
    }

    static IEnumerable<KeyValuePair<string, long>> Top(Dictionary<string, long> d, string prefix, int count)
    {
        return d.Where(p => p.Key.StartsWith(prefix)).OrderByDescending(p => p.Value).Take(count)
            .Select(p => new KeyValuePair<string, long>(p.Key.Substring(prefix.Length), p.Value));
    }

    static long Get(Dictionary<string, long> d, string key) { long v; d.TryGetValue(key, out v); return v; }

    // ---------- karte ----------

    static Window window;

    static CultureInfo Words { get { return Sprache.En ? CultureInfo.GetCultureInfo("en-US") : German; } }
    static string L(string de, string en) { return Sprache.En ? en : de; }
    static SolidColorBrush White(byte a) { return new SolidColorBrush(Color.FromArgb(a, 255, 255, 255)); }

    // alle monate eines jahres zusammen. tage bekommen den monat davor, sonst addiert sich "der 3." aus jedem monat
    static Dictionary<string, long> Year(string year, out int months)
    {
        var all = new Dictionary<string, long>();
        months = 0;
        for (int m = 1; m <= 12; m++)
        {
            var key = year + "-" + m.ToString("00");
            if (!File.Exists(FileFor(key))) continue;
            months++;
            foreach (var p in Load(key))
            {
                var name = p.Key.StartsWith("tag|") ? "tag|" + key + "-" + p.Key.Substring(4) : p.Key;
                all[name] = Get(all, name) + p.Value;
            }
        }
        return all;
    }

    public static void Show()
    {
        if (window != null) { window.Activate(); return; }
        if (data != null) Write(FileFor(month), data.Select(p => p.Key + "=" + p.Value).ToArray());
        // im januar ist das neue jahr noch leer, dann das alte zeigen
        Open(DateTime.Now.Month == 1 ? false : DateTime.Now.Month == 12);
    }

    static TextBlock Line(string text, double size, byte alpha, FontWeight weight)
    {
        return new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = White(alpha), TextTrimming = TextTrimming.CharacterEllipsis };
    }

    // eine glaskachel, die über dem hintergrund schwebt
    static Grid Tile(string head, params UIElement[] rows)
    {
        var s = new StackPanel { Margin = new Thickness(18, 13, 18, 14) };
        s.Children.Add(Line(head, 12, 190, FontWeights.SemiBold));
        foreach (var r in rows) s.Children.Add(r);
        var tile = new Grid { Margin = new Thickness(5) };
        tile.Children.Add(new Border { CornerRadius = new CornerRadius(22), Background = White(30), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 7, Direction = 270, Opacity = 0.3 } });
        tile.Children.Add(s);
        tile.Children.Add(Glas.Edge(22, 7));
        return tile;
    }

    // weiche farbwolke, damit das glas was zum durchscheinen hat
    static System.Windows.Shapes.Ellipse Blob(Color c, double size, double x, double y)
    {
        return new System.Windows.Shapes.Ellipse
        {
            Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(x, y, -size, -size),
            Fill = new RadialGradientBrush(Color.FromArgb(220, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B)),
        };
    }

    static void Open(bool year)
    {
        int months = 1;
        var shown = DateTime.Now.ToString("yyyy-MM");
        Dictionary<string, long> d;
        string name;
        if (year)
        {
            var y = (DateTime.Now.Month == 1 ? DateTime.Now.Year - 1 : DateTime.Now.Year).ToString();
            d = Year(y, out months);
            name = y;
        }
        else
        {
            d = Load(shown);
            // am monatsanfang ist noch nix da: dann den letzten monat zeigen
            var last = DateTime.Now.AddMonths(-1).ToString("yyyy-MM");
            if (d.Where(p => p.Key.StartsWith("app|")).Sum(p => p.Value) < 3600 && File.Exists(FileFor(last))) { shown = last; d = Load(last); }
            name = DateTime.ParseExact(shown, "yyyy-MM", CultureInfo.InvariantCulture).ToString("MMMM yyyy", Words).ToLowerInvariant();
        }

        var card = new StackPanel { Margin = new Thickness(16, 20, 16, 16) };
        var title = new StackPanel { Margin = new Thickness(10, 0, 10, 8) };
        title.Children.Add(Line(year ? L("dein jahr", "your year") : "pc wrapped", 34, 255, FontWeights.Bold));
        // ehrlich sagen, wie viel vom jahr überhaupt gezählt wurde
        title.Children.Add(Line(year ? name + "  ·  " + months + " " + (months == 1 ? L("monat gezählt", "month counted") : L("monate gezählt", "months counted")) : name, 14, 210, FontWeights.Normal));
        card.Children.Add(title);

        long total = d.Where(p => p.Key.StartsWith("app|")).Sum(p => p.Value);
        var best = Top(d, "tag|", 1).FirstOrDefault();
        string day = "";
        if (best.Key != null)
        {
            var date = DateTime.ParseExact(year ? best.Key : shown + "-" + best.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            day = L("längster tag: ", "longest day: ") + date.ToString(Sprache.En ? "MMMM d" : "d. MMMM", Words).ToLowerInvariant() + "  ·  " + Span(best.Value);
        }
        card.Children.Add(Tile(L("am rechner", "screen time"), Line(Span(total), 36, 255, FontWeights.Bold), Line(day, 12.5, 200, FontWeights.Normal)));

        var apps = Top(d, "app|", 5).Where(x => x.Value >= 60).ToList();
        var bars = new List<UIElement>();
        foreach (var a in apps)
        {
            var row = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
            var time = Line(Span(a.Value), 12, 200, FontWeights.Normal);
            DockPanel.SetDock(time, System.Windows.Controls.Dock.Right);
            row.Children.Add(time);
            row.Children.Add(Line(a.Key, 14, 255, FontWeights.SemiBold));
            bars.Add(row);
            bars.Add(new Border { Height = 5, CornerRadius = new CornerRadius(2.5), Background = White(190), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(6, 320.0 * a.Value / apps[0].Value), Margin = new Thickness(0, 3, 0, 0) });
        }
        if (apps.Count == 0) bars.Add(Line(L("noch nix gezählt", "nothing counted yet"), 15, 200, FontWeights.Normal));
        card.Children.Add(Tile(L("deine top programme", "your top apps"), bars.ToArray()));

        var songs = new List<UIElement> { Line(Span(Get(d, "zahl|musik")), 24, 255, FontWeights.Bold) };
        int i = 1;
        foreach (var s in Top(d, "song|", year ? 5 : 3)) songs.Add(Line(i++ + "  " + s.Key + "  ·  " + s.Value + "×", 13, 230, FontWeights.Normal));
        card.Children.Add(Tile(L("musik", "music"), songs.ToArray()));

        var counts = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var c in new[] { new[] { "frage", L("ai fragen", "ai questions") }, new[] { "fertig", L("ai fertig", "ai finished") }, new[] { "geparkt", L("geparkt", "parked") } })
            counts.Children.Add(Tile(c[1], Line(Get(d, "zahl|" + c[0]).ToString("N0", Words), 26, 255, FontWeights.Bold)));
        card.Children.Add(counts);

        var back = new Grid { ClipToBounds = true };
        back.Children.Add(Blob(Color.FromRgb(150, 70, 255), 420, -140, -100));
        back.Children.Add(Blob(Color.FromRgb(0, 190, 200), 400, 190, 190));
        back.Children.Add(Blob(Color.FromRgb(255, 80, 160), 380, -120, 500));
        var inner = new Grid();
        inner.Children.Add(back);
        inner.Children.Add(card);
        var picture = new Border { Width = 400, CornerRadius = new CornerRadius(30), Child = inner, Background = new SolidColorBrush(Color.FromRgb(22, 18, 48)) };
        // die wolken sollen nicht über die runden ecken stehen
        picture.SizeChanged += delegate { inner.Clip = new RectangleGeometry(new Rect(0, 0, picture.ActualWidth, picture.ActualHeight), 30, 30); };

        Func<string, Brush, TextBlock> button = (text, fill) => new TextBlock
        {
            Text = text, Foreground = Brushes.White, FontSize = 13.5, Background = fill, Padding = new Thickness(18, 9, 18, 9),
            Margin = new Thickness(5, 0, 5, 0), Cursor = Cursors.Hand,
        };
        var gray = new SolidColorBrush(Color.FromRgb(50, 50, 54));
        var other = button(year ? L("monat", "month") : L("ganzes jahr", "whole year"), gray);
        var copy = button(L("als bild kopieren", "copy as image"), Config.Accent);
        var close = button(L("schließen", "close"), gray);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(other);
        buttons.Children.Add(copy);
        buttons.Children.Add(close);
        var all = new StackPanel();
        // auf kleinen bildschirmen verkleinern statt abschneiden
        all.Children.Add(new Viewbox { Child = picture, MaxHeight = SystemParameters.WorkArea.Height - 70, StretchDirection = StretchDirection.DownOnly });
        all.Children.Add(buttons);

        var made = new Window
        {
            Title = "pc wrapped", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = Mac.Ui, Content = all, Topmost = true,
        };
        window = made;
        made.MouseLeftButtonDown += (o, e) => { if (e.ButtonState == MouseButtonState.Pressed) made.DragMove(); };
        made.KeyDown += (o, e) => { if (e.Key == Key.Escape) made.Close(); };
        made.Closed += delegate { if (window == made) window = null; };
        foreach (var b in new[] { other, copy, close }) b.MouseLeftButtonDown += (o, e) => e.Handled = true;
        other.MouseLeftButtonUp += delegate { window = null; made.Close(); Open(!year); };
        close.MouseLeftButtonUp += delegate { made.Close(); };
        copy.MouseLeftButtonUp += delegate
        {
            try
            {
                var shot = new RenderTargetBitmap((int)picture.ActualWidth * 2, (int)picture.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) dc.DrawRectangle(new VisualBrush(picture), null, new Rect(0, 0, picture.ActualWidth, picture.ActualHeight));
                shot.Render(visual);
                Clipboard.SetImage(shot);
                copy.Text = L("kopiert ✓", "copied ✓");
            }
            catch { copy.Text = L("ging nicht, nochmal", "failed, try again"); }
        };
        Feder.FadeIn(all);
        made.Show();
        made.Activate();
    }
}
