// "über diesen pc" wie beim mac: rechner gezeichnet, darunter die eckdaten
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Microsoft.Win32;

public static class UeberPc
{
    static Window open;

    [StructLayout(LayoutKind.Sequential)]
    struct MEMORY { public int Length, Load; public long Total, Free, TotalPage, FreePage, TotalVirtual, FreeVirtual, Extended; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);

    static string Read(string key, string name)
    {
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(key)) return ((k == null ? null : k.GetValue(name)) as string ?? "").Trim();
        }
        catch { return ""; }
    }

    // die grafikkarte steht in der registry unter der ersten nummer, die eine beschreibung hat
    static string Graphics()
    {
        const string root = @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\";
        for (int i = 0; i < 8; i++)
        {
            var name = Read(root + i.ToString("0000"), "DriverDesc");
            if (name.Length > 0 && !name.Contains("Basic")) return name;
        }
        return "";
    }

    public static void Show()
    {
        if (open != null) { open.Activate(); return; }
        var all = new StackPanel { Margin = new Thickness(28, 14, 28, 24) };

        // bildschirm auf fuß, im bildschirm ein farbverlauf in der akzentfarbe
        var screen = new Border
        {
            Width = 180, Height = 112, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(5), BorderBrush = new SolidColorBrush(Color.FromRgb(12, 12, 16)),
            Background = new LinearGradientBrush(Config.Accent.Color, Color.FromRgb(22, 18, 54), 55),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.45 },
        };
        var metal = new LinearGradientBrush(Color.FromRgb(215, 218, 226), Color.FromRgb(130, 134, 146), 90);
        all.Children.Add(screen);
        all.Children.Add(new Rectangle { Width = 26, Height = 20, Fill = metal, HorizontalAlignment = HorizontalAlignment.Center });
        all.Children.Add(new Rectangle { Width = 78, Height = 6, RadiusX = 3, RadiusY = 3, Fill = metal, HorizontalAlignment = HorizontalAlignment.Center });

        all.Children.Add(Line(Environment.MachineName, 22, 1, true, 14));
        var system = Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
        all.Children.Add(Line("Windows 11 " + system, 12, 0.55, false, 0));

        var table = new Grid { Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var m = new MEMORY { Length = Marshal.SizeOf(typeof(MEMORY)) };
        GlobalMemoryStatusEx(ref m);
        Row(table, Sprache.T("prozessor"), Read(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"));
        Row(table, Sprache.T("grafik"), Graphics());
        Row(table, Sprache.T("arbeitsspeicher"), Math.Round(m.Total / 1073741824.0) + " GB");
        try
        {
            var c = new DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
            Row(table, Sprache.T("speicher"), (c.AvailableFreeSpace >> 30) + " GB " + Sprache.T("frei") + " / " + (c.TotalSize >> 30) + " GB");
        }
        catch { }
        all.Children.Add(table);

        var more = new Border
        {
            CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(0, 18, 0, 0), HorizontalAlignment = HorizontalAlignment.Center,
            Background = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), Cursor = Cursors.Hand, Child = Line(Sprache.T("weitere infos …"), 12, 0.95, false, 0),
        };
        more.MouseLeftButtonDown += (o, e) => e.Handled = true;
        more.MouseLeftButtonUp += delegate
        {
            try { Process.Start("ms-settings:about"); }
            catch { }
        };
        all.Children.Add(more);

        var outer = new DockPanel();
        var w = new Window
        {
            Title = "zack über", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Width = 360, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, FontFamily = Mac.Ui,
        };
        var light = SettingsWindow.Light(w.Close);
        light.HorizontalAlignment = HorizontalAlignment.Left;
        light.Margin = new Thickness(14, 12, 0, 0);
        DockPanel.SetDock(light, global::System.Windows.Controls.Dock.Top);
        outer.Children.Add(light);
        outer.Children.Add(all);
        var frame = new Border
        {
            CornerRadius = new CornerRadius(20), Margin = new Thickness(18), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 160, 160, 170)),
            Background = new SolidColorBrush(Color.FromRgb(32, 32, 38)), Child = outer,
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 8, Direction = 270, Opacity = 0.45 },
        };
        frame.MouseLeftButtonDown += (o, e) => w.DragMove();
        w.Content = frame;
        w.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.Closed += delegate { open = null; };
        open = w;
        w.Show();
        w.Activate();
        Feder.FadeIn(frame);
    }

    static TextBlock Line(string text, double size, double alpha, bool bold, double top)
    {
        return new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), 255, 255, 255)), Margin = new Thickness(0, top, 0, 0),
        };
    }

    static void Row(Grid table, string name, string value)
    {
        if (value.Length == 0) return;
        int at = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var left = Line(name, 12, 0.95, true, 3);
        left.HorizontalAlignment = HorizontalAlignment.Right;
        var right = Line(value, 12, 0.6, false, 3);
        right.HorizontalAlignment = HorizontalAlignment.Left;
        right.Margin = new Thickness(10, 3, 0, 0);
        right.MaxWidth = 185;
        right.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(left, at);
        Grid.SetRow(right, at);
        Grid.SetColumn(right, 1);
        table.Children.Add(left);
        table.Children.Add(right);
    }
}
