// pc-werte in der aufgeklappten insel: cpu, ram, gpu-temperatur und ping. standardmäßig aus.
// gemessen wird nur, während man draufschaut. der ping geht an 1.1.1.1
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

public static class Vitals
{
    [StructLayout(LayoutKind.Sequential)]
    class MemoryStatus
    {
        public uint Length = 64, Load;
        public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirtual, AvailVirtual, AvailExtended;
    }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MemoryStatus m);
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    static long lastIdle, lastTotal;
    static int cpu;
    static DateTime cpuAt = DateTime.MinValue, restAt = DateTime.MinValue;

    public static int Cpu()
    {
        if ((DateTime.Now - cpuAt).TotalSeconds < 2) return cpu;
        cpuAt = DateTime.Now;
        long idle, kernel, user;
        if (!GetSystemTimes(out idle, out kernel, out user)) return cpu;
        long total = kernel + user; // kernel enthält idle schon
        if (lastTotal > 0 && total > lastTotal) cpu = (int)Math.Round(100.0 * (1 - (idle - lastIdle) / (double)(total - lastTotal)));
        lastIdle = idle;
        lastTotal = total;
        return cpu;
    }

    static int ram;
    static volatile int gpu = -1, ping = -1;
    static int busy;

    public class Value { public string Text; public bool Bad; }

    public static List<Value> Read()
    {
        if ((DateTime.Now - restAt).TotalSeconds >= 3)
        {
            restAt = DateTime.Now;
            var m = new MemoryStatus();
            if (GlobalMemoryStatusEx(m)) ram = (int)m.Load;
            // nvidia-smi und ping dauern: nicht auf dem ui-thread
            if (Interlocked.Exchange(ref busy, 1) == 0)
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { gpu = Gpu(); ping = Ping(); }
                    finally { Interlocked.Exchange(ref busy, 0); }
                });
        }
        int c = Cpu();
        var found = new List<Value>();
        found.Add(new Value { Text = "cpu " + c + " %", Bad = c > 90 });
        found.Add(new Value { Text = "ram " + ram + " %", Bad = ram > 90 });
        if (gpu >= 0) found.Add(new Value { Text = "gpu " + gpu + "°", Bad = gpu > 83 });
        found.Add(new Value { Text = ping < 0 ? "ping –" : "ping " + ping + " ms", Bad = ping > 100 });
        return found;
    }

    // nur nvidia. andere karten verraten die temperatur nicht ohne zusatzprogramm
    static int Gpu()
    {
        try
        {
            var exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            if (!File.Exists(exe)) return -1;
            using (var p = Process.Start(new ProcessStartInfo(exe, "--query-gpu=temperature.gpu --format=csv,noheader,nounits") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true }))
            {
                var line = p.StandardOutput.ReadLine();
                p.WaitForExit(2000);
                int t;
                return int.TryParse((line ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out t) ? t : -1;
            }
        }
        catch { return -1; }
    }

    static int Ping()
    {
        try
        {
            using (var p = new Ping())
            {
                var reply = p.Send("1.1.1.1", 1000);
                return reply.Status == IPStatus.Success ? (int)reply.RoundtripTime : -1;
            }
        }
        catch { return -1; }
    }
}
