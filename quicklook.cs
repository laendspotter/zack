// leertaste auf einer datei (explorer oder desktop) = große vorschau, wie beim mac
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public class QuickLook
{
    delegate IntPtr Hook(int code, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct GUI { public int size, flags; public IntPtr active, focus, capture, menu, move, caret; public RECT rc; }
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Hook proc, IntPtr module, uint thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GUI info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

    readonly Hook proc;
    readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    IntPtr hook;
    bool held;
    Window view;

    public QuickLook()
    {
        proc = OnKey;
        var t = new Thread(delegate()
        {
            hook = SetWindowsHookEx(13, proc, GetModuleHandle(Process.GetCurrentProcess().MainModule.ModuleName), 0);
            System.Windows.Forms.Application.Run();
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
    }

    static string ClassOf(IntPtr h)
    {
        var s = new StringBuilder(64);
        GetClassName(h, s, 64);
        return s.ToString();
    }

    IntPtr OnKey(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && Marshal.ReadInt32(l) == 0x20)
        {
            bool down = (int)w == 0x100;
            if (!down && held) { held = false; return (IntPtr)1; }
            bool mods = new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(k => (GetAsyncKeyState(k) & 0x8000) != 0);
            IntPtr front = GetForegroundWindow();
            if (down && !mods && InFiles(front))
            {
                if (!held) ui.BeginInvoke((Action)(() => Show(front)));
                held = true;
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(hook, code, w, l);
    }

    // nur die dateiliste selbst, nie ein textfeld (umbenennen, suche, adressleiste)
    static bool InFiles(IntPtr front)
    {
        string top = ClassOf(front);
        if (top != "CabinetWClass" && top != "Progman" && top != "WorkerW") return false;
        var info = new GUI();
        info.size = Marshal.SizeOf(info);
        if (!GetGUIThreadInfo(GetWindowThreadProcessId(front, IntPtr.Zero), ref info)) return false;
        string focus = ClassOf(info.focus);
        return info.caret == IntPtr.Zero && (focus == "SysListView32" || focus == "DirectUIHWND");
    }

    static string Selected(IntPtr front)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic windows = shell.Windows();
            dynamic found = null;
            if (ClassOf(front) == "CabinetWClass")
            {
                var title = new StringBuilder(512);
                GetWindowText(front, title, 512);
                for (int i = 0; i < (int)windows.Count; i++)
                {
                    dynamic w = windows.Item(i);
                    if (w == null || (long)w.HWND != front.ToInt64()) continue;
                    // bei mehreren tabs zählt der, dessen name im fenstertitel steht
                    if (found == null || title.ToString().StartsWith((string)w.LocationName)) found = w;
                }
            }
            else
            {
                var args = new object[] { 0, null, 8, 0, 1 };
                var byref = new ParameterModifier(5);
                byref[3] = true;
                object all = windows;
                found = all.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, all, args, new[] { byref }, null, null);
            }
            if (found == null) return null;
            dynamic items = found.Document.SelectedItems();
            return (int)items.Count > 0 ? (string)items.Item(0).Path : null;
        }
        catch { return null; }
    }

    void Show(IntPtr front)
    {
        var path = Selected(front);
        if (path == null || (!File.Exists(path) && !Directory.Exists(path))) return;
        if (view != null) view.Close();
        try { Open(path); }
        catch { view = null; } // kaputte datei
    }

    static UIElement Body(string path)
    {
        double maxW = SystemParameters.PrimaryScreenWidth * 0.6, maxH = SystemParameters.PrimaryScreenHeight * 0.65;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".ico" }.Contains(ext))
        {
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.UriSource = new Uri(path);
            img.DecodePixelWidth = 1600;
            img.EndInit();
            return new Image { Source = img, MaxWidth = maxW, MaxHeight = maxH, StretchDirection = StretchDirection.DownOnly };
        }
        if (new[] { ".mp4", ".mov", ".wmv", ".avi", ".mp3", ".wav", ".m4a" }.Contains(ext))
        {
            bool sound = ext == ".mp3" || ext == ".wav" || ext == ".m4a";
            var media = new MediaElement { Source = new Uri(path), Width = sound ? 360 : maxW, Height = sound ? 80 : maxH, LoadedBehavior = MediaState.Manual };
            media.Loaded += delegate { media.Play(); };
            media.Unloaded += delegate { media.Close(); };
            return media;
        }
        if (new[] { ".txt", ".md", ".cs", ".json", ".log", ".ps1", ".xml", ".csv", ".js", ".ts", ".py", ".html", ".css", ".ini", ".bat", ".cmd" }.Contains(ext))
            return new TextBlock
            {
                Text = string.Join("\n", File.ReadLines(path).Take(60).Select(x => x.Length > 160 ? x.Substring(0, 160) : x)),
                Width = maxW, MaxHeight = maxH, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13, Foreground = Brushes.White
            };
        var info = new StackPanel { Width = 340 };
        bool folder = Directory.Exists(path);
        info.Children.Add(Mac.Glyph(folder ? "\uE8B7" : "\uE8A5", 110, Brushes.White));
        string size = folder ? "" : (new FileInfo(path).Length / 1024.0 / 1024.0).ToString("0.##") + " MB  ·  ";
        info.Children.Add(new TextBlock { Text = size + File.GetLastWriteTime(path).ToString("g"), Foreground = Brushes.LightGray, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) });
        return info;
    }

    void Open(string path)
    {
        var all = new StackPanel { Margin = new Thickness(18, 12, 18, 18) };
        all.Children.Add(new TextBlock { Text = Path.GetFileName(path), Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10), MaxWidth = 500, TextTrimming = TextTrimming.CharacterEllipsis });
        all.Children.Add(Body(path));
        var frame = new Grid { Margin = new Thickness(30) };
        frame.Children.Add(new Border { CornerRadius = new CornerRadius(22), Background = new SolidColorBrush(Color.FromArgb(240, 30, 31, 38)), Child = all, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = 0.45 } });
        frame.Children.Add(Glas.Edge(22, 7));
        var window = new Window
        {
            Title = Sprache.T("zack vorschau"), WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen, FontFamily = Mac.Ui, Content = frame
        };
        var zoom = new ScaleTransform(0.9, 0.9);
        frame.RenderTransform = zoom;
        frame.RenderTransformOrigin = new Point(0.5, 0.5);
        bool closing = false;
        window.Closing += delegate { closing = true; };
        window.KeyDown += (o, e) => { if (e.Key == Key.Space || e.Key == Key.Escape) { e.Handled = true; window.Close(); } };
        window.Deactivated += delegate { if (!closing) window.Close(); };
        window.Closed += delegate { if (view == window) view = null; };
        view = window;
        window.Show();
        window.Activate();
        Feder.Scale(zoom, 1, 0.34, 0.75);
    }
}
