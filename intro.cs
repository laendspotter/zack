// ladescreen beim start: deckt alles ab, bis zack fertig ist. dann wischt ein lichtstreifen
// 1. die leiste oben, 2. den hintergrund, 3. das dock frei. danach ton und willkommens-banner
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using D = System.Drawing;
using WF = System.Windows.Forms;

public partial class Intro
{
    public static string Welcome { get { return Sprache.T("herzlich willkommen auf deinem desktop"); } }

    [DllImport("winmm.dll")] static extern int timeBeginPeriod(int ms); // genaue pausen, sonst nur ~64 pro sekunde
    [DllImport("winmm.dll")] static extern int timeEndPeriod(int ms);

    bool running; // solange der takt-thread läuft, darf keiner die fenster wegräumen
    [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
    [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dest, IntPtr a, IntPtr b, int mode);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);

    // ein abschnitt: waagrechtes band, das der streifen von links nach rechts freiwischt
    class Band { public double Start, Seconds; public int Kind; } // 0 = leiste oben, 1 = mitte, 2 = dock

    class Cover { public Window Window; public IntPtr Handle, Left; public D.Rectangle Screen; public int Top, Bottom; }

    readonly List<Cover> covers = new List<Cover>();
    readonly List<FrameworkElement> loading = new List<FrameworkElement>();
    readonly DispatcherTimer guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
    readonly DateTime shownAt = DateTime.Now;
    readonly double[] edges = new double[3];
    Rectangle progress;
    Window streak;
    IntPtr streakHandle;
    Band[] bands;
    D.Rectangle all;
    Color color;
    int fps, streakWidth, frames;
    double total;
    bool sweeping;
    volatile bool done;
    D.Rectangle primary;

    static Intro current;
    public static bool Running { get { return current != null; } }
    public static bool Sweeping { get { return current != null && current.sweeping; } }

    // ---------- einstellungen ----------

    public static bool On { get { return Config.Get("intro", "an") == "an"; } }
    static double Speed { get { var v = Config.Get("intro-tempo", "normal"); return v == "gemuetlich" ? 1.6 : v == "flott" ? 0.6 : 1; } }
    public static Color StreakColor
    {
        get
        {
            var v = Config.Get("intro-farbe", "akzent");
            return v == "akzent" ? Config.Accent.Color : Config.Parse(v) ?? Config.Accent.Color;
        }
    }

    static IntroTheme Theme { get { return IntroTheme.Now; } }
    // farbe vom streifen: selbst gewählt, sonst die vom theme (licht nimmt die akzentfarbe)
    public static Color LineColor { get { return Theme.Key != "licht" && Config.Get("intro-farbe", "akzent") == "akzent" ? Theme.Main : StreakColor; } }

    // die kleinen herzen und sterne, die dem streifen nachfliegen
    class Friend { public Window Window; public IntPtr Handle; public int Size; }
    readonly List<Friend> friends = new List<Friend>();

