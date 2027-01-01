// mac-skin: menüleiste, dock, wallpaper. alles auf dem hauptmonitor und alles wieder rückgängig.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using D = System.Drawing;
using WF = System.Windows.Forms;
using Path = System.IO.Path;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] public struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint msg;
        public uint edge;
        public RECT rc;
        public IntPtr lParam;
    }
    public delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint msg, ref APPBARDATA d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
    // async: die fenster gehören anderen programmen. hängt eins (z. b. der explorer mit der taskleiste), friert zack sonst mit ein
    [DllImport("user32.dll", EntryPoint = "ShowWindowAsync")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int val, int size);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder name, ref int size);

    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int cy, uint flags);

    public static void Place(IntPtr h, int x, int y, int w, int height)
    {
        ShowWindow(h, 9);
        SetWindowPos(h, IntPtr.Zero, x, y, w, height, 4);
        SetForegroundWindow(h);
    }

    public static string ExeOf(IntPtr window)
    {
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        var p = OpenProcess(0x1000, false, pid);
        if (p == IntPtr.Zero) return null;
        var s = new StringBuilder(1024);
        int size = s.Capacity;
        bool ok = QueryFullProcessImageName(p, 0, s, ref size);
        CloseHandle(p);
        return ok ? s.ToString() : null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr p, ref uint len, StringBuilder id);

    // app-id von store-apps (null bei normalen programmen)
    public static string AppIdOf(IntPtr window)
    {
        uint pid;
        GetWindowThreadProcessId(window, out pid);
        var p = OpenProcess(0x1000, false, pid);
        if (p == IntPtr.Zero) return null;
        uint len = 512;
        var s = new StringBuilder(512);
        bool ok = GetApplicationUserModelId(p, ref len, s) == 0;
        CloseHandle(p);
        return ok ? s.ToString() : null;
    }

    public static string TitleOf(IntPtr h)
    {
        var s = new StringBuilder(256);
        GetWindowText(h, s, 256);
        return s.ToString();
    }
}

[ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string file);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor);
    [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
    uint GetMonitorDevicePathCount();
    Native.RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor);
}

public partial class Skin
{
    public const double BarH = 28;
    public static double DockReserve { get { return Config.DockSize + 26; } }
    static readonly string Dir = AppDomain.CurrentDomain.BaseDirectory;
    static readonly string StateFile = Path.Combine(Dir, "skin-state.txt");
    static readonly string WallFile = Path.Combine(Dir, "wallpaper.png");

    readonly List<MenuBar> bars = new List<MenuBar>();
    Dock dock;
    readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    DateTime peekUntil = DateTime.MinValue;
    public bool Active { get { return dock != null; } }
    public Action Search;                 // öffnet den launcher
    public Func<WF.ContextMenuStrip> Menu;
    public Action Launchpad, Center;      // launchpad und kontrollzentrum

    public Skin()
    {
        tick.Tick += delegate { Tick(); };
    }

    public void On()
    {
        if (Active) return;
        Restore(); // falls zack letztes mal abgestürzt ist: erst original herstellen
        SaveState();
        var wall = Wallpaper();
        SetWallpapers(WallFile);
        TaskbarAutoHide(1);
        ShowTaskbar(false);
        foreach (var screen in WF.Screen.AllScreens) bars.Add(new MenuBar(this, wall, screen));
        dock = new Dock(this, wall);
        foreach (var b in bars) b.Show();
        dock.Show();
        StartLive();
        tick.Start();
        StartWatching();
    }

    public void Off()
    {
        if (!Active) return;
        tick.Stop();
        StopWatching();
        StopLive();
        foreach (var b in bars) b.Close();
        bars.Clear();
        dock.Close();
        dock = null;
        Restore();
    }

    // bildschirm an-/abgesteckt, auflösung geändert oder explorer neu gestartet: alles neu aufbauen
    public void Rebuild()
    {
        if (!Active) return;
        Off();
        On();
    }

    // räumt auch auf, wenn On() mittendrin gescheitert ist
    public void Abort()
    {
        tick.Stop();
        StopWatching();
        StopLive();
        foreach (var b in bars) b.Close();
        bars.Clear();
        if (dock != null) dock.Close();
        dock = null;
        Restore();
    }

    public void PeekTaskbar()
    {
        peekUntil = DateTime.Now.AddSeconds(8);
        ShowTaskbar(true);
    }

    void Tick()
    {
        if (DateTime.Now > peekUntil) ShowTaskbar(false); // explorer holt sie manchmal zurück
        foreach (var b in bars) b.Refresh();
        if (dock.Shown) dock.Refresh();
    }

    // ---------- windows umstellen und zurück ----------

