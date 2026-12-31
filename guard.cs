// wächter: fremde programme (z. b. fernsteuerung des desktops, "desktop anzeigen", fenster-tools)
// minimieren, verschieben oder verstecken auch unsere fenster. die holen wir sofort zurück
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

public static class Guard
{
    class Kept { public Window Window; public Func<Rect> Home; public IntPtr Handle; }

    static readonly List<Kept> kept = new List<Kept>();
    static DispatcherTimer timer;

    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);

    // home = wo das fenster hingehört (in wpf-einheiten), null = position egal
    public static void Keep(Window window, Func<Rect> home = null)
    {
        var k = new Kept { Window = window, Home = home };
        window.SourceInitialized += delegate
        {
            k.Handle = new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(k.Handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x112 && ((int)w & 0xFFF0) == 0xF020) handled = true; // "minimieren" ablehnen
                if (msg == 0x5 && (int)w == 1) window.Dispatcher.BeginInvoke((Action)(() => Fix(k))); // trotzdem passiert
                return IntPtr.Zero;
            });
            kept.Add(k);
        };
        window.Closed += delegate { kept.Remove(k); };
        if (timer != null) return;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += delegate { foreach (var x in kept.ToArray()) Fix(x); };
        timer.Start();
    }

    static void Fix(Kept k)
    {
        var h = k.Handle;
        bool want = k.Window.IsVisible;
        if (IsIconic(h))
        {
            ShowWindow(h, 4); // zurückholen, ohne den fokus zu klauen
            if (!want) ShowWindow(h, 0);
        }
        else if (IsWindowVisible(h) != want) ShowWindow(h, want ? 8 : 0);

        Native.RECT now;
        if (k.Home == null || !GetWindowRect(h, out now)) return;
        var home = k.Home();
        double s = Skin.Scale();
        int x = (int)Math.Round(home.X * s), y = (int)Math.Round(home.Y * s), w = (int)Math.Round(home.Width * s), height = (int)Math.Round(home.Height * s);
        if (Math.Abs(now.l - x) > 2 || Math.Abs(now.t - y) > 2 || Math.Abs(now.r - now.l - w) > 2 || Math.Abs(now.b - now.t - height) > 2)
            Native.SetWindowPos(h, IntPtr.Zero, x, y, w, height, 0x14);
    }
}
