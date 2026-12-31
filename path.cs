// eigener weg für den ladescreen: mit der maus zeichnen, der lichtpunkt fährt ihn ab und deckt dahinter auf
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using D = System.Drawing;
using WF = System.Windows.Forms;

public static class IntroPath
{
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "intro-pfad.txt");

    // punkte als anteil der gesamten bildschirmfläche, dann passt der weg auch nach einem auflösungswechsel
    public static void Save(IEnumerable<Point> points)
    {
        File.WriteAllLines(file, points.Select(p => p.X.ToString("0.#####", CultureInfo.InvariantCulture) + " " + p.Y.ToString("0.#####", CultureInfo.InvariantCulture)).ToArray());
    }

    // in bildschirm-pixeln, null = keiner gezeichnet
    public static List<D.PointF> Load(D.Rectangle all)
    {
        try
        {
            if (!File.Exists(file)) return null;
            var found = File.ReadAllLines(file).Select(l => l.Split(' ')).Where(p => p.Length == 2)
                .Select(p => new D.PointF(all.X + float.Parse(p[0], CultureInfo.InvariantCulture) * all.Width, all.Y + float.Parse(p[1], CultureInfo.InvariantCulture) * all.Height)).ToList();
            return found.Count > 1 ? found : null;
        }
        catch { return null; } // kaputte datei = normaler streifen
    }

    static Window open;
    public static bool Drawing { get { return open != null; } }

    public static readonly string[][] Presets =
    {
        new[] { "herz", Sprache.T("\u2661 herz") }, new[] { "welle", "welle" }, new[] { "zickzack", "zickzack" }, new[] { "spirale", "spirale" }, new[] { "stern", "stern" }, new[] { "mitte", "mittellinie" },
    };

    // fertiger weg, in ein rechteck eingepasst
    static List<Point> Preset(string name, Rect r)
    {
        var found = new List<Point>();
        double cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        if (name == "mitte") return new List<Point> { new Point(r.X, cy), new Point(r.X + r.Width, cy) }; // schnurgerade, von rand zu rand
        if (name == "stern")
        {
            for (int i = 0; i <= 5; i++)
            {
                double a = -Math.PI / 2 + i * Math.PI * 4 / 5;
                found.Add(new Point(cx + Math.Cos(a) * r.Height * 0.4, cy + Math.Sin(a) * r.Height * 0.4));
            }
            return found;
        }
        for (int i = 0; i <= 120; i++)
        {
            double t = i / 120.0;
            if (name == "herz")
            {
                double a = t * Math.PI * 2, k = r.Height * 0.022;
                found.Add(new Point(cx + 16 * Math.Pow(Math.Sin(a), 3) * k, cy - (13 * Math.Cos(a) - 5 * Math.Cos(2 * a) - 2 * Math.Cos(3 * a) - Math.Cos(4 * a)) * k));
            }
            else if (name == "welle") found.Add(new Point(r.X + r.Width * t, cy + Math.Sin(t * Math.PI * 4) * r.Height * 0.3));
            else if (name == "zickzack") found.Add(new Point(r.X + r.Width * t, r.Y + r.Height * (0.12 + 0.76 * Math.Abs((t * 6) % 2 - 1))));
            else
            {
                double a = t * Math.PI * 6, k = 0.06 + 0.4 * t;
                found.Add(new Point(cx + Math.Cos(a) * r.Height * k, cy + Math.Sin(a) * r.Height * k));
            }
        }
        return found;
    }

    static Border Chip(string text, Action click)
    {
        var b = new Border
        {
            Height = 30, CornerRadius = new CornerRadius(15), Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(4, 0, 4, 0), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)),
            Child = new TextBlock { Text = text, FontSize = 13, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
        };
        b.MouseLeftButtonDown += (o, e) => { e.Handled = true; click(); };
        return b;
    }

    // abgedunkelt über alle bildschirme: ziehen = malen, enter = speichern, entf = neu, esc = abbrechen
    public static void Draw(Action saved)
    {
        if (open != null) { open.Activate(); return; }
        var all = WF.SystemInformation.VirtualScreen;
        double s = Skin.Scale();
        var lines = new Canvas { Background = new SolidColorBrush(Color.FromArgb(165, 0, 0, 0)), Cursor = Cursors.Pen };
        var rows = new StackPanel();
        var help = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 24, 24, 30)), CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 14, 18, 14), Child = rows, Cursor = Cursors.Arrow };
        help.MouseLeftButtonDown += (o, e) => e.Handled = true; // aufs menü klicken malt nicht
        rows.Children.Add(new TextBlock { Text = Sprache.T("maustaste halten und malen, oder einen fertigen weg wählen\nenter = speichern + vorschau   \u00b7   entf = neu   \u00b7   esc = abbrechen"), FontFamily = Mac.Ui, FontSize = 15, Foreground = Brushes.White, TextAlignment = TextAlignment.Center });
        var main = WF.Screen.PrimaryScreen.Bounds;
        help.Width = 640;
        Canvas.SetLeft(help, (main.X - all.X + main.Width / 2.0) / s - 320);
        Canvas.SetTop(help, (main.Y - all.Y) / s + 80);
        lines.Children.Add(help);

        var points = new List<Point>(); // fenster-koordinaten
        Polyline stroke = null;
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            AllowsTransparency = true, Background = Brushes.Transparent, Title = Sprache.T("zack pfad zeichnen"), Content = lines,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = all.X / s, Top = all.Y / s, Width = all.Width / s, Height = all.Height / s,
        };
        Action<Point> add = p =>
        {
            if (points.Count > 0 && (p - points[points.Count - 1]).Length < 8) return;
            points.Add(p);
            stroke.Points.Add(p);
        };
        lines.MouseLeftButtonDown += (o, e) =>
        {
            stroke = new Polyline { Stroke = new SolidColorBrush(Intro.LineColor), StrokeThickness = 8, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
            lines.Children.Add(stroke);
            lines.CaptureMouse();
            add(e.GetPosition(lines));
        };
        lines.MouseMove += (o, e) => { if (lines.IsMouseCaptured) add(e.GetPosition(lines)); };
        lines.MouseLeftButtonUp += delegate { lines.ReleaseMouseCapture(); };
        Action clear = () =>
        {
            points.Clear();
            foreach (var old in lines.Children.OfType<Polyline>().ToList()) lines.Children.Remove(old);
        };
        var presets = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
        foreach (var preset in Presets)
        {
            var key = preset[0];
            presets.Children.Add(Chip(preset[1], () =>
            {
                clear();
                var area = key == "mitte" ? new Rect(0, (main.Y - all.Y) / s, all.Width / s, main.Height / s) : new Rect((main.X - all.X) / s + main.Width / s * 0.08, (main.Y - all.Y) / s + main.Height / s * 0.14, main.Width / s * 0.84, main.Height / s * 0.78);
                points.AddRange(Preset(key, area));
                var line = new Polyline { Stroke = new SolidColorBrush(Intro.LineColor), StrokeThickness = 8, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false };
                foreach (var p in points) line.Points.Add(p);
                lines.Children.Insert(0, line);
            }));
        }
        rows.Children.Add(presets);
        var styles = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), MaxWidth = 600 };
        var chips = new Dictionary<string, Border>();
        Action mark = () =>
        {
            var now = IntroTheme.Now;
            foreach (var c in chips) c.Value.Background = new SolidColorBrush(c.Key != now.Key ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(150, now.Main.R, now.Main.G, now.Main.B));
        };
        foreach (var theme in IntroTheme.All)
        {
            var key = theme.Key;
            var chip = Chip(theme.Name, () => { Config.Set("intro-stil", key); mark(); });
            chip.Margin = new Thickness(4, 0, 4, 6);
            chips[key] = chip;
            styles.Children.Add(chip);
        }
        mark();
        rows.Children.Add(styles);
        w.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape) w.Close();
            else if (e.Key == Key.Delete || e.Key == Key.Back) clear();
            else if (e.Key == Key.Enter && points.Count > 1)
            {
                Save(points.Select(p => new Point(p.X * s / all.Width, p.Y * s / all.Height)));
                Config.Set("intro-weg", "pfad");
                w.Close();
                saved();
            }
        };
        w.Closed += delegate { open = null; };
        open = w;
        w.Show();
        w.Activate();
        w.Focus();
    }
}

