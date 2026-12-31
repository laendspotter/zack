// downloads-stapel wie im mac-dock: klick fächert die neuesten dateien nach oben auf
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public static class Stapel
{
    static Window open;
    static DateTime closed;


    static double Arc { get { return Config.Get("stapel-bogen", "an") == "an" ? 64.8 / Math.Pow(Math.Max(6, int.Parse(Config.Get("stapel-anzahl", "6"))), 2) : 0; } }

    public static void Toggle()
    {
        if (open != null) { open.Close(); return; }
        // der klick aufs dock hat den stapel grad erst geschlossen: nicht gleich wieder auf
        if ((DateTime.Now - closed).TotalMilliseconds < 300) return;
        List<FileInfo> files;
        try
        {
            files = new DirectoryInfo(Ordner.Downloads).GetFiles()
                .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0 && f.Extension != ".crdownload" && f.Extension != ".tmp" && f.Extension != ".part")
                .OrderByDescending(f => f.LastWriteTime).Take(int.Parse(Config.Get("stapel-anzahl", "6"))).ToList();
        }
        catch { files = new List<FileInfo>(); }

        var list = new StackPanel { Margin = new Thickness(20) };
        var w = new Window
        {
            Title = "zack stapel", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, Content = list, FontFamily = Mac.Ui,
        };
        var rows = new List<FrameworkElement>();
        // oben "ordner öffnen", darunter alt nach neu: das neueste liegt am dock
        rows.Add(Row(Sprache.T("ordner öffnen"), null, () => Run("explorer.exe", "\"" + Ordner.Downloads + "\"")));
        foreach (var file in Enumerable.Reverse(files))
        {
            var path = file.FullName;
            rows.Add(Row(file.Name, path, () => Run(path, "")));
        }
        for (int i = 0; i < rows.Count; i++)
        {
            // leichter bogen nach rechts, wie der fächer am mac
            double up = rows.Count - 1 - i;
            rows[i].Margin = new Thickness(0, 0, (rows.Count - 1) * (rows.Count - 1) * Arc - up * up * Arc, 6);
            list.Children.Add(rows[i]);
        }
        var mouse = WF.Cursor.Position;
        w.SizeChanged += delegate
        {
            var source = PresentationSource.FromVisual(w);
            double scale = source == null ? 1 : source.CompositionTarget.TransformFromDevice.M11;
            w.Left = mouse.X * scale - w.ActualWidth + 40 + (rows.Count - 1) * (rows.Count - 1) * Arc;
            w.Top = SystemParameters.WorkArea.Bottom - w.ActualHeight - 62; // platz für das dock-schildchen
        };
        w.Deactivated += delegate { if (open == w) w.Close(); };
        w.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Closing += delegate { open = null; closed = DateTime.Now; };
        open = w;
        w.Show();
        w.Activate();
        // von unten nach oben nacheinander reinfedern
        for (int i = rows.Count - 1; i >= 0; i--)
        {
            var row = rows[i];
            var move = new TranslateTransform(0, 30);
            row.RenderTransform = move;
            row.Opacity = 0;
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds((rows.Count - 1 - i) * 28 + 1) };
            wait.Tick += delegate
            {
                wait.Stop();
                Feder.Set(row, UIElement.OpacityProperty, 1);
                Feder.Set(move, TranslateTransform.YProperty, 0);
            };
            wait.Start();
        }
    }

    // bei bildern das bild selber statt des dateisymbols
    static ImageSource Picture(string path)
    {
        var kind = Path.GetExtension(path).ToLowerInvariant();
        if (kind != ".png" && kind != ".jpg" && kind != ".jpeg") return null;
        try
        {
            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 96;
            image.UriSource = new Uri(path);
            image.EndInit();
            return image;
        }
        catch { return null; }
    }

    static void Run(string what, string args)
    {
        if (open != null) open.Close();
        try { Process.Start(what, args); }
        catch { }
    }

    static FrameworkElement Row(string name, string path, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        var label = new Border
        {
            CornerRadius = new CornerRadius(11), Padding = new Thickness(11, 3, 11, 4), VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(225, 34, 34, 40)),
            Child = new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 12.5, MaxWidth = 250, TextTrimming = TextTrimming.CharacterEllipsis },
        };
        row.Children.Add(label);
        var icon = new Image { Width = 46, Height = 46, Margin = new Thickness(10, 0, 0, 0), Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 3, Direction = 270, Opacity = 0.45 } };
        row.Children.Add(icon);
        if (path == null) icon.Source = Icons.Named("downloads");
        else icon.Dispatcher.BeginInvoke(DispatcherPriority.Background, (Action)delegate { icon.Source = Picture(path) ?? Zack.ShellIcon(path, 128); });
        row.MouseEnter += delegate { label.Background = Config.Accent; };
        row.MouseLeave += delegate { label.Background = new SolidColorBrush(Color.FromArgb(225, 34, 34, 40)); };
        row.MouseLeftButtonUp += delegate { click(); };
        return row;
    }
}