    static System.Windows.Shapes.Path Shaped(string data, Color fill, double size)
    {
        return new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(data), Fill = new SolidColorBrush(fill), Stretch = Stretch.Uniform, Width = size, Height = size,
            Stroke = Brushes.White, StrokeThickness = Math.Max(1.5, size / 24),
            Effect = new DropShadowEffect { Color = fill, BlurRadius = size / 3, ShadowDepth = 0, Opacity = 0.9 },
        };
    }

    void MakeFriends()
    {
        var theme = Theme;
        for (int i = 0; i < theme.Friends.Length; i++)
        {
            int size = 64 - i * 7;
            var w = Plain(true);
            w.IsHitTestVisible = false;
            var tint = theme.Colors[i % theme.Colors.Length];
            UIElement art = theme.Friends[i] == "herz" ? (UIElement)Shaped(IntroTheme.Heart, tint, size * 0.62)
                : new TextBlock { Text = theme.Friends[i], FontSize = size * 0.66, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(tint), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            w.Content = new Grid { Children = { art } };
            var f = new Friend { Window = w, Handle = Handle(w, true), Size = size };
            w.Show();
            Native.SetWindowPos(f.Handle, (IntPtr)(-1), -32000, -32000, size, size, 0x10);
            friends.Add(f);
        }
    }

    static void Fly(Friend f, double x, double y)
    {
        Native.SetWindowPos(f.Handle, (IntPtr)(-1), (int)x - f.Size / 2, (int)y - f.Size / 2, f.Size, f.Size, 0x10);
    }

    // ---------- anzeigen ----------

    bool black; // das große reveal nach der einführung: aus dem schwarzen, ohne ladebalken

    public static Intro Reveal() { return Show(true); }

    public static Intro Show() { return Show(false); }

    static Intro Show(bool black)
    {
        if (current != null) return current;
        try
        {
            current = new Intro { black = black };
            // die insel kommt erst, wenn die animation durch ist
            foreach (var pill in Application.Current.Windows.OfType<Island>().ToList()) pill.Hide();
            current.Build();
            return current;
        }
        catch { if (current != null) current.Close(); return null; }
    }

    static Window Plain(bool transparent)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            AllowsTransparency = transparent, Background = transparent ? Brushes.Transparent : Brushes.Black, Title = Sprache.T("zack ladescreen"),
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 100, Height = 100,
        };
        return w;
    }

    static IntPtr Handle(Window w, bool clickThrough)
    {
        var h = new WindowInteropHelper(w).EnsureHandle();
        // nicht in alt+tab, klaut nie den fokus
        Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000 | (clickThrough ? 0x20 : 0));
        return h;
    }

    static void Front(IntPtr h) { Native.SetWindowPos(h, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    void Build()
    {
        color = LineColor;
        int.TryParse(Config.Get("intro-fps", "144"), out fps);
        if (fps < 30 || fps > 144) fps = 144;
        var width = Config.Get("intro-breite", "normal");
        streakWidth = width == "schmal" ? 120 : width == "breit" ? 460 : 260;
        all = WF.SystemInformation.VirtualScreen;
        double s = Skin.Scale();

        foreach (var screen in WF.Screen.AllScreens)
        {
            var b = screen.Bounds;
            var c = new Cover { Screen = b, Top = (int)(48 * s), Bottom = screen.Primary ? (int)(Skin.DockReserve * s) : (int)(48 * s) };
            var root = new Grid { Background = black ? (Brush)Brushes.Black : new LinearGradientBrush(Theme.Top, Theme.Bottom, 60) };
            if (screen.Primary && !black)
            {
                var box = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                box.Children.Add(new TextBlock { Text = ("zack " + Theme.Suffix).Trim(), FontFamily = Mac.Ui, FontSize = 64, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center });
                var track = new Grid { Width = 220, Height = 4, Margin = new Thickness(0, 26, 0, 0) };
                track.Children.Add(new Rectangle { RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)) });
                progress = new Rectangle { RadiusX = 2, RadiusY = 2, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
                track.Children.Add(progress);
                box.Children.Add(track);
                root.Children.Add(box);
                loading.Add(box);
            }
            c.Window = Plain(false);
            c.Window.Content = root;
            c.Handle = Handle(c.Window, false);
            c.Window.Show();
            Native.SetWindowPos(c.Handle, (IntPtr)(-1), b.X, b.Y, b.Width, b.Height, 0x10);
            // notausgang, falls mal was hängt
            c.Window.MouseDown += delegate { Close(); };
            covers.Add(c);
        }
        // leiste, dock und insel holen sich selber nach vorn, also öfter wieder drüber
        guard.Tick += delegate
        {
            if ((DateTime.Now - shownAt).TotalSeconds > 25) { Close(); return; } // nie ewig den schirm verdecken
            if (!sweeping) foreach (var c in covers) Front(c.Handle);
        };
        guard.Start();
        Progress(0.2);
    }

    // schwarzer vorhang auf allen bildschirmen, direkt hinter dem fenster der einführung
    public static Action Curtain(Window front)
    {
        var sheets = new List<Window>();
        var handles = new List<IntPtr>();
        foreach (var screen in WF.Screen.AllScreens)
        {
            var b = screen.Bounds;
            var sheet = Plain(false);
            var h = Handle(sheet, false);
            sheet.Show();
            Native.SetWindowPos(h, (IntPtr)(-1), b.X, b.Y, b.Width, b.Height, 0x10);
            sheets.Add(sheet);
            handles.Add(h);
        }
        var keep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        keep.Tick += delegate
        {
            // während der vorschau weg (sonst deckt sie nur schwarz auf), beim pfad-malen nicht vordrängeln
            foreach (var sheet in sheets) sheet.Visibility = Running ? Visibility.Hidden : Visibility.Visible;
            if (Running || IntroPath.Drawing || !front.IsVisible) return;
            var top = new WindowInteropHelper(front).Handle;
            Front(top);
            foreach (var h in handles) Native.SetWindowPos(h, top, 0, 0, 0, 0, 0x13);
        };
        keep.Start();
        return () =>
        {
            keep.Stop();
            foreach (var sheet in sheets) sheet.Close();
            sheets.Clear();
        };
    }

    public void Progress(double value)
    {
        if (progress == null || done) return;
        progress.BeginAnimation(FrameworkElement.WidthProperty, new DoubleAnimation(220 * value, TimeSpan.FromMilliseconds(450)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    // alles geladen: balken voll, kurz wirken lassen, dann wischen
    public void Ready()
    {
        if (sweeping || done) return;
        sweeping = true;
        Progress(1);
        var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(600, 1400 - (DateTime.Now - shownAt).TotalMilliseconds)) };
        wait.Tick += delegate
        {
            wait.Stop();
            if (done) return;
            foreach (var box in loading) box.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(280)));
            var fade = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            fade.Tick += delegate { fade.Stop(); if (!done) Sweep(); };
            fade.Start();
        };
        wait.Start();
    }

    // ---------- der streifen ----------

    void Sweep()
    {
        double speed = Speed;
        bands = new[]
        {
            new Band { Kind = 0, Seconds = 0.75 * speed },
            new Band { Kind = 1, Seconds = 1.35 * speed },
            new Band { Kind = 2, Seconds = 0.85 * speed },
        };
        double at = 0;
        foreach (var b in bands) { b.Start = at; at += b.Seconds * 0.88; } // leicht überlappend, damit nix stockt
        total = bands[2].Start + bands[2].Seconds;
        for (int i = 0; i < edges.Length; i++) edges[i] = -1;
        bool own = PreparePath(); // selbst gezeichneter weg statt der drei streifen

        streak = Plain(true);
        streak.IsHitTestVisible = false;
        var light = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(120, color.R, color.G, color.B), 0.38));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(235, 255, 255, 255), 0.5));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(120, color.R, color.G, color.B), 0.62));
        light.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        light.Freeze();
        var glow = new RadialGradientBrush();
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 255, 255), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(190, color.R, color.G, color.B), 0.35));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
        glow.Freeze();
        streak.Content = own ? (Shape)new Ellipse { Fill = glow } : new Rectangle { Fill = light };
        if (Theme.Head != null && own) streak.Content = new Grid { Children = { new Ellipse { Fill = glow }, Shaped(Theme.Head, color, Math.Max(56, streakWidth * 0.34)) } };
        streakHandle = Handle(streak, true);
        streak.Show();
        MakeFriends();

        primary = WF.Screen.PrimaryScreen.Bounds;
        // eigener takt: wpf selber zeichnet hier nur mit 60 bildern, windows kann mehr
        running = true;
        new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal }.Start();
    }

    // läuft neben dem ui-thread und fasst nur windows-fenster an, nix von wpf
    void Run()
    {
        timeBeginPeriod(1);
        try
        {
            var clock = Stopwatch.StartNew();
            double next = 0;
            while (!done)
            {
                double now = clock.Elapsed.TotalSeconds;
                if (now < next) { Thread.Sleep(next - now > 0.002 ? 1 : 0); continue; }
                next = Math.Max(next + 1.0 / fps, now); // wer hinterherhinkt, holt nix nach
                if (route != null) { frames++; PathFrame(now); if (frames % 12 == 0) FrontAll(); }
                else Frame(now);
                if (now >= total) break;
            }
        }
        catch { } // eine animation darf zack nie mitreißen
        finally { timeEndPeriod(1); }
        guard.Dispatcher.BeginInvoke((Action)delegate
        {
            running = false;
            if (done) Cleanup(); else Finish();
        });
    }

    static double Ease(double t) { return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(-2 * t + 2, 3) / 2; }

    void Frame(double now)
    {
        frames++;

        int from = all.Left - streakWidth / 2, to = all.Right + streakWidth / 2;
        Band lead = bands[0];
        for (int i = 0; i < bands.Length; i++)
        {
            double t = Math.Max(0, Math.Min(1, (now - bands[i].Start) / bands[i].Seconds));
            edges[i] = from + (to - from) * Ease(t);
            if (now >= bands[i].Start) lead = bands[i];
        }
        foreach (var c in covers) Cut(c);
        if (frames % 12 == 0) FrontAll(); // jedes bild wäre unnötig teuer
        MoveStreak(lead);
        for (int i = 0; i < friends.Count; i++)
        {
            var screen = WF.Screen.FromPoint(new D.Point((int)edges[lead.Kind], primary.Y + primary.Height / 2)).Bounds;
            double middle = lead.Kind == 0 ? screen.Top + 40 : lead.Kind == 2 ? screen.Bottom - 60 : screen.Top + screen.Height / 2.0;
            double swing = lead.Kind == 1 ? screen.Height * 0.28 : 14;
            Fly(friends[i], edges[lead.Kind] - 30 - i * 75, middle + Math.Sin(now * 7 - i * 1.3) * swing);
        }
    }

    void FrontAll()
    {
        foreach (var c in covers) Front(c.Handle);
        Front(streakHandle);
        foreach (var f in friends) Front(f.Handle);
    }

    // was vom abdeckfenster noch übrig ist: in jedem band alles rechts von der kante
    void Cut(Cover c)
    {
        var b = c.Screen;
        var rows = new[] { new[] { 0, c.Top }, new[] { c.Top, b.Height - c.Bottom }, new[] { b.Height - c.Bottom, b.Height } };
        var rgn = CreateRectRgn(0, 0, 0, 0);
        for (int i = 0; i < 3; i++)
        {
            int left = (int)Math.Max(0, Math.Min(b.Width, edges[i] - b.X));
            var part = CreateRectRgn(left, rows[i][0], b.Width, rows[i][1]);
            CombineRgn(rgn, rgn, part, 2); // vereinigen
            DeleteObject(part);
        }
        SetWindowRgn(c.Handle, rgn, false); // windows übernimmt die region
    }

    void MoveStreak(Band band)
    {
        var x = edges[band.Kind];
        var screen = covers.Select(c => c.Screen).FirstOrDefault(r => x >= r.Left && x < r.Right);
        if (screen.Width == 0) screen = primary;
        var cover = covers.First(c => c.Screen == screen);
        int y = band.Kind == 0 ? screen.Top : band.Kind == 1 ? screen.Top + cover.Top : screen.Bottom - cover.Bottom;
        int h = band.Kind == 0 ? cover.Top : band.Kind == 1 ? screen.Height - cover.Top - cover.Bottom : cover.Bottom;
        Native.SetWindowPos(streakHandle, (IntPtr)(-1), (int)x - streakWidth / 2, y, streakWidth, h, 0x10);
    }

    // ---------- ton und banner ----------

    void Finish()
    {
        // messwert zum nachprüfen, nur wenn die datei schon da ist
        var probe = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "intro-messen");
        if (File.Exists(probe))
            try { File.WriteAllText(probe, frames + Sprache.T(" bilder in ") + total.ToString("0.00") + " s = " + (int)(frames / total) + " fps"); }
            catch { }
        Close();
        if (Config.Get("intro-ton", "an") == "an") XpSounds.Welcome();
        if (!Demo.Running && Config.Get("intro-banner", "an") == "an") Banner();
    }

    static void Banner()
    {
        var text = Config.Get("intro-text", Welcome).Trim();
        if (text.Length == 0) return;
        double seconds;
        if (!double.TryParse(Config.Get("intro-dauer", "4"), out seconds)) seconds = 4;

        var w = Plain(true);
        w.IsHitTestVisible = false;
        var theme = Theme;
        var label = new TextBlock { Text = theme.Suffix.Length > 0 ? theme.Suffix + "  " + text + "  " + theme.Suffix : text, FontFamily = Mac.Ui, FontSize = 26, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(theme.BannerText), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 820 };
        var glass = new Border
        {
            Child = label, Padding = new Thickness(42, 24, 42, 26), CornerRadius = new CornerRadius(28),
            Background = new LinearGradientBrush(theme.BannerA, theme.BannerB, 30) { Opacity = 0.95 }, BorderThickness = new Thickness(1.5),
            BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 12, Direction = 270, Opacity = 0.45 },
        };
        var zoom = new ScaleTransform(0.9, 0.9);
        glass.RenderTransform = zoom;
        glass.RenderTransformOrigin = new Point(0.5, 0.5);
        w.Content = new Grid { Children = { glass } };
        var screen = WF.Screen.PrimaryScreen.Bounds;
        double s = Skin.Scale();
        w.Width = 1000;
        w.Height = 260;
        w.Left = (screen.X + screen.Width / 2.0) / s - w.Width / 2;
        w.Top = (screen.Y + screen.Height / 2.0) / s - w.Height / 2;
        w.Opacity = 0;
        Handle(w, true);
        w.Show();

        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var time = TimeSpan.FromMilliseconds(650);
        w.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
        Feder.Scale(zoom, 1, 0.55, 0.68);
        var hold = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1, Math.Min(15, seconds))) };
        hold.Tick += delegate
        {
            hold.Stop();
            Feder.Scale(zoom, 0.96, 0.5);
            var out_ = new DoubleAnimation(0, TimeSpan.FromMilliseconds(500)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
            out_.Completed += delegate { w.Close(); };
            w.BeginAnimation(UIElement.OpacityProperty, out_);
        };
        hold.Start();
    }

    public void Close()
    {
        if (done) return;
        done = true;
        guard.Stop();
        foreach (var c in covers) Native.ShowWindow(c.Handle, 0);
        // läuft der takt noch, räumt er selber auf, sobald er fertig ist
        if (!running) Cleanup();
    }

    void Cleanup()
    {
        if (streak != null) streak.Close();
        foreach (var f in friends) f.Window.Close();
        friends.Clear();
        foreach (var c in covers) if (c.Left != IntPtr.Zero) DeleteObject(c.Left);
        foreach (var c in covers) c.Window.Close();
        covers.Clear();
        current = null;
    }
}