    static void ShowTaskbar(bool show)
    {
        Toggle(Native.FindWindow("Shell_TrayWnd", null), show);
        // jeder weitere bildschirm hat seine eigene leiste
        var h = IntPtr.Zero;
        while ((h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) Toggle(h, show);
    }

    static void Toggle(IntPtr h, bool show)
    {
        if (h != IntPtr.Zero && Native.IsWindowVisible(h) != show) Native.ShowWindow(h, show ? 8 : 0);
    }

    static int TaskbarState()
    {
        var d = new Native.APPBARDATA();
        d.cbSize = Marshal.SizeOf(d);
        return (int)Native.SHAppBarMessage(4, ref d);
    }

    static void TaskbarAutoHide(int state)
    {
        var d = new Native.APPBARDATA();
        d.cbSize = Marshal.SizeOf(d);
        d.hWnd = Native.FindWindow("Shell_TrayWnd", null);
        d.lParam = (IntPtr)state;
        Native.SHAppBarMessage(10, ref d);
    }

    static IDesktopWallpaper Desktop()
    {
        return (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")));
    }

    // angeschlossene bildschirme (abgesteckte stehen auch in der liste)
    static List<string> Monitors(IDesktopWallpaper d)
    {
        var list = new List<string>();
        for (uint i = 0; i < d.GetMonitorDevicePathCount(); i++)
        {
            string id = d.GetMonitorDevicePathAt(i);
            try { d.GetMonitorRECT(id); list.Add(id); }
            catch { }
        }
        return list;
    }

    // zeile 1: taskleisten-einstellung, danach immer paare aus bildschirm und altem bild
    static void SaveState()
    {
        var d = Desktop();
        var lines = new List<string> { TaskbarState().ToString() };
        foreach (var id in Monitors(d)) { lines.Add(id); lines.Add(Original(d.GetWallpaper(id))); }
        File.WriteAllLines(StateFile, lines.ToArray());
    }

    static readonly string OriginalFile = Path.Combine(Dir, "wallpaper-original.txt");

    // liegt grad noch unser eigenes bild da (restore ging schief), darf das nicht als "original" gemerkt werden:
    // die kopie wird beim nächsten mal gelöscht und das echte bild wäre für immer weg
    static string Original(string current)
    {
        bool ours = current.StartsWith(Path.Combine(Dir, "wallpaper"), StringComparison.OrdinalIgnoreCase);
        try
        {
            if (!ours)
            {
                if (current.Length > 0) File.WriteAllText(OriginalFile, current);
                return current;
            }
            var last = File.Exists(OriginalFile) ? File.ReadAllText(OriginalFile).Trim() : "";
            if (File.Exists(last)) return last;
        }
        catch { if (!ours) return current; }
        // nix gemerkt: dann das standardbild von windows statt einem, das es bald nicht mehr gibt
        return Environment.ExpandEnvironmentVariables(@"%WINDIR%\Web\Wallpaper\Windows\img0.jpg");
    }

    static void SetWallpapers(string file)
    {
        foreach (var old in Directory.GetFiles(Dir, "wallpaper-*.png"))
            try { File.Delete(old); }
            catch { } // wird gerade noch angezeigt
        // neuer dateiname, sonst nimmt windows das alte bild aus dem cache
        var copy = Path.Combine(Dir, "wallpaper-" + DateTime.Now.Ticks + ".png");
        File.Copy(file, copy, true);
        // null = alle bildschirme auf einmal. einzeln gesetzt blieb der zweite grau
        Desktop().SetWallpaper(null, copy);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int action, int param, string value, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    static bool hidOverlay;

    // nvidias leeres desktop-overlay malt ohne taskleiste seinen namen unten links hin.
    // nur verstecken, solange es durchklickbar ist (also nicht grad offen und in benutzung)
    public static void OverlayLabel(bool hide)
    {
        var h = FindWindow("CEF-OSC-WIDGET", "NVIDIA GeForce Overlay DT");
        if (h == IntPtr.Zero) return;
        if (!hide) { if (hidOverlay) ShowWindow(h, 8); hidOverlay = false; }
        else if ((GetWindowLong(h, -20) & 0x20) != 0) { ShowWindow(h, 0); hidOverlay = true; }
    }

    public static void Restore()
    {
        ShowTaskbar(true);
        OverlayLabel(false);
        if (!File.Exists(StateFile)) return;
        var s = File.ReadAllLines(StateFile);
        int state;
        if (s.Length > 0 && int.TryParse(s[0], out state)) TaskbarAutoHide(state);
        var old = new List<string>();
        for (int i = 2; i < s.Length; i += 2) old.Add(s[i]);
        if (old.Count > 0 && old.All(o => o.Length == 0)) SystemParametersInfo(20, 0, "", 3);
        else if (old.Count > 0 && old.Distinct().Count() == 1 && File.Exists(old[0])) Desktop().SetWallpaper(null, old[0]);
        else
            for (int i = 1; i + 1 < s.Length; i += 2)
                try { if (File.Exists(s[i + 1])) Desktop().SetWallpaper(s[i], s[i + 1]); }
                catch { } // bildschirm inzwischen abgesteckt
        File.Delete(StateFile);
    }

    // ---------- eigenes wallpaper ----------

    // selbst gemalt: nachthimmel mit weichen farbwellen
    public static BitmapSource Wallpaper(bool write = true)
    {
        var screen = WF.Screen.PrimaryScreen.Bounds;
        int w = screen.Width, h = screen.Height;
        var key = Scene.Choice;
        if (key != "wellen")
        {
            var still = new Scene(key, w, h).Still();
            if (write) Save(still);
            return still;
        }
        var bmp = Waves(w, h);
        if (write) Save(bmp);
        return bmp;
    }

    // kleines bild für die einstellungen
    public static BitmapSource Preview(string key)
    {
        return key == "wellen" ? Waves(320, 180) : new Scene(key, 320, 180).Still();
    }

    static void Save(BitmapSource bmp)
    {
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bmp));
        using (var f = File.Create(WallFile)) png.Save(f);
    }

    readonly Dictionary<string, LiveWall> live = new Dictionary<string, LiveWall>();

    void StartLive()
    {
        var key = Scene.Choice;
        if (!Scene.Animated(key)) return;
        foreach (var screen in WF.Screen.AllScreens)
        {
            // klappt das nicht, liegt das standbild ja schon drunter
            try
            {
                var wall = LiveWall.Show(key, screen);
                if (wall != null) live[screen.DeviceName] = wall;
            }
            catch (Exception ex) { Debug.WriteLine(ex); }
        }
    }

    void StopLive()
    {
        foreach (var wall in live.Values) wall.Close();
        live.Clear();
    }

    static BitmapSource Waves(int w, int h)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            var full = new Rect(0, 0, w, h);
            var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.3, 1) };
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(9, 20, 66), 0));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(30, 72, 160), 0.45));
            sky.GradientStops.Add(new GradientStop(Color.FromRgb(120, 160, 228), 1));
            dc.DrawRectangle(sky, null, full);
            var glow = new RadialGradientBrush(Color.FromArgb(150, 255, 170, 120), Color.FromArgb(0, 255, 170, 120));
            dc.DrawEllipse(glow, null, new Point(w * 0.78, h * 0.40), w * 0.45, h * 0.45);
            Wave(dc, w, h, 0.50, 0.30, Color.FromRgb(98, 56, 190), Color.FromRgb(214, 78, 160));
            Wave(dc, w, h, 0.64, -0.26, Color.FromRgb(230, 72, 128), Color.FromRgb(255, 138, 80));
            Wave(dc, w, h, 0.76, 0.22, Color.FromRgb(255, 130, 72), Color.FromRgb(255, 200, 96));
            Wave(dc, w, h, 0.88, -0.18, Color.FromRgb(20, 58, 150), Color.FromRgb(74, 36, 130));
        }
        var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }

    static void Wave(DrawingContext dc, int w, int h, double y, double bend, Color a, Color b)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(0, h * y), true, true);
            c.BezierTo(new Point(w * 0.3, h * (y - bend)), new Point(w * 0.65, h * (y + bend)), new Point(w, h * (y - bend / 2)), true, true);
            c.LineTo(new Point(w, h), true, false);
            c.LineTo(new Point(0, h), true, false);
        }
        // breiter weicher schatten und nur ein hauch kante, wie gefaltetes glas
        for (int i = 16; i >= 1; i--)
        {
            dc.PushTransform(new TranslateTransform(0, -i * 5));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(3, 8, 8, 40)), null, g);
            dc.Pop();
        }
        dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(225, a.R, a.G, a.B), Color.FromArgb(225, b.R, b.G, b.B), 12), new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1), g);
        // licht, das oben in die welle fällt
        var shine = new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        dc.DrawGeometry(shine, null, g);
    }

    // glas = unscharfer ausschnitt vom wallpaper (dahinter ist ja nichts anderes, der platz ist reserviert)
    public static Brush Glass(BitmapSource wall, Rect part, double blur = 60)
    {
        var img = new Image { Source = wall, Width = wall.PixelWidth, Height = wall.PixelHeight, Effect = new BlurEffect { Radius = blur } };
        img.Measure(new Size(img.Width, img.Height));
        img.Arrange(new Rect(0, 0, img.Width, img.Height));
        var bmp = new RenderTargetBitmap(wall.PixelWidth, wall.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        var under = new Image { Source = wall, Width = wall.PixelWidth, Height = wall.PixelHeight };
        under.Measure(new Size(under.Width, under.Height));
        under.Arrange(new Rect(0, 0, under.Width, under.Height));
        bmp.Render(under);
        bmp.Render(img);
        bmp.Freeze();
        return new ImageBrush(bmp) { Viewbox = part, ViewboxUnits = BrushMappingMode.Absolute };
    }

    public static bool Light()
    {
        return false; // zack ist immer dunkel, egal was windows eingestellt hat
    }

    public static double Scale()
    {
        return WF.Screen.PrimaryScreen.Bounds.Width / SystemParameters.PrimaryScreenWidth;
    }
}