public partial class Intro
{
    [DllImport("gdi32.dll")] static extern IntPtr CreateEllipticRgn(int l, int t, int r, int b);

    List<D.PointF> route;
    readonly List<D.PointF> anchors = new List<D.PointF>(); // stützpunkte, von denen am ende der rest aufgeht
    float[] lengths;
    double drawSeconds, fillSeconds, painted;
    float brush, reach;

    bool straight;

    // erst ein feiner strich bis zum lichtpunkt, dann wächst der spalt, bis alles weg ist
    void LineFrame(D.PointF head, double fill)
    {
        double open = Ease(fill);
        foreach (var c in covers)
        {
            int line = (int)(route[0].Y - c.Screen.Y);
            int half = (int)(3 + Math.Max(Math.Abs(line), Math.Abs(c.Screen.Height - line)) * open);
            int left = fill > 0 ? 0 : (int)(Math.Min(route[0].X, head.X) - c.Screen.X);
            int right = fill > 0 ? c.Screen.Width : (int)(Math.Max(route[0].X, head.X) - c.Screen.X);
            var rgn = CreateRectRgn(0, 0, c.Screen.Width, c.Screen.Height);
            var hole = CreateRectRgn(left, line - half, right, line + half);
            CombineRgn(rgn, rgn, hole, 4); // ausschneiden
            DeleteObject(hole);
            SetWindowRgn(c.Handle, rgn, false); // windows übernimmt die region
        }
    }

