// hintergründe: alle selbst gemalt. die animierten laufen in einem fenster hinter den desktop-symbolen
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WF = System.Windows.Forms;

public class Scene
{
    public readonly Canvas Root = new Canvas();
    // jede bewegung als uhr, damit man alle anhalten kann
    readonly List<AnimationClock> clocks = new List<AnimationClock>();
    readonly List<Action> moves = new List<Action>();
    readonly double w, h;
    int fps = 8;        // langsames treiben braucht nicht mehr
    readonly Random random = new Random(7); // fester startwert: standbild und animation sehen gleich aus

    public static readonly string[][] All =
    {
        new[] { "wellen", "wellen" }, new[] { "daemmerung", Sprache.T("dämmerung") }, new[] { "berge", Sprache.T("berge bei nacht") },
        new[] { "ozean", "ozean" }, new[] { "grafit", "grafit" },
        new[] { "polarlicht", Sprache.T("polarlicht (animiert)") }, new[] { "nebel", Sprache.T("farbnebel (animiert)") }, new[] { "schnee", Sprache.T("schneefall (animiert)") },
    };

    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "hintergrund.txt");

    public static string Choice
    {
        get
        {
            try
            {
                if (File.Exists(file))
                {
                    var key = File.ReadAllText(file).Trim();
                    if (Array.Exists(All, a => a[0] == key)) return key;
                }
            }
            catch { }
            return "wellen";
        }
        set
        {
            try { File.WriteAllText(file, value); }
            catch { }
        }
    }

    public static bool Animated(string key) { return key == "polarlicht" || key == "nebel" || key == "schnee"; }

    // "wellen" malt Skin selber, alles andere kommt von hier
    public Scene(string key, int width, int height)
    {
        w = width;
        h = height;
        Root.Width = w;
        Root.Height = h;
        Root.ClipToBounds = true;
        switch (key)
        {
            case "daemmerung":
                Sky(0x1B1446, 0x8A3A78, 0xFFA25C);
                Glow(0.62, 0.66, 0.30, 0.42, 0xFFD08A, 200);
                Disc(0.62, 0.66, h * 0.07, 0xFFE9C2);
                Ridge(0x6B2F62, 0.70, 0.62, 0.74, 0.66, 0.72, 0.60, 0.70);
                Ridge(0x3F1D4D, 0.80, 0.74, 0.82, 0.72, 0.84, 0.78, 0.76);
                Ridge(0x1D0F30, 0.90, 0.86, 0.92, 0.88, 0.84, 0.91, 0.87);
                break;
            case "berge":
                Night();
                break;
            case "ozean":
                Sky(0x0B2D5C, 0x2D86B8, 0xA9E4E0);
                Glow(0.3, 0.35, 0.28, 0.34, 0xFFFFFF, 90);
                for (int i = 0; i < 5; i++) Swell(0.56 + i * 0.09, i, new[] { 0x3CA5B4, 0x2A8AA6, 0x1D6C90, 0x134F76, 0x0B3458 }[i]);
                break;
            case "grafit":
                Sky(0x0E0F12, 0x1C1E24, 0x2B2E36);
                Glow(0.2, 0.3, 0.45, 0.6, 0x5A6272, 110);
                Glow(0.85, 0.85, 0.5, 0.6, 0x3E4C66, 120);
                break;
            case "polarlicht":
                Sky(0x030818, 0x07162E, 0x0E2C3F);
                Stars(160, 0.75, false);
                Bake();
                Stars(40, 0.75, true); // nur die paar funkelnden bleiben lebendig
                Aurora(0.30, 0.38, 0.34, 0.20, 0x35F2A6, 120, 17, 0.10);
                Aurora(0.58, 0.30, 0.40, 0.17, 0x2FC9E8, 100, 23, -0.12);
                Aurora(0.76, 0.46, 0.30, 0.22, 0x9B5CF0, 105, 29, 0.09);
                Ridge(0x081522, 0.82, 0.72, 0.84, 0.76, 0.86, 0.70, 0.80);
                Ridge(0x03080F, 0.92, 0.88, 0.93, 0.86, 0.94, 0.89, 0.91);
                break;
            case "nebel":
                Sky(0x0D0A24, 0x141033, 0x1B1440);
                Blob(0.20, 0.30, 0x5E5CE6, 19, 0.22, 0.14);
                Blob(0.72, 0.24, 0xFF375F, 26, -0.20, 0.18);
                Blob(0.48, 0.70, 0x0A84FF, 23, 0.18, -0.20);
                Blob(0.86, 0.76, 0xFF9F0A, 31, -0.24, -0.12);
                Blob(0.12, 0.82, 0x30D1C0, 29, 0.20, -0.16);
                break;
            case "schnee":
                fps = 20;
                Night();
                Bake();
                Snow(70);
                break;
        }
    }

    // alles bisher gemalte einmal in ein bild backen: sonst malt die software es bei jedem frame neu
    void Bake()
    {
        var back = Still();
        Root.Children.Clear();
        var img = Add(new Image { Source = back, Width = w, Height = h });
        // 1:1 kopieren: mit glättung wäre das bild teurer als alles, was es ersetzt
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
    }

    static Color Hex(int rgb, byte alpha = 255) { return Color.FromArgb(alpha, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }

    static SolidColorBrush Solid(int rgb, byte alpha = 255)
    {
        var b = new SolidColorBrush(Hex(rgb, alpha));
        b.Freeze();
        return b;
    }

    T Add<T>(T e, double left = 0, double top = 0) where T : UIElement
    {
        Canvas.SetLeft(e, left);
        Canvas.SetTop(e, top);
        Root.Children.Add(e);
        return e;
    }

    void Sky(int top, int middle, int bottom)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Hex(top), 0));
        g.GradientStops.Add(new GradientStop(Hex(middle), 0.55));
        g.GradientStops.Add(new GradientStop(Hex(bottom), 1));
        g.Freeze();
        Add(new Rectangle { Width = w, Height = h, Fill = g });
    }

    // weicher lichtfleck, mitte und größe als anteil vom bildschirm
    Ellipse Glow(double x, double y, double rx, double ry, int rgb, byte alpha)
    {
        var g = new RadialGradientBrush(Hex(rgb, alpha), Hex(rgb, 0));
        g.Freeze();
        return Add(new Ellipse { Width = 2 * rx * w, Height = 2 * ry * h, Fill = g }, (x - rx) * w, (y - ry) * h);
    }

    Ellipse Disc(double x, double y, double r, int rgb) { return Add(new Ellipse { Width = 2 * r, Height = 2 * r, Fill = Solid(rgb) }, x * w - r, y * h - r); }

    // bergkette: höhen von links nach rechts
    void Ridge(int rgb, params double[] heights)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, h), true, true);
            for (int i = 0; i < heights.Length; i++) c.LineTo(new Point(w * i / (heights.Length - 1), h * heights[i]), true, true);
            c.LineTo(new Point(w, h), true, false);
        }
        g.Freeze();
        Add(new System.Windows.Shapes.Path { Data = g, Fill = Solid(rgb) });
    }

    void Swell(double y, int phase, int rgb)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, h), true, true);
            c.LineTo(new Point(0, h * y), true, false);
            double step = w / 4.0;
            for (int i = 0; i < 4; i++)
            {
                double up = ((i + phase) % 2 == 0 ? -1 : 1) * h * 0.028;
                c.QuadraticBezierTo(new Point(step * i + step / 2, h * y + up), new Point(step * (i + 1), h * y), true, true);
            }
            c.LineTo(new Point(w, h), true, false);
        }
        g.Freeze();
        Add(new System.Windows.Shapes.Path { Data = g, Fill = Solid(rgb) });
    }

    void Stars(int count, double until, bool twinkle)
    {
        for (int i = 0; i < count; i++)
        {
            double size = 1 + random.NextDouble() * 2;
            var star = Add(new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.25 + random.NextDouble() * 0.7 },
                random.NextDouble() * w, random.NextDouble() * h * until);
            // nur jeder fünfte funkelt, das reicht fürs auge
            if (twinkle && i % 5 == 0) Move(star, UIElement.OpacityProperty, 0.1, 1, 1.5 + random.NextDouble() * 3, true);
        }
    }

    void Night()
    {
        Sky(0x070B1F, 0x142552, 0x3A5590);
        Stars(220, 0.62, false);
        Glow(0.78, 0.22, 0.14, 0.22, 0xBFD4FF, 90);
        Disc(0.78, 0.22, h * 0.045, 0xF4F7FF);
        Ridge(0x324A7E, 0.68, 0.52, 0.66, 0.46, 0.64, 0.56, 0.70, 0.54, 0.66);
        Ridge(0x1F305A, 0.78, 0.68, 0.80, 0.62, 0.76, 0.66, 0.82, 0.72, 0.74);
        Ridge(0x0C1530, 0.88, 0.84, 0.90, 0.80, 0.89, 0.85, 0.92, 0.82, 0.87);
    }

    // weicher fleck als fertiges kleines bild: ein verlauf, der jedes frame neu gerechnet wird, frisst in software einen ganzen kern
    Image Soft(double x, double y, double rx, double ry, int rgb, byte alpha, double skew)
    {
        double lean = Math.Abs(Math.Tan(skew * Math.PI / 180)) * ry * h; // platz für die schräge
        double fw = 2 * rx * w + 2 * lean, fh = 2 * ry * h;
        int bw = (int)(fw / 4) + 1, bh = (int)(fh / 4) + 1; // viertel reicht bei so weichem licht
        var g = new RadialGradientBrush(Hex(rgb, alpha), Hex(rgb, 0));
        var dot = new DrawingVisual();
        using (var dc = dot.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(bw / fw, bh / fh));
            dc.PushTransform(new TranslateTransform(fw / 2, fh / 2));
            dc.PushTransform(new SkewTransform(skew, 0));
            dc.DrawEllipse(g, null, new Point(), rx * w, ry * h);
        }
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dot);
        bmp.Freeze();
        var img = Add(new Image { Source = bmp, Width = fw, Height = fh, Stretch = Stretch.Fill }, x * w - fw / 2, y * h - fh / 2);
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor); // mit glättung dreimal so teuer
        return img;
    }

    void Aurora(double x, double y, double rx, double ry, int rgb, byte alpha, double seconds, double drift)
    {
        var light = Soft(x, y, rx, ry, rgb, alpha, -18);
        var slide = new TranslateTransform();
        var stretch = new ScaleTransform(1, 1);
        var group = new TransformGroup();
        group.Children.Add(stretch);
        group.Children.Add(slide);
        light.RenderTransform = group;
        light.RenderTransformOrigin = new Point(0.5, 0.5);
        Move(slide, TranslateTransform.XProperty, -drift * w, drift * w, seconds, true);
        Move(stretch, ScaleTransform.ScaleYProperty, 0.75, 1.35, seconds * 0.6, true);
    }

    void Blob(double x, double y, int rgb, double seconds, double dx, double dy)
    {
        var blob = Soft(x, y, 0.34, 0.52, rgb, 170, 0);
        var slide = new TranslateTransform();
        blob.RenderTransform = slide;
        Move(slide, TranslateTransform.XProperty, 0, dx * w, seconds, true);
        Move(slide, TranslateTransform.YProperty, 0, dy * h, seconds * 1.3, true);
    }

    void Snow(int count)
    {
        for (int i = 0; i < count; i++)
        {
            double size = 2 + random.NextDouble() * 4, top = random.NextDouble() * h;
            var flake = Add(new Ellipse { Width = size, Height = size, Fill = Brushes.White, Opacity = 0.35 + size / 10 }, random.NextDouble() * w, top);
            var slide = new TranslateTransform();
            flake.RenderTransform = slide;
            double fall = 130 / size; // große flocken sind näher und fallen schneller
            // fängt da an, wo sie im standbild liegt, und läuft dann immer wieder von oben durch
            Move(slide, TranslateTransform.YProperty, -top - 10, h - top + 10, fall, false, fall * (top + 10) / (h + 20));
            Move(slide, TranslateTransform.XProperty, -18, 18, 2 + random.NextDouble() * 3, true);
        }
    }

    void Move(Animatable target, DependencyProperty property, double from, double to, double seconds, bool back, double start = 0)
    {
        moves.Add(() => target.ApplyAnimationClock(property, Clock(from, to, seconds, back, start)));
    }

    void Move(UIElement target, DependencyProperty property, double from, double to, double seconds, bool back)
    {
        moves.Add(() => target.ApplyAnimationClock(property, Clock(from, to, seconds, back, 0)));
    }

    AnimationClock Clock(double from, double to, double seconds, bool back, double start)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(seconds)) { AutoReverse = back, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-start) };
        if (back) a.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };
        Timeline.SetDesiredFrameRate(a, fps); // spart strom
        var clock = a.CreateClock();
        clocks.Add(clock);
        return clock;
    }

    public void Play()
    {
        foreach (var m in moves) m();
    }

    public void Pause(bool on)
    {
        foreach (var c in clocks)
            if (on) c.Controller.Pause(); else c.Controller.Resume();
    }

    public void Stop()
    {
        foreach (var c in clocks) c.Controller.Remove();
        clocks.Clear();
    }

    public System.Windows.Media.Imaging.RenderTargetBitmap Still()
    {
        Root.Measure(new Size(w, h));
        Root.Arrange(new Rect(0, 0, w, h));
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(Root);
        bmp.Freeze();
        return bmp;
    }
}

