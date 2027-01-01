// kurzer popup, wenn kopfhörer oder controller sich verbinden, mit akkustand wenn das gerät ihn verrät
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class Devices
{
    public static Action<string> Note; // kommt vom hintergrund-thread
    public static volatile Dictionary<string, int> Last = new Dictionary<string, int>(); // fürs akku-widget
    static Thread worker;

    public static void Start()
    {
        if (worker != null) return;
        worker = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        worker.Start();
    }

    static void Run()
    {
        Dictionary<string, int> before = null;
        var low = new HashSet<string>();
        while (true)
        {
            try
            {
                bool tell = Parts.On("geraete");
                if (tell || Widgets.Shown("akku"))
                {
                    var now = Bluetooth();
                    Controllers(now);
                    Last = now;
                    foreach (var d in now)
                    {
                        bool fresh = before != null && !before.ContainsKey(d.Key);
                        bool empty = d.Value >= 0 && d.Value <= 15 && low.Add(d.Key);
                        if (tell && (fresh || empty) && Note != null)
                            Note(d.Key + (d.Value >= 0 ? " · " + d.Value + " %" : Sprache.T(" verbunden")));
                        if (d.Value > 20) low.Remove(d.Key);
                    }
                    before = now;
                }
                else before = null;
            }
            catch { }
            Thread.Sleep(5000);
        }
    }

    // ---------- bluetooth ----------

    [StructLayout(LayoutKind.Sequential)] struct DEVINFO { public int size; public Guid cls; public int inst; public IntPtr reserved; }
    [StructLayout(LayoutKind.Sequential)] struct KEY { public Guid fmt; public int pid; }
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevs(IntPtr cls, string enumerator, IntPtr hwnd, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref DEVINFO info);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref DEVINFO info, ref KEY key, out int type, byte[] buffer, int size, out int needed, int flags);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    static readonly KEY Name = new KEY { fmt = new Guid("b725f130-47ef-101a-a5f1-02608c9eebac"), pid = 10 };
    static readonly KEY Connected = new KEY { fmt = new Guid("83da6326-97a6-4088-9453-a1923f573b29"), pid = 15 };
    static readonly KEY Battery = new KEY { fmt = new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), pid = 2 };
    static readonly KEY Container = new KEY { fmt = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), pid = 2 };

    static byte[] Read(IntPtr set, ref DEVINFO info, KEY key)
    {
        int type, needed;
        var buffer = new byte[512];
        return SetupDiGetDevicePropertyW(set, ref info, ref key, out type, buffer, buffer.Length, out needed, 0) ? buffer.Take(needed).ToArray() : null;
    }

    // ein gerät besteht aus mehreren einträgen: name, verbunden und akku über die container-id zusammensetzen
    static Dictionary<string, int> Bluetooth()
    {
        var names = new Dictionary<Guid, string>();
        var battery = new Dictionary<Guid, int>();
        var on = new HashSet<Guid>();
        foreach (var bus in new[] { "BTHENUM", "BTHLE" })
        {
            var set = SetupDiGetClassDevs(IntPtr.Zero, bus, IntPtr.Zero, 0x2 | 0x4); // nur vorhandene, alle klassen
            if (set == (IntPtr)(-1)) continue;
            var info = new DEVINFO { size = Marshal.SizeOf(typeof(DEVINFO)) };
            for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref info); i++)
            {
                var c = Read(set, ref info, Container);
                if (c == null || c.Length != 16) continue;
                var id = new Guid(c);
                var level = Read(set, ref info, Battery);
                if (level != null && level.Length > 0 && level[0] <= 100) battery[id] = level[0];
                var connected = Read(set, ref info, Connected);
                if (connected == null) continue; // nur der haupteintrag weiß das, der hat auch den richtigen namen
                var name = Read(set, ref info, Name);
                if (name != null) names[id] = Encoding.Unicode.GetString(name).TrimEnd('\0');
                if (connected.Length > 0 && connected[0] != 0) on.Add(id);
            }
            SetupDiDestroyDeviceInfoList(set);
        }
        var found = new Dictionary<string, int>();
        foreach (var id in on.Where(names.ContainsKey))
            found[names[id]] = battery.ContainsKey(id) ? battery[id] : -1;
        return found;
    }

    // ---------- controller ----------

    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte Type, Level; }
    [DllImport("xinput1_4.dll")] static extern int XInputGetBatteryInformation(int user, byte device, out POWER power);

    static void Controllers(Dictionary<string, int> found)
    {
        for (int i = 0; i < 4; i++)
        {
            POWER p;
            if (XInputGetBatteryInformation(i, 0, out p) != 0 || p.Type < 2 || p.Type == 0xFF) continue; // 1 = kabel
            // xbox meldet nur vier stufen
            found["controller " + (i + 1)] = p.Level == 0 ? 10 : p.Level == 1 ? 35 : p.Level == 2 ? 65 : 100;
        }
    }
}