    bool PreparePath()
    {
        if (Config.Get("intro-weg", "streifen") != "pfad") return false;
        route = IntroPath.Load(all);
        if (route == null) return false;
        lengths = new float[route.Count];
        for (int i = 1; i < route.Count; i++) lengths[i] = lengths[i - 1] + Distance(route[i - 1], route[i]);
        if (lengths[route.Count - 1] < 1) return false;
        brush = streakWidth * 0.6f;
        // längerer weg = etwas mehr zeit, aber nie ewig
        drawSeconds = Math.Max(1.4, Math.Min(4.5, lengths[route.Count - 1] / 2200.0)) * Speed;
        fillSeconds = 0.7 * Speed;
        // gerade waagrechte linie: statt kreisen geht der schirm sauber nach oben und unten auf
        straight = route.Max(p => p.Y) - route.Min(p => p.Y) < 2;
        total = drawSeconds + fillSeconds;

        for (int i = 0; i < 36; i++) anchors.Add(At(lengths[route.Count - 1] * i / 35f));
        // wie weit müssen die kreise wachsen, bis wirklich alles offen ist
        reach = 0;
        foreach (var c in covers)
            for (int x = c.Screen.Left; x <= c.Screen.Right; x += 80)
                for (int y = c.Screen.Top; y <= c.Screen.Bottom; y += 80)
                    reach = Math.Max(reach, anchors.Min(a => Distance(a, new D.PointF(x, y))));
        reach += 80;

        foreach (var c in covers) c.Left = CreateRectRgn(0, 0, c.Screen.Width, c.Screen.Height);
        return true;
    }

    static float Distance(D.PointF a, D.PointF b) { float x = a.X - b.X, y = a.Y - b.Y; return (float)Math.Sqrt(x * x + y * y); }

    D.PointF At(double length)
    {
        int i = 1;
        while (i < route.Count - 1 && lengths[i] < length) i++;
        double part = lengths[i] - lengths[i - 1];
        double t = part <= 0 ? 0 : Math.Max(0, Math.Min(1, (length - lengths[i - 1]) / part));
        return new D.PointF((float)(route[i - 1].X + (route[i].X - route[i - 1].X) * t), (float)(route[i - 1].Y + (route[i].Y - route[i - 1].Y) * t));
    }

    static void Punch(Cover c, D.PointF at, float radius)
    {
        int x = (int)(at.X - c.Screen.X), y = (int)(at.Y - c.Screen.Y), r = (int)radius;
        var hole = CreateEllipticRgn(x - r, y - r, x + r, y + r);
        CombineRgn(c.Left, c.Left, hole, 4); // ausschneiden
        DeleteObject(hole);
    }

    void PathFrame(double now)
    {
        var head = At(lengths[route.Count - 1] * Ease(Math.Max(0, Math.Min(1, now / drawSeconds))));
        double to = lengths[route.Count - 1] * Ease(Math.Max(0, Math.Min(1, now / drawSeconds)));
        double fill = Math.Max(0, Math.Min(1, (now - drawSeconds) / fillSeconds));
        if (straight) LineFrame(head, fill);
        for (; !straight && painted < to; painted += brush / 4)
        {
            var p = At(painted);
            foreach (var c in covers) Punch(c, p, brush);
        }
        foreach (var c in covers)
        {
            if (straight) break;
            Punch(c, head, brush);
            if (fill > 0) foreach (var a in anchors) Punch(c, a, (float)(brush + (reach - brush) * fill * fill));
            var copy = CreateRectRgn(0, 0, 0, 0);
            CombineRgn(copy, c.Left, copy, 5); // kopie, windows behält die übergebene region
            SetWindowRgn(c.Handle, copy, false);
        }
        // am ende schrumpft der lichtpunkt nicht, er fährt einfach aus dem blick, sobald alles offen ist
        var size = streakWidth;
        for (int i = 0; i < friends.Count; i++)
        {
            var p = At(Math.Max(0, to - (i + 1) * 85));
            if (fill > 0.3) Fly(friends[i], -32000, -32000);
            else Fly(friends[i], p.X + Math.Sin(now * 8 + i * 1.7) * 16, p.Y + Math.Cos(now * 6 + i) * 16);
        }
        Native.SetWindowPos(streakHandle, (IntPtr)(-1), fill > 0.5 ? -32000 : (int)head.X - size / 2, (int)head.Y - size / 2, size, size, 0x10);
    }
}