// ein animierter hintergrund auf einem bildschirm, zwischen wallpaper und desktop-symbolen
public class LiveWall
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);

    readonly IntPtr host;
    readonly HwndSource source;
    readonly Scene scene;
    bool paused;

    LiveWall(IntPtr host, HwndSource source, Scene scene)
    {
        this.host = host;
        this.source = source;
        this.scene = scene;
    }

    // null = geht auf diesem windows nicht, dann bleibt das standbild
    public static LiveWall Show(string key, WF.Screen screen)
    {
        var progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return null;
        IntPtr ignore;
        SendMessageTimeout(progman, 0x052C, (IntPtr)0xD, (IntPtr)1, 0, 1000, out ignore);

        // neues windows 11: die symbole liegen direkt in Progman. älter: in einem WorkerW, dahinter ein zweiter
        var icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        var parent = progman;
        if (icons == IntPtr.Zero)
        {
            var worker = IntPtr.Zero;
            while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
                if (FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) break;
            if (worker == IntPtr.Zero) return null;
            parent = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null);
            if (parent == IntPtr.Zero) return null;
        }

        var b = screen.Bounds;
        var all = WF.SystemInformation.VirtualScreen;
        // eigenes layered-fenster als halter: wpf wirft das flag bei seinen eigenen fenstern weg,
        // und ohne das zeichnet windows 11 hier nur das standbild
        var host = CreateWindowEx(0x80000 | 0x08000000, "Static", Sprache.T("zack hintergrund"), 0x40000000 | 0x10000000 | 0x02000000, // clipchildren: sonst malt "Static" grau übers bild
            b.Left - all.Left, b.Top - all.Top, b.Width, b.Height, parent, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (host == IntPtr.Zero) return null;
        SetLayeredWindowAttributes(host, 0, 255, 2);
        // direkt unter die symbole (bzw. im WorkerW nach oben)
        SetWindowPos(host, icons, 0, 0, 0, 0, 0x13);

        var source = new HwndSource(new HwndSourceParameters("zack hintergrund bild")
        {
            ParentWindow = host,
            WindowStyle = 0x40000000 | 0x10000000, // kind-fenster, sichtbar
            Width = b.Width,
            Height = b.Height,
        });

        // in software zeichnen: die grafikkarten-ausgabe kommt durch das layered-fenster nur als erstes bild an
        source.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;

        var scene = new Scene(key, b.Width, b.Height);
        double dpi = Skin.Scale();
        scene.Root.LayoutTransform = new ScaleTransform(1 / dpi, 1 / dpi);
        source.RootVisual = scene.Root;
        if (SystemParameters.ClientAreaAnimation) scene.Play();
        return new LiveWall(host, source, scene);
    }

    public void Pause(bool on)
    {
        if (on == paused) return;
        paused = on;
        scene.Pause(on);
    }

    public void Close()
    {
        scene.Stop();
        if (!source.IsDisposed) source.Dispose();
        DestroyWindow(host);
    }
}
