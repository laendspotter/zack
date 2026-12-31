// screenshot-vorschau wie am mac: schwebt kurz unten rechts. klick öffnet, ziehen nimmt die datei mit, nach rechts wischen wirft sie weg
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public static class Schnappschuss
{
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);

    static readonly DispatcherTimer watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
    static uint seen;
    static Window shown;

    public static void Start()
    {
        seen = GetClipboardSequenceNumber();
        // vorschau-kopien von früher wegräumen
        try
        {
            foreach (var old in Directory.GetFiles(Path.Combine(Path.GetTempPath(), "zack-screenshots"), "*.png"))
                if (File.GetLastWriteTime(old) < DateTime.Now.AddDays(-1)) File.Delete(old);
        }
        catch { } // ordner gibts noch nicht
        watch.Tick += delegate { Look(); };
        watch.Start();
    }

    // nur bildschirmfotos: ein im browser kopiertes bild soll nix aufploppen lassen
    static bool FromCapture()
    {
        var owner = GetClipboardOwner();
        if (owner == IntPtr.Zero) return true; // druck-taste
        int pid;
        GetWindowThreadProcessId(owner, out pid);
        try
        {
            var name = Process.GetProcessById(pid).ProcessName.ToLowerInvariant();
            return name.Contains("snip") || name.Contains("screenclip") || name.Contains("screensketch");
        }
        catch { return false; }
    }

    static void Look()
    {
        uint now = GetClipboardSequenceNumber();
        if (now == seen) return;
        seen = now;
        if (Config.Get("schnappschuss", "an") != "an" || !FromCapture()) return;
        try
        {
            if (!Clipboard.ContainsImage()) return;
            var image = Clipboard.GetImage();
            if (image == null) return;
            // die zwischenablage liefert oft einen leeren alphakanal mit, ohne den umweg wäre das bild unsichtbar
            var solid = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0);
            var folder = Path.Combine(Path.GetTempPath(), "zack-screenshots");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "screenshot " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + ".png");
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(solid));
            using (var to = File.Create(file)) png.Save(to);
            Show(solid, file);
        }
        catch { } // zwischenablage gerade belegt: dann halt keine vorschau
    }

    static Border Button(string name, out TextBlock label)
    {
        label = new TextBlock { Text = name, FontSize = 11, Foreground = Brushes.White, FontFamily = Mac.Ui };
        var b = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(9, 3, 9, 4), Margin = new Thickness(3, 0, 3, 0), Background = new SolidColorBrush(Color.FromArgb(215, 30, 30, 34)), Child = label };
        // ein knopf ist weder klick aufs bild noch ziehen
        b.MouseLeftButtonDown += (o, e) => e.Handled = true;
        return b;
    }

    static void Show(BitmapSource image, string file)
    {
        if (shown != null) shown.Close();
        double size = Config.Get("schnappschuss-groesse", "mittel") == "klein" ? 0.7 : Config.Get("schnappschuss-groesse", "mittel") == "gross" ? 1.4 : 1;
        bool left = Config.Get("schnappschuss-seite", "rechts") == "links";
        int seconds = int.Parse(Config.Get("schnappschuss-dauer", "6"));
        double scale = size * Math.Min(230.0 / image.PixelWidth, 160.0 / image.PixelHeight);
        double width = Math.Max(90, image.PixelWidth * scale), height = Math.Max(60, image.PixelHeight * scale);
        var move = new TranslateTransform(left ? -width - 60 : width + 60, 0);
        var card = new Border
        {
            Width = width + 8, Height = height + 8, Margin = new Thickness(18), CornerRadius = new CornerRadius(12), Padding = new Thickness(4),
            Background = Brushes.White, Cursor = Cursors.Hand, RenderTransform = move,
            Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.5 },
            Child = new Border { CornerRadius = new CornerRadius(8), Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill } },
        };
        // knöpfe auf dem bild, erst beim drüberfahren
        var picture = (Border)card.Child;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), Visibility = Visibility.Collapsed };
        TextBlock copyLabel, keepLabel;
        var copy = Button(Sprache.T("text kopieren"), out copyLabel);
        var keep = Button(Sprache.T("sichern"), out keepLabel);
        buttons.Children.Add(copy);
        buttons.Children.Add(keep);
        picture.Child = buttons;
        card.MouseEnter += delegate { buttons.Visibility = Visibility.Visible; };
        card.MouseLeave += delegate { buttons.Visibility = Visibility.Collapsed; };
        copy.MouseLeftButtonUp += async (o, e) =>
        {
            e.Handled = true;
            copyLabel.Text = "…";
            try
            {
                var text = await Texterkennung.Read(file);
                if (text.Length > 0) Clipboard.SetText(text);
                copyLabel.Text = text.Length > 0 ? Sprache.T("kopiert ✓") : Sprache.T("kein text");
            }
            catch { copyLabel.Text = Sprache.T("ging nicht"); }
        };
        keep.MouseLeftButtonUp += (o, e) =>
        {
            e.Handled = true;
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "zack");
                Directory.CreateDirectory(folder);
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
                keepLabel.Text = Sprache.T("gesichert ✓");
            }
            catch { keepLabel.Text = Sprache.T("ging nicht"); }
        };
        var w = new Window
        {
            Title = "zack screenshot", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, ShowActivated = false, Topmost = true, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = card,
        };
        w.SizeChanged += delegate
        {
            var area = SystemParameters.WorkArea;
            w.Left = left ? area.Left : area.Right - w.ActualWidth;
            w.Top = area.Bottom - w.ActualHeight;
        };
        w.SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(w).Handle;
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);
        };
        var leave = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds == 0 ? 3600 : seconds) };
        Action away = () =>
        {
            leave.Stop();
            Feder.Set(move, TranslateTransform.XProperty, left ? -width - 60 : width + 60);
            var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            close.Tick += delegate { close.Stop(); w.Close(); };
            close.Start();
        };
        leave.Tick += delegate { away(); };
        card.MouseEnter += delegate { leave.Stop(); };
        card.MouseLeave += delegate { leave.Start(); };

        var from = new Point();
        bool down = false;
        card.MouseLeftButtonDown += (o, e) => { from = e.GetPosition(w); down = true; };
        card.MouseMove += (o, e) =>
        {
            if (!down || e.LeftButton != MouseButtonState.Pressed) return;
            var by = e.GetPosition(w) - from;
            if (by.Length < 12) return;
            down = false;
            if ((left ? by.X < 0 : by.X > 0) && Math.Abs(by.X) > Math.Abs(by.Y) * 1.5) { away(); return; }
            leave.Stop();
            var data = new DataObject(DataFormats.FileDrop, new[] { file });
            if (DragDrop.DoDragDrop(card, data, DragDropEffects.Copy) != DragDropEffects.None) away();
            else leave.Start();
        };
        card.MouseLeftButtonUp += delegate
        {
            if (!down) return;
            down = false;
            try { Process.Start(file); }
            catch { }
            away();
        };
        w.Closed += delegate { leave.Stop(); if (shown == w) shown = null; };
        shown = w;
        w.Show();
        Feder.Set(move, TranslateTransform.XProperty, 0);
        leave.Start();
    }
}
