// wie beim mac: füllt ein fenster den bildschirm (maximiert oder vollbild), gehen leiste, dock und insel weg.
// maus an den rand = sie fahren wieder rein
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public partial class Skin
{
    public Action<bool?> Tuck;            // insel: true = weg, false = da, null = nicht mehr unsere sache
    public Func<bool> LaunchpadShown, PanelOpen;
    public Func<bool> IslandHovered;

    class Edge
    {
        public bool Covered, Wanted, Top, Bottom;
        public DateTime Since, TopSince = DateTime.MaxValue, BottomSince = DateTime.MaxValue;
        public bool Clicked; // oben wurde geklickt (tabs!), also erst wieder weg vom rand
    }

    readonly Dictionary<string, Edge> edges = new Dictionary<string, Edge>();
    DispatcherTimer watch;

    [StructLayout(LayoutKind.Sequential)] struct CURSOR { public int size, flags; public IntPtr handle; public int x, y; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSOR c);
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    // gedrückt oder seit dem letzten nachschauen gedrückt gewesen (links, rechts, mitte)
    static bool MouseButton()
    {
        bool down = false;
        foreach (var key in new[] { 1, 2, 4 }) down |= (GetAsyncKeyState(key) & 0x8001) != 0;
        return down;
    }

    void StartWatching()
    {
        edges.Clear();
        watch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        watch.Tick += delegate { Watch(); };
        watch.Start();
    }

    void StopWatching()
    {
        if (watch != null) watch.Stop();
        if (Tuck != null) Tuck(null);
    }

    static readonly int me = Process.GetCurrentProcess().Id;

    // das oberste große fenster auf dem bildschirm entscheidet
    public static bool IsCovered(WF.Screen screen)
    {
        if (Demo.Running) return false; // die demo deckt alles zu, leiste und dock bleiben da
        var b = screen.Bounds;
        bool covered = false;
        Native.EnumWindows((h, l) =>
        {
            if (!Native.IsWindowVisible(h) || Native.IsIconic(h)) return true;
            int ex = Native.GetWindowLong(h, -20), cloaked;
            if ((ex & (0x80 | 0x20 | 0x08000000)) != 0) return true; // werkzeugfenster, overlays
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            Native.RECT r;
            if (!GetWindowRect(h, out r)) return true;
            var rect = System.Drawing.Rectangle.FromLTRB(r.l, r.t, r.r, r.b);
            var part = System.Drawing.Rectangle.Intersect(rect, b);
            if ((long)part.Width * part.Height < (long)b.Width * b.Height * 2 / 5) return true;
            var cls = new StringBuilder(64);
            GetClassName(h, cls, 64);
            if (cls.ToString() == "Progman" || cls.ToString() == "WorkerW") return true;
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (pid == me) return true;
            if ((ex & 0x8) != 0 && (ex & 0x80000) != 0) return true; // durchsichtige overlays ganz oben
            bool full = r.l <= b.Left && r.t <= b.Top && r.r >= b.Right && r.b >= b.Bottom;
            if ((ex & 0x8) != 0 && !full) return true; // schwebende mini-fenster zählen nicht
            covered = full || IsZoomed(h);
            return false;
        }, IntPtr.Zero);
        return covered;
    }

    // aktive ecken wie beim mac: kurz in der ecke bleiben. erst wieder, wenn die maus weg war
    DateTime cornerSince = DateTime.MaxValue;
    bool cornerDone;

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
    [DllImport("user32.dll")] static extern bool LockWorkStation();

    void Corner(CURSOR c, bool allowed, DateTime now)
    {
        var b = WF.Screen.PrimaryScreen.Bounds;
        bool left = c.x <= b.Left + 1, right = c.x >= b.Right - 2, top = c.y <= b.Top + 1, bottom = c.y >= b.Bottom - 2;
        var key = right && bottom ? "ecke" : left && bottom ? "ecke-ul" : right && top ? "ecke-or" : left && top ? "ecke-ol" : null;
        var what = key == null ? "aus" : Config.Get(key, "aus");
        if (what == "aus" || !allowed) { cornerSince = DateTime.MaxValue; cornerDone = false; return; }
        if (cornerSince == DateTime.MaxValue) cornerSince = now;
        if (cornerDone || (now - cornerSince).TotalMilliseconds < 250) return;
        cornerDone = true;
        if (what == "sperren") { LockWorkStation(); return; }
        if (what == "fokus") { Fokus.Toggle(); return; }
        byte vk = what == "fenster" ? (byte)0x09 : (byte)0x44; // win+tab oder win+d
        keybd_event(0x5B, 0, 0, IntPtr.Zero);
        keybd_event(vk, 0, 0, IntPtr.Zero);
        keybd_event(vk, 0, 2, IntPtr.Zero);
        keybd_event(0x5B, 0, 2, IntPtr.Zero);
    }

    public void RaiseDock()
    {
        Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(dock).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
    }

    void Watch()
    {
        var c = new CURSOR();
        c.size = Marshal.SizeOf(c);
        bool visibleCursor = GetCursorInfo(ref c) && (c.flags & 1) != 0;
        var now = DateTime.Now;
        int state;
        bool game = SHQueryUserNotificationState(out state) == 0 && state == 3; // echtes spiele-vollbild: nie reinfahren
        bool menu = PanelOpen != null && PanelOpen();
        bool launchpad = LaunchpadShown != null && LaunchpadShown();

        bool button = MouseButton();
        Corner(c, visibleCursor && !button && !game, now);

        WF.Screen dockOn = null; // an wessen unterkante die maus grad das dock holt
        bool primaryCovered = false;

        foreach (var bar in bars)
        {
            var screen = bar.Screen;
            var b = screen.Bounds;
            Edge e;
            if (!edges.TryGetValue(screen.DeviceName, out e)) edges[screen.DeviceName] = e = new Edge();

            // erst umschalten, wenn der zustand kurz stabil ist, sonst zappelt es beim fensterwechsel
            bool covered = IsCovered(screen);
            if (covered != e.Wanted) { e.Wanted = covered; e.Since = now; }
            if (e.Wanted != e.Covered && (now - e.Since).TotalMilliseconds >= 150)
            {
                e.Covered = e.Wanted;
                e.Top = e.Bottom = false;
                // platz freigeben, damit das fenster wirklich den ganzen schirm bekommt
                bar.Reserve(!e.Covered);
                if (screen.Primary) dock.Reserve(!e.Covered);
            }

            bool here = b.Contains(c.x, c.y), lockedOut = game && screen.Primary;
            // oben liegen die browser-tabs: wer dort klickt, will die leiste nicht
            if (!(here && c.y < b.Top + 40)) e.Clicked = false;
            else if (button) e.Clicked = true;
            // unten zählt nur der bereich, in dem das dock wirklich liegt
            double fromMiddle = Math.Abs(c.x - (b.Left + b.Width / 2)), half = dock.HalfWidth;
            bool atTop = here && visibleCursor && c.y <= b.Top + 1 && !e.Clicked && !button;
            bool atBottom = here && visibleCursor && c.y >= b.Bottom - 2 && fromMiddle <= half;
            // kurz am rand bleiben reicht, nur drüberwischen nicht
            if (!atTop) e.TopSince = DateTime.MaxValue; else if (e.TopSince == DateTime.MaxValue) e.TopSince = now;
            if (!atBottom) e.BottomSince = DateTime.MaxValue; else if (e.BottomSince == DateTime.MaxValue) e.BottomSince = now;

            if (atTop && (now - e.TopSince).TotalMilliseconds >= (e.Covered ? 700 : 120)) e.Top = true;
            else if (e.Top && !menu && !(here && c.y < b.Top + 70) && !(screen.Primary && IslandHovered != null && IslandHovered())) e.Top = false;
            if (atBottom && (now - e.BottomSince).TotalMilliseconds >= 250) e.Bottom = true;
            else if (e.Bottom && !menu && !(here && c.y > b.Bottom - 120 && fromMiddle <= half + 60)) e.Bottom = false;
            if (lockedOut) e.Top = e.Bottom = false;

            LiveWall wall;
            if (live.TryGetValue(screen.DeviceName, out wall)) wall.Pause(e.Covered || (game && screen.Primary));

            bar.Reveal(!e.Covered || e.Top, -Skin.BarH);
            if (e.Bottom) dockOn = screen;
            if (screen.Primary)
            {
                primaryCovered = e.Covered;
                if (Tuck != null) Tuck(e.Covered && !e.Top);
            }
        }

        // wie beim mac: das dock kommt auf den bildschirm, an dessen rand du drückst, sonst wohnt es auf dem hauptbildschirm
        var target = dockOn ?? WF.Screen.PrimaryScreen;
        dock.MoveTo(target, 100);
        bool wantDock = dockOn != null || (target.Primary && (!primaryCovered || launchpad));
        if (wantDock && !dock.Shown) dock.Refresh(); // versteckt wird nicht aktualisiert, also jetzt
        dock.Reveal(wantDock, 100);
    }
}