// gemeinsame basis: fenster ohne fokus, optional mit reserviertem platz am rand
public partial class SkinWindow : Window
{
    uint edge;
    double reserve;
    bool registered;
    public readonly WF.Screen Screen;

    protected SkinWindow(uint edge, double reserve, WF.Screen screen = null)
    {
        Screen = screen ?? WF.Screen.PrimaryScreen;
        this.edge = edge;
        this.reserve = reserve;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = Mac.Ui;
        Width = Screen.Bounds.Width / Skin.Scale();
        Left = Screen.Bounds.Left / Skin.Scale();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000);

        Reserve(true);
    }

    // platz reservieren, damit fenster nicht unter leiste und dock liegen
    public void Reserve(bool on)
    {
        if (on == registered) return;
        var d = Data();
        if (!on)
        {
            Native.SHAppBarMessage(1, ref d);
            registered = false;
            return;
        }
        var screen = Screen.Bounds;
        int px = (int)(reserve * Skin.Scale());
        Native.SHAppBarMessage(0, ref d);
        registered = true;
        d.edge = edge;
        d.rc = new Native.RECT { l = screen.Left, r = screen.Right, t = edge == 1 ? screen.Top : screen.Bottom - px, b = edge == 1 ? screen.Top + px : screen.Bottom };
        Native.SHAppBarMessage(2, ref d);
        Native.SHAppBarMessage(3, ref d);
    }

    Native.APPBARDATA Data()
    {
        var d = new Native.APPBARDATA();
        d.cbSize = Marshal.SizeOf(d);
        d.hWnd = new WindowInteropHelper(this).Handle;
        d.msg = 0x8001;
        return d;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (registered)
        {
            var d = Data();
            Native.SHAppBarMessage(1, ref d);
            registered = false;
        }
        base.OnClosing(e);
    }
}

public class MenuBar : SkinWindow
{
    readonly Skin skin;
    readonly TextBlock app = new TextBlock(), clock = new TextBlock(), battery = new TextBlock();
    readonly Brush fg;
    IntPtr target;   // das fenster, das zuletzt vorne war
    Border hovered;  // angeklickter menüpunkt

