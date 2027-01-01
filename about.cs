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
    public const string Signature = "a laendware thing or smth";
    public static string VersionLabel
    {
        get
        {
            var version = typeof(UeberPc).Assembly.GetName().Version;
            return "zack " + version.ToString(version.Revision == 0 ? 3 : 4);
        }
    }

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

    static bool Useful(string value)
    {
        switch ((value ?? "").Trim().ToLowerInvariant())
        {
            case "": case "none": case "unknown": case "default string": case "system product name":
            case "system serial number": case "to be filled by o.e.m.": case "0": case "not applicable":
            case "o.e.m.": case "base board product name": case "00000000": return false;
            default: return true;
        }
    }

    // Nur auf ausdrücklichen Klick auslesen. Keine Speicherung.
    static string Serial()
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator"));
            dynamic service = locator.ConnectServer(".", @"root\cimv2");
            foreach (dynamic bios in service.ExecQuery("SELECT SerialNumber FROM Win32_BIOS"))
            {
                string number = Convert.ToString(bios.SerialNumber).Trim();
                if (Useful(number)) return number;
            }
        }
        catch { }
        return "";
    }

    static TextBlock SerialRow(Grid table)
    {
        var label = Row(table, Sprache.En ? "Serial number" : "Seriennummer", "•••• •••• ••••");
        label.Cursor = Cursors.Hand;
        label.Foreground = Brushes.White;
        label.ToolTip = Sprache.En ? "Click to reveal or hide" : "Zum Anzeigen oder Verbergen klicken";
        bool busy = false;
        label.MouseLeftButtonDown += (o, e) => e.Handled = true;
        label.MouseLeftButtonUp += async (o, e) =>
        {
            e.Handled = true;
            if (busy) return;
            if (label.Text != "•••• •••• ••••") { label.Text = "•••• •••• ••••"; return; }
            busy = true;
            label.Text = "…";
            var number = await System.Threading.Tasks.Task.Run(() => Serial());
            if (label.IsVisible && Window.GetWindow(label) == open && open != null && open.IsActive)
                label.Text = number.Length > 0 ? number : (Sprache.En ? "Not available" : "Nicht verfügbar");
            else label.Text = "•••• •••• ••••";
            busy = false;
        };
        return label;
    }

    static Brush Wallpaper()
    {
        var art = new DrawingGroup();
        using (var dc = art.Open())
        {
            dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(8,12,43), Config.Accent.Color, 34), null, new Rect(0,0,180,112));
            for (int i = 0; i < 5; i++)
            {
                var curve = new StreamGeometry();
                using (var c = curve.Open())
                {
                    double y = 8 + i * 18;
                    c.BeginFigure(new Point(0,y), true,true);
                    c.BezierTo(new Point(68, y+80),new Point(127,y-48),new Point(180,y+5),true,true);
                    c.LineTo(new Point(180,112),true,false);
                    c.LineTo(new Point(0,112),true,false);
                }
                var b = new LinearGradientBrush(Color.FromRgb(12,9,47), Config.Accent.Color, 30);
                b.GradientStops.Add(new GradientStop(Color.FromRgb(128,97,253),.44));
                b.GradientStops.Add(new GradientStop(Color.FromRgb(165,218,255),.76));
                dc.DrawGeometry(b,new Pen(new SolidColorBrush(Color.FromArgb(110,235,239,255)),.65),curve);
            }
        }
        art.Freeze();
        return new DrawingBrush(art);
    }

    static Window Build()
    {
        var all = new StackPanel { Margin = new Thickness(24, 6, 24, 21) };
        // bildschirm auf fuß, im bildschirm ein farbverlauf in der akzentfarbe
        var screen = new Border
        {
            Width = 180, Height = 112, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(5), BorderBrush = new SolidColorBrush(Color.FromRgb(12, 12, 16)),
            Background = Wallpaper(),
            Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Direction = 270, Opacity = 0.45 },
        };
        var metal = new LinearGradientBrush(Color.FromRgb(215, 218, 226), Color.FromRgb(130, 134, 146), 90);
        all.Children.Add(screen);
        all.Children.Add(new Rectangle { Width = 26, Height = 20, Fill = metal, HorizontalAlignment = HorizontalAlignment.Center });
        all.Children.Add(new Rectangle { Width = 78, Height = 6, RadiusX = 3, RadiusY = 3, Fill = metal, HorizontalAlignment = HorizontalAlignment.Center });

        all.Children.Add(Line(Environment.MachineName, 22, 1, true, 14));
        var system = Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
        int build;
        int.TryParse(Read(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion","CurrentBuildNumber"),out build);
        string windows = build >= 22000 ? "Windows 11" : build >= 10240 ? "Windows 10" : "Windows";
        all.Children.Add(Line(windows + " " + system, 13, 0.7, false, 2));

        var table = new Grid { Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var m = new MEMORY { Length = Marshal.SizeOf(typeof(MEMORY)) };
        const string bios = @"HARDWARE\DESCRIPTION\System\BIOS";
        string model = Read(bios, "SystemProductName"), board = Read(bios,"BaseBoardProduct");
        if (Useful(model)) Row(table, Sprache.En ? "Model" : "Modell", model);
        else if (Useful(board)) Row(table, Sprache.En ? "Motherboard" : "Mainboard", board);
        Row(table, Sprache.En ? "Processor" : "Prozessor", Read(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"));
        try
        {
            var names = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var key = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DEVICEMAP\VIDEO"))
            {
                if (key != null) foreach (string value in key.GetValueNames())
                {
                    var path = key.GetValue(value) as string;
                    const string prefix = @"\Registry\Machine\";
                    if (path == null || !path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
                    var name = Read(path.Substring(prefix.Length),"DriverDesc");
                    if (Useful(name) && names.Add(name)) Row(table, Sprache.En ? "Graphics" : "Grafik", name);
                }
            }
        }
        catch { }
        if (GlobalMemoryStatusEx(ref m)) Row(table, Sprache.En ? "Memory" : "Arbeitsspeicher", Math.Round(m.Total / 1073741824.0) + " GB");
        var disks = Row(table, Sprache.En ? "Installed storage" : "Gesamtkapazität", "…");
        var volumes = Row(table, Sprache.En ? "Local volumes" : "Laufwerke", "…");
        disks.ToolTip = Sprache.En ? "All disks, including hidden partitions" : "Alle Datenträger inklusive versteckter Partitionen";
        volumes.Cursor = Cursors.Help;
        ToolTipService.SetInitialShowDelay(volumes, 150);
        var serial = SerialRow(table);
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
        all.Children.Add(new Border { Height = 1, Margin = new Thickness(8,18,8,0), Background = new SolidColorBrush(Color.FromArgb(30,255,255,255)) });
        all.Children.Add(Line(VersionLabel, 14, 1, true, 13));
        all.Children.Add(Line(Signature, 12, 0.68, false, 2));

        var outer = new DockPanel();
        var w = new Window
        {
            Title = Sprache.T("Über diesen PC"), WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false, Width = 430, SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen, FontFamily = Mac.Ui,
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
        w.Loaded += async delegate { await StorageSnapshot.Display(disks, volumes); };
        w.Closed += delegate { open = null; };
        w.Deactivated += delegate { serial.Text = "•••• •••• ••••"; };
        return w;
    }

    public static void Show()
    {
        if (open != null) { open.Activate(); return; }
        var w = open = Build();
        w.Show();
        w.Activate();
        Feder.FadeIn((FrameworkElement)w.Content);
    }

    static TextBlock Line(string text, double size, double alpha, bool bold, double top)
    {
        return new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), 255, 255, 255)), Margin = new Thickness(0, top, 0, 0),
        };
    }

    static TextBlock Row(Grid table, string name, string value)
    {
        if (value.Length == 0) return null;
        int at = table.RowDefinitions.Count;
        table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var left = Line(name, 12, 0.95, true, 3);
        left.HorizontalAlignment = HorizontalAlignment.Right;
        var right = Line(value, 12, 0.6, false, 3);
        right.HorizontalAlignment = HorizontalAlignment.Left;
        right.Margin = new Thickness(10, 3, 0, 0);
        right.MaxWidth = 225;
        right.TextWrapping = TextWrapping.Wrap;
        right.TextTrimming = TextTrimming.CharacterEllipsis;
        Grid.SetRow(left, at);
        Grid.SetRow(right, at);
        Grid.SetColumn(right, 1);
        table.Children.Add(left);
        table.Children.Add(right);
        return right;
    }
}

// Datenträger und eingehängte Dateisysteme sind zwei getrennte Summen.
internal sealed class StorageSnapshot
{
    internal sealed class Volume
    {
        public string Name;
        public long Size, Free;
    }
    public readonly System.Collections.Generic.List<Volume> Volumes = new System.Collections.Generic.List<Volume>();
    public long Size, Free;
    public string Summary { get { return Size == 0 ? "—" : Format(Free) + (Sprache.En ? " free / " : " frei / ") + Format(Size); } }
    public static string Format(long bytes)
    {
        var culture = System.Globalization.CultureInfo.GetCultureInfo(Sprache.En ? "en-US" : "de-DE");
        if (bytes >= 1000000000000L) return (bytes / 1e12).ToString("0.00",culture) + " TB";
        if (bytes >= 1000000000L) return (bytes / 1e9).ToString("0.#",culture) + " GB";
        return (bytes / 1e6).ToString("0.#",culture) + " MB";
    }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindFirstVolume(System.Text.StringBuilder id,int length);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool FindNextVolume(IntPtr h,System.Text.StringBuilder id,int length);
    [DllImport("kernel32.dll")] static extern bool FindVolumeClose(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool GetVolumePathNamesForVolumeName(string id,[Out] char[] paths,int size,out int count);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern uint GetDriveType(string path);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern bool GetDiskFreeSpaceEx(string path,out long available,out long total,out long free);

    internal static StorageSnapshot Read()
    {
        var result = new StorageSnapshot();
        var id = new System.Text.StringBuilder(512);
        var h = FindFirstVolume(id,id.Capacity);
        if (h == new IntPtr(-1)) return result;
        try
        {
            do
            {
                string guid = id.ToString();
                int count;
                var paths = new char[1024];
                if (!GetVolumePathNamesForVolumeName(guid,paths,paths.Length,out count))
                {
                    if (count <= paths.Length || count > 1048576) continue;
                    paths = new char[count];
                    if (!GetVolumePathNamesForVolumeName(guid,paths,paths.Length,out count)) continue;
                }
                string root = null;
                foreach (string path in new string(paths).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries))
                    if (root == null || root.Length > path.Length) root = path;
                if (root == null) continue;
                uint kind = GetDriveType(guid);
                if (kind != 2 && kind != 3 && kind != 6) continue;
                long free, size, unused;
                if (!GetDiskFreeSpaceEx(guid,out free,out size,out unused) || size <= 0) continue;
                result.Volumes.Add(new Volume { Name = root.TrimEnd('\\'), Free = free, Size = size });
                result.Size += size;
                result.Free += free;
            } while (FindNextVolume(h,id,id.Capacity));
        }
        finally { FindVolumeClose(h); }
        result.Volumes.Sort((x,y) => StringComparer.OrdinalIgnoreCase.Compare(x.Name,y.Name));
        return result;
    }

    // Beide Widgets teilen die Messung. Wechselmedien blockieren den UI-Thread nicht.
    static System.Threading.Tasks.Task<StorageSnapshot> pending;
    static readonly Stopwatch age = new Stopwatch();
    public static System.Threading.Tasks.Task<StorageSnapshot> Get(bool fresh = false)
    {
        lock (age)
        {
            if (pending == null || (pending.IsCompleted && (fresh || age.Elapsed.TotalSeconds >= 30)))
            {
                age.Restart();
                pending = System.Threading.Tasks.Task.Run(() => Read());
            }
            return pending;
        }
    }

    static long DiskBytes()
    {
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator"));
            dynamic service = locator.ConnectServer(".", @"root\Microsoft\Windows\Storage");
            long bytes = 0;
            foreach (dynamic disk in service.ExecQuery("SELECT Size FROM MSFT_Disk"))
                bytes += Convert.ToInt64(disk.Size);
            return bytes;
        }
        catch { return 0; }
    }

    internal static async System.Threading.Tasks.Task Display(TextBlock disks,TextBlock volumes)
    {
        var total = System.Threading.Tasks.Task.Run(() => DiskBytes());
        try
        {
            var s = await Get(true);
            volumes.Text = s.Summary;
            var lines = s.Volumes.ConvertAll(v => v.Name + "   " + Format(v.Free) + (Sprache.En ? " free / " : " frei / ") + Format(v.Size));
            if (lines.Count > 0) volumes.ToolTip = string.Join("\n", lines);
        }
        catch { volumes.Text = "—"; }
        long bytes = await total;
        disks.Text = bytes > 0 ? Format(bytes) : "—";
    }
}
