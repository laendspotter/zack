// selbst-update: ist auf github was neues, holt update.ps1 es, baut und startet zack neu
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public static class SelbstUpdate
{
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public int Size; public uint Tick; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref INPUT info);

    // so lange hat keiner maus oder tastatur angefasst
    public static uint IdleMs
    {
        get
        {
            var last = new INPUT { Size = 8 };
            return GetLastInputInfo(ref last) ? (uint)Environment.TickCount - last.Tick : 0;
        }
    }

    static readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
    static string Folder { get { return AppDomain.CurrentDomain.BaseDirectory; } }
    static DateTime next = DateTime.Now.AddMinutes(1);
    static volatile bool waiting, busy;

    public static void Start()
    {
        timer.Tick += delegate { Check(); };
        timer.Start();
    }

    static void Check()
    {
        if (busy || Config.Get("auto-update", "an") != "an" || !Directory.Exists(Path.Combine(Folder, ".git"))) return;
        // neues liegt bereit: nur neu starten, wenn grad keiner was macht
        if (waiting)
        {
            if (IdleMs < 180000) return;
            if (Island.Fullscreen(WF.Screen.PrimaryScreen)) return;
            busy = true;
            try
            {
                Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(Folder, "update.ps1") + "\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Folder });
            }
            catch { busy = false; }
            return;
        }
        if (DateTime.Now < next) return;
        next = DateTime.Now.AddMinutes(30);
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            // eigene, ungesicherte änderungen am code: finger weg
            if (Git("fetch --quiet") == null || Git("status --porcelain --untracked-files=no") != "") return;
            var behind = Git("rev-list --count HEAD..@{u}");
            waiting = behind != null && behind != "0";
        });
    }

    // null = ging nicht (kein git, offline …)
    static string Git(string args)
    {
        try
        {
            var info = new ProcessStartInfo("git", args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, WorkingDirectory = Folder };
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0"; // nie nach passwort fragen
            using (var p = Process.Start(info))
            {
                var text = p.StandardOutput.ReadToEnd().Trim();
                if (!p.WaitForExit(60000)) return null;
                return p.ExitCode == 0 ? text : null;
            }
        }
        catch { return null; }
    }
}