    public MenuBar(Skin skin, BitmapSource wall, WF.Screen screen) : base(1, Skin.BarH, screen)
    {
        this.skin = skin;
        Title = Sprache.T("zack leiste");
        Height = Skin.BarH;
        Top = screen.Bounds.Top / Skin.Scale();
        Guard.Keep(this, () => new Rect(screen.Bounds.Left / Skin.Scale(), screen.Bounds.Top / Skin.Scale(), screen.Bounds.Width / Skin.Scale(), Skin.BarH));
        fg = Brushes.White;

        // keine eigene fläche: genau der streifen wallpaper, der dahinter läge (außer man wählt glas oder dunkel)
        var root = new Grid { Background = new ImageBrush(wall) { Viewbox = new Rect(0, 0, wall.PixelWidth, Skin.BarH * Skin.Scale()), ViewboxUnits = BrushMappingMode.Absolute } };
        var style = Config.Get("leiste-stil", "klar");
        if (style != "klar")
        {
            var sheet = new Border
            {
                Background = new SolidColorBrush(style == "glas" ? Color.FromArgb(38, 255, 255, 255) : Color.FromArgb(160, 10, 10, 14)),
                BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), IsHitTestVisible = false,
            };
            Grid.SetColumnSpan(sheet, 20);
            root.Children.Add(sheet);
        }
        FontFamily = Mac.Ui;
        TextOptions.SetTextRenderingMode(root, TextRenderingMode.Grayscale);
        var left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 0, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 0) };

        // eigenes logo: blitz (kein apfel)
        var logo = new System.Windows.Shapes.Path { Data = Geometry.Parse("M8,0 L0,9 5,9 3,16 12,6 7,6 Z"), Fill = fg, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(Item(logo, MainMenu));
        var title = Text(app);
        title.FontWeight = FontWeights.Bold;
        left.Children.Add(Item(title, AppMenu));
        left.Children.Add(Item(Text(new TextBlock { Text = Sprache.T("Ablage") }), FileMenu));
        left.Children.Add(Item(Text(new TextBlock { Text = Sprache.T("Bearbeiten") }), EditMenu));
        left.Children.Add(Item(Text(new TextBlock { Text = Sprache.T("Darstellung") }), ViewMenu));
        left.Children.Add(Item(Text(new TextBlock { Text = Sprache.T("Fenster") }), WindowMenu));
        left.Children.Add(Item(Text(new TextBlock { Text = Sprache.T("Hilfe") }), HelpMenu));

        right.Children.Add(Text(battery));
        right.Children.Add(Item(Glyph("\uE701"), () => Open("ms-settings:network")));
        right.Children.Add(Item(Glyph("\uE767"), () => Open("ms-settings:sound")));
        right.Children.Add(Item(Glyph("\uE721"), () => skin.Search()));
        // kontrollzentrum-symbol: zwei schalter
        var toggles = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M3,0 H13 A3,3 0 0 1 13,6 H3 A3,3 0 0 1 3,0 Z M13,1.3 A1.7,1.7 0 1 0 13.01,1.3 Z M3,8 H13 A3,3 0 0 1 13,14 H3 A3,3 0 0 1 3,8 Z M3,9.3 A1.7,1.7 0 1 0 3.01,9.3 Z"),
            Stroke = fg, StrokeThickness = 1.2, Width = 17, Height = 15, VerticalAlignment = VerticalAlignment.Center
        };
        right.Children.Add(Item(toggles, () => skin.Center()));
        right.Children.Add(Item(Text(clock), () => Open("ms-actioncenter:")));

        left.Effect = right.Effect = new DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = 0.35, RenderingBias = RenderingBias.Quality };
        root.Children.Add(left);
        root.Children.Add(right);
        Content = root;
        Refresh();
    }

    TextBlock Text(TextBlock t)
    {
        t.Foreground = fg;
        t.FontSize = 13;
        t.FontWeight = FontWeights.Medium;
        t.VerticalAlignment = VerticalAlignment.Center;
        return t;
    }

    TextBlock Glyph(string g)
    {
        var t = Text(new TextBlock { Text = g });
        t.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        t.FontSize = 14;
        return t;
    }

    Border Item(UIElement child, Action click)
    {
        var b = new Border { Child = child, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 3, 0, 3), CornerRadius = new CornerRadius(6), Background = Brushes.Transparent };
        b.MouseEnter += delegate { b.Background = new SolidColorBrush(Color.FromArgb(45, 128, 128, 128)); };
        b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
        b.MouseLeftButtonUp += delegate { hovered = b; click(); };
        return b;
    }

    static void Open(string what) { try { Process.Start(what); } catch { } }

    // menü direkt unter dem angeklickten wort
    D.Point Below()
    {
        var p = hovered.PointToScreen(new Point(0, Skin.BarH - 2));
        return new D.Point((int)p.X, (int)p.Y);
    }

    static Tuple<string, Action> E(string text, Action action) { return Mac.Entry(text, action); }

    // schickt das tastenkürzel an das fenster, das vorne war
    Tuple<string, Action> Keys(string text, string keys)
    {
        var h = target;
        if (h == IntPtr.Zero) return E(text, null);
        return E(text, () =>
        {
            Native.SetForegroundWindow(h);
            try { WF.SendKeys.SendWait(keys); }
            catch { } // programme mit adminrechten nehmen keine tasten von uns an
        });
    }

    Tuple<string, Action> Window(string text, Action<IntPtr> action)
    {
        var h = target;
        return E(text, h == IntPtr.Zero ? null : (Action)(() => action(h)));
    }

    void MainMenu()
    {
        Mac.Menu(Below(),
            E("Über diesen PC", UeberPc.Show),
            null,
            E("Systemeinstellungen …", () => Open("ms-settings:")),
            E("App Store …", () => Open("ms-windows-store:")),
            null,
            E("Ruhezustand", () => WF.Application.SetSuspendState(WF.PowerState.Suspend, false, false)),
            E("Neustart …", () => { if (Mac.Sure(Sprache.T("jetzt neu starten?"))) Mac.Open("shutdown", "/r /t 0"); }),
            E("Ausschalten …", () => { if (Mac.Sure(Sprache.T("jetzt herunterfahren?"))) Mac.Open("shutdown", "/s /t 0"); }),
            null,
            E("Bildschirm sperren", () => Mac.Open("rundll32.exe", "user32.dll,LockWorkStation")),
            null,
            E("zack …", () => skin.Menu().Show(WF.Cursor.Position)));
    }

    void AppMenu()
    {
        var h = target;
        Mac.Menu(Below(),
            E((Sprache.En ? "About " : "Über ") + app.Text, null),
            null,
            Window("Ausblenden", w => Native.ShowWindow(w, 6)),
            Window(Sprache.En ? "Quit " + app.Text : app.Text + " beenden", w => Native.PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero)));
    }

    void FileMenu()
    {
        Mac.Menu(Below(), Keys("Neu", "^n"), Keys("Neuer Tab", "^t"), Keys("Öffnen …", "^o"), null,
            Keys("Sichern", "^s"), Keys("Drucken …", "^p"), null, Keys("Tab schließen", "^w"), Keys("Fenster schließen", "%{F4}"));
    }

    void EditMenu()
    {
        Mac.Menu(Below(), Keys("Widerrufen", "^z"), Keys("Wiederholen", "^y"), null, Keys("Ausschneiden", "^x"),
            Keys("Kopieren", "^c"), Keys("Einsetzen", "^v"), Keys("Alles auswählen", "^a"), null, Keys("Suchen …", "^f"));
    }

    void ViewMenu()
    {
        Mac.Menu(Below(), Keys("Vergrößern", "^{+}"), Keys("Verkleinern", "^-"), Keys("Originalgröße", "^0"), null,
            Keys("Neu laden", "{F5}"), Keys("Vollbild", "{F11}"));
    }

    void WindowMenu()
    {
        var work = Screen.WorkingArea;
        Mac.Menu(Below(),
            Window("Im Dock ablegen", w => Native.ShowWindow(w, 6)),
            Window("Zoomen", w => { Native.ShowWindow(w, 3); Native.SetForegroundWindow(w); }),
            null,
            Window("Links anordnen", w => Native.Place(w, work.X, work.Y, work.Width / 2, work.Height)),
            Window("Rechts anordnen", w => Native.Place(w, work.X + work.Width / 2, work.Y, work.Width / 2, work.Height)));
    }

    void HelpMenu()
    {
        Mac.Menu(Below(), E("Suchen …", () => skin.Search()), E("Launchpad", () => skin.Launchpad()));
    }

    // uhr in der leiste: 12/24 stunden, sekunden und datum frei wählbar
    static string ClockText()
    {
        var now = DateTime.Now;
        var culture = Sprache.En ? System.Globalization.CultureInfo.InvariantCulture : System.Globalization.CultureInfo.GetCultureInfo("de-DE");
        bool half = Config.Get("leiste-stunden", Sprache.En ? "12" : "24") == "12";
        string sec = Config.Get("leiste-sekunden", "aus") == "an" ? ":ss" : "";
        string time = now.ToString(half ? "h:mm" + sec + " tt" : "HH:mm" + sec, System.Globalization.CultureInfo.InvariantCulture);
        if (Config.Get("leiste-datum", "an") != "an") return time;
        string date = Sprache.En ? now.ToString("ddd MMM d", culture) : now.ToString("ddd'.' d'.' MMM'.'", culture).Replace("..", ".");
        return date + "  " + time;
    }

    public void Refresh()
    {
        clock.Text = ClockText();
        var power = WF.SystemInformation.PowerStatus;
        battery.Text = power.BatteryChargeStatus.HasFlag(WF.BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1 ? "" : (int)(power.BatteryLifePercent * 100) + " %  ";

        if (Demo.Running) { app.Text = "zack"; return; } // nicht verraten, was grad offen ist
        var h = Native.GetForegroundWindow();
        var exe = h == IntPtr.Zero ? null : Native.ExeOf(h);
        if (exe != null && !exe.EndsWith("zack.exe", StringComparison.OrdinalIgnoreCase) && !System.Text.RegularExpressions.Regex.IsMatch(exe, "(SearchHost|StartMenuExperienceHost|ShellExperienceHost|TextInputHost|LockApp)\\.exe$"))
        {
            string name = Dock.NameOf(exe, h);
            bool desktop = exe.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase) && Native.TitleOf(h).Length == 0;
            app.Text = desktop ? Sprache.T("Schreibtisch") : name;
            target = desktop ? IntPtr.Zero : h;
        }
        else if (app.Text.Length == 0) app.Text = Sprache.T("Schreibtisch");
    }
}

