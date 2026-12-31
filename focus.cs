// fokus-modus: alles hinter dem aktiven fenster wird abgedunkelt, die abdunklung wandert mit
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public static class Fokus
{
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder name, int max);

    static readonly DispatcherTimer follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
    static Window dim;
    static IntPtr behind;

    static Fokus() { follow.Tick += delegate { Follow(); }; }

    public static bool On { get { return dim != null; } }

    public static void Toggle()
    {
        if (On)
        {
            follow.Stop();
            var old = dim;
            dim = null;
            Feder.Set(old, UIElement.OpacityProperty, 0);
            var close = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            close.Tick += delegate { close.Stop(); old.Close(); };
            close.Start();
            return;
        }
        dim = new Window
        {
            Title = "zack fokus", WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize,
            Background = new SolidColorBrush(Color.FromArgb(byte.Parse(Config.Get("fokus-staerke", "150")), 0, 0, 0)), ShowInTaskbar = false, ShowActivated = false, Opacity = 0,
            Width = 1, Height = 1, Left = 0, Top = 0,
        };
        dim.SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(dim).Handle;
            // klicks gehen durch, nie fokus, nicht in alt+tab
            Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x20 | 0x80 | 0x08000000);
        };
        behind = IntPtr.Zero;
        dim.Show();
        follow.Start();
        Follow();
    }

    static void Follow()
    {
        if (dim == null) return;
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero || h == behind) return;
        int pid;
        GetWindowThreadProcessId(h, out pid);
        if (pid == Process.GetCurrentProcess().Id) return; // zacks eigene sachen liegen eh darüber
        var name = new StringBuilder(64);
        GetClassName(h, name, 64);
        var kind = name.ToString();
        behind = h;
        // schreibtisch oder taskleiste vorne: nix zum hervorheben
        if (kind == "Progman" || kind == "WorkerW" || kind == "Shell_TrayWnd") { Feder.Set(dim, UIElement.OpacityProperty, 0); return; }
        // hinter ein immer-oben-fenster darf die abdunklung nicht, sonst läge sie selber über allem
        if ((Native.GetWindowLong(h, -20) & 0x8) != 0) return;
        var all = WF.SystemInformation.VirtualScreen;
        Native.SetWindowPos(new WindowInteropHelper(dim).Handle, h, all.X, all.Y, all.Width, all.Height, 0x10);
        Feder.Set(dim, UIElement.OpacityProperty, 1);
    }
}
