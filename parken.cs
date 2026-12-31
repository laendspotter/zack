// fenster an der insel loslassen = geparkt. es wird nur minimiert (nie versteckt), damit nix verloren geht,
// und kommt per klick in der karte rechts neben der insel an seinen alten platz zurück
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public static class Win
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    // nicht in alt+tab, klaut nie den fokus
    public static void NoFocus(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000); }
}

public static class Parking
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct PLACEMENT { public int length, flags, showCmd; public POINT min, max; public RECT normal; }

    delegate void WinEvent(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr mod, WinEvent proc, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACEMENT p);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref PLACEMENT p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    public class Item
    {
        public IntPtr Window;
        public string Title;
        internal object Place;
        internal DateTime At;
    }

    public static readonly List<Item> All = new List<Item>();
    public static Action<string> Note;

    static WinEvent keep; // sonst räumt der speicher den rückruf weg
    static IntPtr moving;
    static PLACEMENT before;
    static RECT start;
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    static double scale = 1;

    public static void Start(double dpiScale)
    {
        scale = dpiScale;
        keep = Event;
        SetWinEventHook(0x000A, 0x000B, IntPtr.Zero, keep, 0, 0, 0); // fenster wird verschoben: anfang und ende
    }

    static bool AtIsland()
    {
        var p = WF.Cursor.Position;
        var b = WF.Screen.PrimaryScreen.Bounds;
        return Math.Abs(p.X - (b.Left + b.Width / 2)) < 130 * scale && p.Y >= b.Top && p.Y < b.Top + 44 * scale;
    }

    static void Event(IntPtr hook, uint ev, IntPtr h, int idObject, int idChild, uint thread, uint time)
    {
        if (h == IntPtr.Zero || idObject != 0) return;
        if (ev == 0x000A)
        {
            moving = IntPtr.Zero;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            RECT r;
            if (!Parts.On("parken") || pid == Process.GetCurrentProcess().Id || !GetWindowRect(h, out r)) return;
            start = r;
            before = new PLACEMENT { length = Marshal.SizeOf(typeof(PLACEMENT)) };
            if (!GetWindowPlacement(h, ref before)) return;
            moving = h;
            return;
        }
        if (h != moving) return;
        moving = IntPtr.Zero;
        if (!AtIsland()) return;
        var place = before;
        var was = start;
        // windows maximiert beim loslassen oben erst noch: kurz warten
        var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        later.Tick += delegate
        {
            later.Stop();
            if (!Moved(h, was, place)) return;
            var title = new StringBuilder(200);
            GetWindowText(h, title, 200);
            All.RemoveAll(i => i.Window == h);
            All.Insert(0, new Item { Window = h, Title = title.Length == 0 ? Sprache.T("fenster") : title.ToString(), Place = place, At = DateTime.Now });
            ShowWindow(h, 6);
            Wrapped.Count("geparkt");
            if (Note != null) Note(Sprache.T("fenster geparkt"));
        };
        later.Start();
    }

    // verschoben oder nur die größe geändert? die mausposition beim start taugt dafür nicht, die ist da
    // schon weitergerutscht. verschieben lässt die größe gleich (oder windows maximiert / stellt die alte her)
    static bool Moved(IntPtr h, RECT was, PLACEMENT place)
    {
        RECT now;
        if (IsZoomed(h)) return true;
        if (!GetWindowRect(h, out now)) return false;
        return SameSize(now, was) || SameSize(now, place.normal);
    }

    static bool SameSize(RECT a, RECT b) { return Math.Abs((a.r - a.l) - (b.r - b.l)) < 3 && Math.Abs((a.b - a.t) - (b.b - b.t)) < 3; }

    // zugemacht oder anders zurückgeholt: aus der liste
    public static void Prune()
    {
        All.RemoveAll(i => !IsWindow(i.Window) || ((DateTime.Now - i.At).TotalSeconds > 2 && !IsIconic(i.Window)));
    }

    public static void Restore(Item item)
    {
        All.Remove(item);
        var p = (PLACEMENT)item.Place;
        if (p.showCmd == 2) p.showCmd = 1;
        SetWindowPlacement(item.Window, ref p);
        // nach dem maximieren-beim-ablegen behält windows sonst die stelle oben an der insel: selber hinsetzen.
        // die gemerkte lage zählt ab dem freien bereich, nicht ab der bildschirmecke
        if (p.showCmd == 1)
        {
            var n = p.normal;
            var screen = WF.Screen.FromRectangle(new System.Drawing.Rectangle(n.l, n.t, n.r - n.l, n.b - n.t));
            SetWindowPos(item.Window, IntPtr.Zero, n.l + screen.WorkingArea.Left - screen.Bounds.Left, n.t + screen.WorkingArea.Top - screen.Bounds.Top, n.r - n.l, n.b - n.t, 0x14);
        }
        SetForegroundWindow(item.Window);
    }
}
