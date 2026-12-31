// offene fenster: für die suche (hinspringen) und für zackctl fenster
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Windows.Media;

public class OpenWindow
{
    public IntPtr Handle;
    public string Title, Process = "", Path;
}

public partial class Zack
{
    public static List<OpenWindow> OpenWindows()
    {
        var list = new List<OpenWindow>();
        int me = System.Diagnostics.Process.GetCurrentProcess().Id;
        Native.EnumWindows((h, l) =>
        {
            if (!Native.IsWindowVisible(h) || (Native.GetWindowLong(h, -20) & 0x80) != 0) return true;
            int cloaked;
            if (Native.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            var title = new StringBuilder(200);
            Native.GetWindowText(h, title, 200);
            uint pid;
            Native.GetWindowThreadProcessId(h, out pid);
            if (title.Length == 0 || pid == me) return true;
            var w = new OpenWindow { Handle = h, Title = title.ToString() };
            try
            {
                using (var p = System.Diagnostics.Process.GetProcessById((int)pid))
                {
                    w.Process = p.ProcessName;
                    w.Path = p.MainModule.FileName; // bei admin-programmen verboten, dann ohne icon
                }
            }
            catch { }
            list.Add(w);
            return true;
        }, IntPtr.Zero);
        return list;
    }

    // nur echte treffer (wortanfang oder teil). der bonus stellt "hinspringen" vor "neu starten"
    static int WindowScore(Entry w, string q)
    {
        if (q.Length < 2) return 0;
        int best = Math.Max(Score(w.Id.Substring(4), q), Score(w.Name, q));
        return best >= 50 ? best + 25 : 0;
    }

    ImageSource WindowIcon(Entry w)
    {
        if (w.Target == null) return null;
        ImageSource img;
        if (!icons.TryGetValue("win:" + w.Target, out img))
            icons["win:" + w.Target] = img = Icons.For(w.Id.Substring(4), w.Id, () => ShellIcon(w.Target, 128));
        return img;
    }

    static void SwitchTo(IntPtr h)
    {
        if (Native.IsIconic(h)) Native.ShowWindow(h, 9);
        Native.SetForegroundWindow(h);
    }
}
