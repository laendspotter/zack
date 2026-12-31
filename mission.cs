// mission control: alle offenen fenster nebeneinander, live. sie fliegen von ihrem platz ins raster und zurück
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using D = System.Drawing;
using WF = System.Windows.Forms;

public static class Mission
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct PROPS { public int flags; public RECT to, from; public byte opacity; public int visible, clientOnly; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr into, IntPtr source, out IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref PROPS p);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);

    class Item
    {
        public OpenWindow Window;
        public Rect From, To; // in pixeln, relativ zum bildschirm
        public IntPtr Thumb;
        public Border Ring;
        public List<UIElement> Parts = new List<UIElement>();
    }

    static Window view;
    static List<Item> items;
    static IntPtr handle;
    static EventHandler frame;
    static Canvas layer;
    static bool leaving;
    static Item picked;
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    static double Duration
    {
        get { var v = Config.Get("anim-tempo", "normal"); return v == "aus" ? 0.001 : v == "ruhig" ? 0.42 : v == "flott" ? 0.18 : 0.28; }
    }

    public static void Toggle()
    {
        if (view != null) Leave(null);
        else Enter();
    }

    static void Enter()
    {
        var screen = WF.Screen.FromPoint(WF.Cursor.Position);
        var b = screen.Bounds;
        double scale = Skin.Scale();
        items = new List<Item>();
        var hidden = new List<OpenWindow>();
        foreach (var w in Zack.OpenWindows())
        {
            RECT r;
            if (Native.IsIconic(w.Handle)) { hidden.Add(w); continue; }
            if (DwmGetWindowAttribute(w.Handle, 9, out r, 16) != 0 && !GetWindowRect(w.Handle, out r)) continue;
            if (r.r - r.l < 160 || r.b - r.t < 100) continue;
            items.Add(new Item { Window = w, From = new Rect(r.l - b.Left, r.t - b.Top, r.r - r.l, r.b - r.t) });
        }
        Arrange(b.Width, b.Height, scale);

        layer = new Canvas { Opacity = 0 };
        view = new Window
        {
            Title = "zack mission", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            Background = Backdrop(b), FontFamily = Mac.Ui, Content = layer, Left = b.Left / scale, Top = b.Top / scale, Width = b.Width / scale, Height = b.Height / scale,
        };
        leaving = false;
        view.SourceInitialized += delegate
        {
            handle = new WindowInteropHelper(view).Handle;
            int off = 1;
            DwmSetWindowAttribute(handle, 3, ref off, 4); // ohne die windows-einblendung
            Native.SetWindowPos(handle, (IntPtr)(-1), b.Left, b.Top, b.Width, b.Height, 0x10);
        };
        picked = null;
        view.KeyDown += (o, e) =>
        {
            e.Handled = true;
            if (e.Key == Key.Escape || e.Key == Key.Space) Leave(null);
            else if (e.Key == Key.Enter) Leave(picked);
            else if (e.Key == Key.Left) Step(-1, 0);
            else if (e.Key == Key.Right || e.Key == Key.Tab) Step(1, 0);
            else if (e.Key == Key.Up) Step(0, -1);
            else if (e.Key == Key.Down) Step(0, 1);
            else if (e.Key == Key.W && picked != null) Shut(picked);
        };
        view.MouseLeftButtonUp += delegate { Leave(null); };
        view.Deactivated += delegate { Leave(null); }; // alt+tab o. ä.: nicht über allem kleben bleiben
        view.MouseRightButtonUp += delegate { Leave(null); };
        view.Show();
        view.Activate();
        Native.SetForegroundWindow(handle);

        // unterste zuerst, dann liegen die vorderen beim fliegen auch vorne
        for (int i = items.Count - 1; i >= 0; i--) Register(items[i]);
        foreach (var item in items) Tile(item, scale);
        Minimized(hidden, b.Width / scale, b.Height / scale);
        if (items.Count == 0 && hidden.Count == 0)
        {
            var none = new TextBlock { Text = Sprache.T("keine fenster offen"), Foreground = Brushes.White, FontSize = 22, Width = b.Width / scale, TextAlignment = TextAlignment.Center };
            Canvas.SetTop(none, b.Height / scale / 2 - 16);
            layer.Children.Add(none);
        }
        Animate(true, delegate { });
    }

    static void Register(Item item)
    {
        if (DwmRegisterThumbnail(handle, item.Window.Handle, out item.Thumb) != 0) item.Thumb = IntPtr.Zero;
        else Draw(item, item.From);
    }

    static void Draw(Item item, Rect r)
    {
        if (item.Thumb == IntPtr.Zero) return;
        var p = new PROPS { flags = 1 | 4 | 8 | 16, opacity = 255, visible = 1, to = new RECT { l = (int)r.Left, t = (int)r.Top, r = (int)r.Right, b = (int)r.Bottom } };
        DwmUpdateThumbnailProperties(item.Thumb, ref p);
    }

    // so viele reihen, dass die fenster möglichst groß bleiben. reihenfolge grob wie auf dem schirm
    static void Arrange(double width, double height, double scale)
    {
        int n = items.Count;
        if (n == 0) return;
        double side = width * 0.05, top = height * 0.09, gap = 36 * scale, label = 40 * scale;
        double w = width - 2 * side, h = height - top - height * 0.08;
        int rows = 1;
        double best = -1;
        for (int r = 1; r <= Math.Min(n, 5); r++)
        {
            int c = (n + r - 1) / r;
            double sum = items.Sum(i => Math.Max(0, Math.Min(1, Math.Min((w / c - gap) / i.From.Width, (h / r - gap - label) / i.From.Height))));
            if (sum > best) { best = sum; rows = r; }
        }
        int cols = (n + rows - 1) / rows;
        var order = items.OrderBy(i => i.From.Top + i.From.Height / 2).ToList();
        double cw = w / cols, ch = h / rows;
        for (int row = 0; row < rows; row++)
        {
            var line = order.Skip(row * cols).Take(cols).OrderBy(i => i.From.Left + i.From.Width / 2).ToList();
            double start = side + (w - line.Count * cw) / 2;
            for (int col = 0; col < line.Count; col++)
            {
                var i = line[col];
                double s = Math.Max(0.02, Math.Min(1, Math.Min((cw - gap) / i.From.Width, (ch - gap - label) / i.From.Height)));
                double iw = i.From.Width * s, ih = i.From.Height * s;
                i.To = new Rect(start + col * cw + (cw - iw) / 2, top + row * ch + (ch - label - ih) / 2, iw, ih);
            }
        }
    }

    // rahmen beim drüberfahren und der name darunter. das bild selber malt windows darüber
    static void Tile(Item item, double scale)
    {
        var r = item.To;
        double x = r.Left / scale, y = r.Top / scale, w = r.Width / scale, h = r.Height / scale;
        var ring = new Border { Width = w + 12, Height = h + 12, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(5), BorderBrush = Brushes.Transparent, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        Canvas.SetLeft(ring, x - 6);
        Canvas.SetTop(ring, y - 6);
        item.Ring = ring;
        item.Parts.Add(ring);
        ring.MouseEnter += delegate { Pick(item); };
        ring.MouseLeftButtonUp += (o, e) => { e.Handled = true; Leave(item); };
        layer.Children.Add(ring);

        var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        var icon = Icon(item.Window.Path);
        if (icon != null) line.Children.Add(new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 7, 0) });
        line.Children.Add(new TextBlock { Text = item.Window.Title, Foreground = Brushes.White, FontSize = 13, MaxWidth = Math.Max(40, w - 30), TextTrimming = TextTrimming.CharacterEllipsis });
        var holder = new Grid { Width = w };
        holder.Children.Add(line);
        Canvas.SetLeft(holder, x);
        Canvas.SetTop(holder, y + h + 12);
        layer.Children.Add(holder);
        item.Parts.Add(holder);

        // ✕ über der oberen linken ecke, außerhalb vom bild (das malt windows, da käme nix drüber)
        var close = new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Color.FromRgb(70, 72, 80)), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "✕", Foreground = Brushes.White, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        Canvas.SetLeft(close, x - 6);
        Canvas.SetTop(close, y - 30);
        close.MouseEnter += delegate { Pick(item); };
        close.MouseLeftButtonUp += (o, e) => { e.Handled = true; Shut(item); };
        layer.Children.Add(close);
        item.Parts.Add(close);
    }

    // minimierte haben kein bild, also als namen in einer reihe unten
    static void Minimized(List<OpenWindow> list, double width, double height)
    {
        if (list.Count == 0) return;
        var row = new WrapPanel { Width = width * 0.9, HorizontalAlignment = HorizontalAlignment.Center };
        var holder = new Grid { Width = width };
        holder.Children.Add(row);
        foreach (var w in list)
        {
            var window = w;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var icon = Icon(window.Path);
            if (icon != null) line.Children.Add(new Image { Source = icon, Width = 18, Height = 18, Margin = new Thickness(0, 0, 7, 0) });
            line.Children.Add(new TextBlock { Text = window.Title, Foreground = Brushes.White, FontSize = 12.5, MaxWidth = 180, TextTrimming = TextTrimming.CharacterEllipsis });
            var chip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(12, 6, 12, 7), Margin = new Thickness(4), Cursor = Cursors.Hand, Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), Child = line };
            chip.MouseLeftButtonUp += (o, e) =>
            {
                e.Handled = true;
                Leave(null);
                Native.ShowWindow(window.Handle, 9);
                Native.SetForegroundWindow(window.Handle);
            };
            row.Children.Add(chip);
        }
        Canvas.SetTop(holder, height - 72);
        layer.Children.Add(holder);
    }

    static void Pick(Item item)
    {
        if (picked != null) picked.Ring.BorderBrush = Brushes.Transparent;
        picked = item;
        if (item != null) item.Ring.BorderBrush = Config.Accent;
    }

    // pfeiltasten: das nächste fenster in der richtung
    static void Step(int dx, int dy)
    {
        if (items.Count == 0) return;
        if (picked == null) { Pick(items[0]); return; }
        var from = Middle(picked.To);
        Item best = null;
        double score = double.MaxValue;
        foreach (var i in items)
        {
            if (i == picked) continue;
            var d = Middle(i.To) - from;
            double along = d.X * dx + d.Y * dy, across = Math.Abs(d.X * dy) + Math.Abs(d.Y * dx);
            if (along <= 1) continue;
            if (along + across * 3 < score) { score = along + across * 3; best = i; }
        }
        if (best != null) Pick(best);
    }

    static Point Middle(Rect r) { return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); }

    // wie ein klick aufs rote kreuz: das programm darf noch nach dem speichern fragen
    static void Shut(Item item)
    {
        PostMessage(item.Window.Handle, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
        if (item.Thumb != IntPtr.Zero) DwmUnregisterThumbnail(item.Thumb);
        foreach (var part in item.Parts) layer.Children.Remove(part);
        items.Remove(item);
        if (picked == item) picked = null;
        // fragt es nach, steht die frage sonst hinter der übersicht
        var check = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        var shown = view;
        check.Tick += delegate
        {
            check.Stop();
            if (view == shown && IsWindow(item.Window.Handle) && IsWindowVisible(item.Window.Handle)) Leave(item);
        };
        check.Start();
    }
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);

    static ImageSource Icon(string path)
    {
        try
        {
            if (path == null) return null;
            using (var i = D.Icon.ExtractAssociatedIcon(path))
                return Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        catch { return null; }
    }

    // bildschirm abfotografiert, stark verkleinert (= weich) und abgedunkelt
    static Brush Backdrop(D.Rectangle b)
    {
        try
        {
            using (var shot = new D.Bitmap(b.Width, b.Height))
            using (var small = new D.Bitmap(Math.Max(1, b.Width / 24), Math.Max(1, b.Height / 24)))
            {
                using (var g = D.Graphics.FromImage(shot)) g.CopyFromScreen(b.Location, D.Point.Empty, b.Size);
                using (var g = D.Graphics.FromImage(small))
                {
                    g.InterpolationMode = D.Drawing2D.InterpolationMode.HighQualityBilinear;
                    g.DrawImage(shot, 0, 0, small.Width, small.Height);
                    using (var dark = new D.SolidBrush(D.Color.FromArgb(125, 8, 10, 18))) g.FillRectangle(dark, 0, 0, small.Width, small.Height);
                }
                var data = small.GetHbitmap();
                try { return new ImageBrush(Imaging.CreateBitmapSourceFromHBitmap(data, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())); }
                finally { DeleteObject(data); }
            }
        }
        catch { return new SolidColorBrush(Color.FromRgb(22, 24, 34)); }
    }
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

    static void Animate(bool into, Action done)
    {
        if (frame != null) CompositionTarget.Rendering -= frame;
        var watch = Stopwatch.StartNew();
        double length = Duration, shown = layer.Opacity;
        frame = delegate
        {
            double t = Math.Min(1, watch.Elapsed.TotalSeconds / length), e = 1 - Math.Pow(1 - t, 3);
            foreach (var i in items)
            {
                Rect a = into ? i.From : i.To, z = into ? i.To : i.From;
                Draw(i, new Rect(a.Left + (z.Left - a.Left) * e, a.Top + (z.Top - a.Top) * e, a.Width + (z.Width - a.Width) * e, a.Height + (z.Height - a.Height) * e));
            }
            layer.Opacity = into ? e : shown * (1 - e);
            if (t < 1) return;
            CompositionTarget.Rendering -= frame;
            frame = null;
            done();
        };
        CompositionTarget.Rendering += frame;
    }

    static void Leave(Item pick)
    {
        if (view == null || leaving) return;
        leaving = true;
        if (pick != null && pick.Thumb != IntPtr.Zero)
        {
            // neu anmelden = ganz nach vorne
            DwmUnregisterThumbnail(pick.Thumb);
            Register(pick);
        }
        Animate(false, delegate
        {
            if (pick != null) Native.SetForegroundWindow(pick.Window.Handle);
            foreach (var i in items) if (i.Thumb != IntPtr.Zero) DwmUnregisterThumbnail(i.Thumb);
            var old = view;
            view = null;
            old.Close();
        });
    }
}