public class Dock : SkinWindow
{
    class Item
    {
        public string Key;                   // exe-pfad oder "zack:..." für feste knöpfe
        public List<IntPtr> Windows = new List<IntPtr>();
        public Grid Box;
        public Image Icon;
        public Ellipse Dot;
        public TranslateTransform Jump = new TranslateTransform();
    }

    const string Store = "shell:AppsFolder\\";
    const double Tall = 170;
    const double Gap = 0, Reach = 150;
    readonly double Size0 = Config.DockSize, Zoom = Config.DockZoom;
    readonly List<string> seen = new List<string>();
    static readonly string PinFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "dock.txt");
    static readonly Dictionary<string, string> names = new Dictionary<string, string>();

    readonly Skin skin;
    readonly StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12) };
    readonly Border plate = new Border { Height = 76, CornerRadius = new CornerRadius(20), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 6), BorderThickness = new Thickness(1) };
    readonly Border label = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 36, 36, 40)), CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 4, 10, 4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Hidden };
    readonly TextBlock labelText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5 };
    readonly List<Item> items = new List<Item>();
    readonly List<string> pinned;
    string signature = "";

    public Dock(Skin skin, BitmapSource wall) : base(3, Skin.DockReserve)
    {
        this.skin = skin;
        Title = Sprache.T("zack dock");
        Height = Tall;
        Top = SystemParameters.PrimaryScreenHeight - Height;
        Guard.Keep(this, () =>
        {
            var b = (WF.Screen.AllScreens.FirstOrDefault(x => x.DeviceName == on) ?? WF.Screen.PrimaryScreen).Bounds;
            double f = Skin.Scale();
            return new Rect(b.Left / f, b.Bottom / f - Tall, b.Width / f, Tall);
        });
        pinned = File.Exists(PinFile) ? File.ReadAllLines(PinFile).Where(l => l.Length > 0).ToList() : Defaults();

        bool light = Skin.Light();
        double s = Skin.Scale();
        var glass = (ImageBrush)Skin.Glass(wall, new Rect(0, wall.PixelHeight - (Size0 + 24) * s, wall.PixelWidth, (Size0 + 18) * s), 16);
        plate.Background = glass;
        plate.BorderThickness = new Thickness(0);
        plate.Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 6, Direction = 270, Opacity = 0.28 };
        plate.CornerRadius = new CornerRadius(22);
        plate.Height = Size0 + 18;
        plate.Child = new Border
        {
            CornerRadius = new CornerRadius(21), Background = new SolidColorBrush(light ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(38, 255, 255, 255)),
            Child = Glas.Edge(21, 8)
        };
        // das glas zeigt genau den ausschnitt, über dem die platte liegt
        plate.SizeChanged += delegate
        {
            double w = plate.ActualWidth * s * 0.88;
            glass.Viewbox = new Rect(wall.PixelWidth / 2.0 - w / 2, wall.PixelHeight - (Size0 + 20) * s, w, (Size0 + 10) * s);
        };

        var tag = new Grid();
        labelText.Margin = new Thickness(10, 4, 10, 4);
        tag.Children.Add(labelText);
        tag.Children.Add(Glas.Edge(9, 4));
        label.Padding = new Thickness(0);
        label.CornerRadius = new CornerRadius(9);
        label.Child = tag;
        var root = new Grid();
        // seitenfläche unter der platte
        var side = new Border { CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(50, 215, 225, 240)), RenderTransform = new TranslateTransform(0, 5) };
        side.SetBinding(FrameworkElement.WidthProperty, new System.Windows.Data.Binding("ActualWidth") { Source = plate });
        side.SetBinding(FrameworkElement.HeightProperty, new System.Windows.Data.Binding("ActualHeight") { Source = plate });
        side.SetBinding(FrameworkElement.MarginProperty, new System.Windows.Data.Binding("Margin") { Source = plate });
        side.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalAlignment") { Source = plate });
        side.SetBinding(FrameworkElement.VerticalAlignmentProperty, new System.Windows.Data.Binding("VerticalAlignment") { Source = plate });
        root.Children.Add(Glas.Part(side));
        var backing = Config.Get("dock-hintergrund", "mittel");
        plate.Opacity = backing == "aus" ? 0 : backing == "leicht" ? 0.45 : 1;
        side.Opacity = plate.Opacity;
        double corner = Config.Get("dock-ecken", "rund") == "eckig" ? 8 : Config.Get("dock-ecken", "rund") == "kreis" ? 36 : 20;
        plate.CornerRadius = new CornerRadius(corner);
        side.CornerRadius = new CornerRadius(corner);
        side.RenderTransform = Transform.Identity;
        side.Child = Glas.Stack(corner, 5);
        var face = (Border)plate.Child;
        face.CornerRadius = plate.CornerRadius;
        Glas.Radius((Grid)face.Child, corner);
        if (backing == "getoent")
        {
            // farbschicht unter das vorhandene glas legen, nicht statt dessen
            var layers = new Grid();
            var glassy = plate.Child;
            plate.Child = null;
            layers.Children.Add(new Border { CornerRadius = new CornerRadius(corner), Background = Config.Accent, Opacity = 0.32, IsHitTestVisible = false });
            if (glassy != null) layers.Children.Add(glassy);
            plate.Child = layers;
        }
        root.Children.Add(plate);
        root.Children.Add(row);
        root.Children.Add(label);
        Content = root;

        row.MouseMove += (o, e) =>
        {
            // Im festen Fenster messen. Die Zeile wandert beim Vergrößern.
            targetX = e.GetPosition(this).X;
            if (strength == 0) mouseX = targetX;
            Ease(1);
        };
        Closed += delegate { CompositionTarget.Rendering -= Step; };
        row.MouseLeave += delegate { label.Visibility = Visibility.Hidden; Ease(0); };
        Refresh();
    }

    static List<string> Defaults()
    {
        var list = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") };
        try
        {
            var prog = (string)Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId", null);
            var cmd = (string)Registry.GetValue(@"HKEY_CLASSES_ROOT\" + prog + @"\shell\open\command", null, null);
            var exe = cmd.StartsWith("\"") ? cmd.Split('"')[1] : cmd.Split(' ')[0];
            if (File.Exists(exe)) list.Add(exe);
        }
        catch { } // kein standardbrowser gefunden, dann halt ohne
        return list;
    }

    public static string NameOf(string exe, IntPtr window)
    {
        if (exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) return Native.TitleOf(window);
        string name;
        if (names.TryGetValue(exe, out name)) return name;
        try { name = FileVersionInfo.GetVersionInfo(exe).FileDescription; }
        catch { name = null; }
        if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(exe);
        if (name.EndsWith(".Root")) name = name.Substring(0, name.Length - 5);
        if (exe.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)) name = "Explorer";
        names[exe] = name;
        return name;
    }

    // alles, was auch in der taskleiste stehen würde
    static List<IntPtr> OpenWindows()
    {
        var list = new List<IntPtr>();
        Native.EnumWindows((h, l) =>
        {
            if (!Native.IsWindowVisible(h) || Native.TitleOf(h).Length == 0) return true;
            int ex = Native.GetWindowLong(h, -20), cloaked;
            if ((ex & 0x80) != 0) return true;
            if (Native.GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    string on = WF.Screen.PrimaryScreen.DeviceName;

    // halbe breite der glasplatte in pixeln
    public double HalfWidth { get { return (double.IsNaN(plate.Width) ? 600 : plate.Width) * Skin.Scale() / 2; } }

    public void MoveTo(WF.Screen screen, double from)
    {
        if (screen.DeviceName == on) return;
        on = screen.DeviceName;
        HideNow(from);
        double s = Skin.Scale();
        Left = screen.Bounds.Left / s;
        Top = screen.Bounds.Bottom / s - Height;
        Width = screen.Bounds.Width / s;
    }

    public void Refresh()
    {
        var running = new Dictionary<string, List<IntPtr>>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        foreach (var h in OpenWindows())
        {
            var exe = Native.ExeOf(h);
            if (exe == null || exe.EndsWith("zack.exe", StringComparison.OrdinalIgnoreCase)) continue;
            // store-apps teilen sich einen prozess, deshalb pro fenstertitel
            string key = exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) ? exe + "|" + Native.TitleOf(h) : exe;
            // store-apps: über die app-id, sonst gibts schloss-icons und sie starten nicht
            var id = Native.AppIdOf(h);
            if (id != null)
            {
                key = Store + id;
                names[key] = NameOf(exe, h);
            }
            if (!running.ContainsKey(key)) { running[key] = new List<IntPtr>(); order.Add(key); }
            running[key].Add(h);
        }
        // wie beim mac: neue apps hängen sich hinten an und bleiben an ihrem platz
        seen.RemoveAll(k => !running.ContainsKey(k));
        seen.AddRange(order.Where(k => !seen.Contains(k, StringComparer.OrdinalIgnoreCase)));
        var keys = pinned.Concat(seen.Where(k => !pinned.Contains(k, StringComparer.OrdinalIgnoreCase))).ToList();

        string now = string.Join("\n", keys);
        if (now != signature)
        {
            signature = now;
            Build(keys);
        }
        foreach (var item in items)
        {
            List<IntPtr> w;
            item.Windows = running.TryGetValue(item.Key, out w) ? w : new List<IntPtr>();
            if (item.Dot != null) item.Dot.Visibility = item.Windows.Count > 0 ? Visibility.Visible : Visibility.Hidden;
        }
    }

    void Build(List<string> keys)
    {
        row.Children.Clear();
        items.Clear();
        label.Visibility = Visibility.Hidden;
        Add("zack:launchpad");
        Add("zack:suche");
        foreach (var k in keys) Add(k);
        row.Children.Add(new Rectangle { Width = 1, Height = 44, Fill = new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)), Margin = new Thickness(6, 0, 6, 14), VerticalAlignment = VerticalAlignment.Bottom });
        Add("zack:downloads");
        Add("zack:papierkorb");
        plate.Width = items.Count * (Size0 + Gap) + 13 + 10;
    }

    void Add(string key)
    {
        var item = new Item { Key = key };
        item.Icon = new Image { Width = Size0, Height = Size0, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 7), RenderTransform = item.Jump };
        RenderOptions.SetBitmapScalingMode(item.Icon, BitmapScalingMode.HighQuality);
        item.Icon.Source = IconFor(key);
        item.Box = new Grid { Width = Size0 + Gap, Height = Size0 + 42, VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent };
        item.Box.VerticalAlignment = VerticalAlignment.Bottom;
        item.Box.Children.Add(item.Icon);
        item.Dot = new Ellipse { Width = 4, Height = 4, Fill = Skin.Light() ? Brushes.Black : Brushes.White, VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Hidden };
        item.Box.Children.Add(item.Dot);
        item.Box.MouseEnter += delegate { labelText.Text = LabelFor(item); label.Visibility = Visibility.Visible; };
        item.Box.MouseLeftButtonUp += delegate { Click(item); };
        item.Box.MouseRightButtonUp += delegate { Menu(item); };
        items.Add(item);
        row.Children.Add(item.Box);
    }

    static ImageSource IconFor(string key)
    {
        if (key == "zack:suche") return Icons.Named("search");
        if (key == "zack:launchpad") return Icons.Named("launchpad");
        if (key == "zack:downloads") return Icons.Named("downloads");
        if (key == "zack:papierkorb") return Icons.Named("trash");
        string name;
        var exe = key.Split('|')[0];
        if (!names.TryGetValue(key, out name)) name = key.StartsWith(Store) ? "" : NameOf(exe, IntPtr.Zero);
        return Icons.For(name, key, () => Zack.ShellIcon(exe, 128));
    }

    string LabelFor(Item item)
    {
        if (item.Key == "zack:suche") return "Suchen";
        if (item.Key == "zack:launchpad") return "Launchpad";
        if (item.Key == "zack:downloads") return "Downloads";
        if (item.Key == "zack:papierkorb") return "Papierkorb";
        int bar = item.Key.IndexOf('|');
        if (bar >= 0) return item.Key.Substring(bar + 1);
        string name;
        if (!item.Key.StartsWith(Store)) return NameOf(item.Key, IntPtr.Zero);
        return names.TryGetValue(item.Key, out name) ? name : item.Key.Substring(Store.Length).Split('_')[0];
    }

    double mouseX, targetX, strength, goal;
    bool easing;
    readonly Stopwatch frame = new Stopwatch();

    // die stärke der lupe läuft bild für bild zum ziel, die position folgt der maus sofort
    void Ease(double to)
    {
        goal = to;
        if (!SystemParameters.ClientAreaAnimation || Config.Get("anim-tempo", "normal") == "aus")
        {
            if (easing) { CompositionTarget.Rendering -= Step; easing = false; }
            mouseX = targetX;
            strength = to;
            Magnify(mouseX - row.TranslatePoint(new Point(), this).X);
            return;
        }
        if (easing || (strength == goal && mouseX == targetX)) return;
        easing = true;
        frame.Restart();
        CompositionTarget.Rendering += Step;
    }

    void Step(object sender, EventArgs e)
    {
        double dt = frame.Elapsed.TotalSeconds;
        frame.Restart();
        strength += (goal - strength) * (1 - Math.Exp(-dt * 16));
        mouseX += (targetX - mouseX) * (1 - Math.Exp(-dt * 36));
        if (Math.Abs(mouseX - targetX) < 0.15) mouseX = targetX;
        if (Math.Abs(goal - strength) < 0.004 && mouseX == targetX)
        {
            strength = goal;
            easing = false;
            CompositionTarget.Rendering -= Step;
        }
        Magnify(mouseX - row.TranslatePoint(new Point(), this).X);
    }

    // die lupe: je näher die maus, desto größer
    void Magnify(double x)
    {
        double left = 0, total = 0;
        int index = 0;
        foreach (UIElement child in row.Children)
        {
            var box = child as Grid;
            double w = box == null ? 13 : box.Width;
            var item = box == null ? null : items[index++];
            if (item != null)
            {
                double dist = Math.Abs(x - (left + w / 2));
                double k = dist > Reach ? 0 : Math.Cos(dist / Reach * Math.PI / 2);
                double size = Size0 * (1 + (Zoom - 1) * k * k * strength);
                item.Icon.Width = item.Icon.Height = size;
                item.Box.Width = size + Gap;
            }
            total += box == null ? 13 : box.Width;
            left += w;
        }
        plate.Width = total + 10;
        if (label.Visibility == Visibility.Visible && items.Count > 0) PlaceLabel();
    }

    // erst wenn die icons ihre neue größe haben, das schild mittig drüber setzen
    void PlaceLabel()
    {
        var root = (FrameworkElement)Content;
        root.UpdateLayout();
        var item = items.FirstOrDefault(i => i.Box.IsMouseOver);
        if (item == null) return;
        labelText.Text = LabelFor(item);
        // rand vor dem messen auf null, sonst zählt DesiredSize den alten rand mit
        label.Margin = new Thickness(0);
        label.Measure(new Size(400, 40));
        var at = item.Box.TranslatePoint(new Point(item.Box.Width / 2, 0), root);
        label.Margin = new Thickness(Math.Max(4, at.X - label.DesiredSize.Width / 2), 16, 0, 0);
    }

    void Bounce(Item item)
    {
        if (!SystemParameters.ClientAreaAnimation || Config.Get("anim-tempo", "normal") == "aus") return;
        // wie ein ball: jeder sprung niedriger und kürzer, oben langsam, unten schnell
        var a = new DoubleAnimationUsingKeyFrames();
        var up = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var down = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        double t = 0;
        foreach (var height in new[] { 26.0, 14.0, 6.0 })
        {
            double half = 0.055 * Math.Sqrt(height);
            a.KeyFrames.Add(new EasingDoubleKeyFrame(-height, TimeSpan.FromSeconds(t += half), up));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(0, TimeSpan.FromSeconds(t += half), down));
        }
        item.Jump.BeginAnimation(TranslateTransform.YProperty, a);
    }

    void Click(Item item)
    {
        try
        {
            if (item.Key == "zack:suche") { skin.Search(); return; }
            if (item.Key == "zack:launchpad") { skin.Launchpad(); return; }
            if (item.Key == "zack:downloads") { Stapel.Toggle(); return; }
            if (item.Key == "zack:papierkorb") { Process.Start("explorer.exe", "shell:RecycleBinFolder"); return; }
            if (item.Windows.Count == 0)
            {
                Bounce(item);
                if (item.Key.StartsWith(Store)) Process.Start("explorer.exe", "\"" + item.Key + "\"");
                else Process.Start(item.Key.Split('|')[0]);
                return;
            }
            var h = item.Windows[0];
            if (Native.GetForegroundWindow() == h) Native.ShowWindow(h, 6);
            else
            {
                if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
                Native.SetForegroundWindow(h);
            }
        }
        catch { Bounce(item); }
    }

    void Menu(Item item)
    {
        if (item.Key.StartsWith("zack:")) return;
        var m = new List<Tuple<string, Action>>();
        bool pin = pinned.Contains(item.Key, StringComparer.OrdinalIgnoreCase);
        if (item.Key.IndexOf('|') < 0)
            m.Add(Mac.Entry(pin ? Sprache.T("Aus dem Dock entfernen") : Sprache.T("Im Dock behalten"), () =>
            {
                if (pin) pinned.RemoveAll(p => string.Equals(p, item.Key, StringComparison.OrdinalIgnoreCase));
                else pinned.Add(item.Key);
                File.WriteAllLines(PinFile, pinned.ToArray());
                signature = "";
                Refresh();
            }));
        if (item.Windows.Count > 0)
        {
            var windows = item.Windows.ToList();
            m.Add(null);
            foreach (var w in windows.Take(8))
            {
                var h = w;
                var title = Native.TitleOf(h);
                m.Add(Mac.Entry(title.Length > 45 ? title.Substring(0, 45) + "…" : title, () => { if (Native.IsIconic(h)) Native.ShowWindow(h, 9); Native.SetForegroundWindow(h); }));
            }
            m.Add(null);
            m.Add(Mac.Entry("Beenden", () => { foreach (var h in windows) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }));
        }
        if (m.Count > 0) Mac.Menu(WF.Cursor.Position, m.ToArray());
    }
}