public partial class SkinWindow
{
    bool shown = true;
    public bool Shown { get { return shown; } }

    // sofort weg, ohne animation (vor einem bildschirmwechsel)
    protected void HideNow(double from)
    {
        shown = false;
        var content = (FrameworkElement)Content;
        var move = content.RenderTransform as TranslateTransform;
        if (move == null) content.RenderTransform = move = new TranslateTransform();
        Feder.Set(move, TranslateTransform.YProperty, from);
        Feder.Set(content, UIElement.OpacityProperty, 0);
        Visibility = Visibility.Hidden;
    }

    // rein- und rausrutschen
    public void Reveal(bool show, double from)
    {
        if (show == shown) return;
        shown = show;
        if (show)
        {
            // nach dem rausrutschen ist das fenster Hidden, und vollbild-programme schieben sich gern darüber
            Visibility = Visibility.Visible;
            Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
        }
        var content = (FrameworkElement)Content;
        var move = content.RenderTransform as TranslateTransform;
        if (move == null) content.RenderTransform = move = new TranslateTransform();
        // ohne nachschwingen: sonst blitzt am bildschirmrand ein spalt auf
        double response = show ? 0.36 : 0.26;
        Feder.To(move, TranslateTransform.YProperty, show ? 0 : from, response);
        Feder.To(content, UIElement.OpacityProperty, show ? 1 : 0, response, 1, delegate { if (!shown) Visibility = Visibility.Hidden; });
    }
}
