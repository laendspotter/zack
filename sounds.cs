// xp-sounds für start, anmelden, abmelden und herunterfahren. windows 11 spielt die selber nicht mehr, also macht es zack.
// an mit xp-sounds=an in einstellungen.txt (braucht das sound-pack in windows\media\winxp)
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Media;
using System.Windows;

public static class XpSounds
{
    // liegt nach dem herunterfahren da: der nächste start ist dann ein "hochfahren" und kein bloßes anmelden
    static readonly string flag = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "war-aus");

    static bool On { get { return Config.Get("xp-sounds", "aus") == "an"; } }

    static void Play(string name, bool wait)
    {
        try
        {
            var file = Environment.ExpandEnvironmentVariables(@"%WINDIR%\Media\WinXP\Windows XP " + name + ".wav");
            if (!File.Exists(file)) return;
            var player = new SoundPlayer(file);
            if (wait) player.PlaySync(); else player.Play();
        }
        catch { } // ohne ton gehts auch
    }

    // frisch angemeldet = der explorer läuft erst seit kurzem. von hand neu gestartetes zack bleibt still
    static bool FreshLogin()
    {
        try
        {
            int session = Process.GetCurrentProcess().SessionId;
            var shell = Process.GetProcessesByName("explorer").Where(p => p.SessionId == session).Select(p => p.StartTime).ToList();
            return shell.Count > 0 && DateTime.Now - shell.Min() < TimeSpan.FromMinutes(2);
        }
        catch { return false; }
    }

    // ton am ende des ladescreens: nach dem hochfahren "startup", sonst "logon", ohne xp-pack der windows-ton
    public static void Welcome()
    {
        bool booted = File.Exists(flag);
        try { File.Delete(flag); }
        catch { }
        var name = booted ? "Startup" : "Logon Sound";
        if (File.Exists(Environment.ExpandEnvironmentVariables(@"%WINDIR%\Media\WinXP\Windows XP " + name + ".wav"))) Play(name, false);
        else SystemSounds.Asterisk.Play();
    }

    public static void Hello()
    {
        // spielt der ladescreen seinen ton, dann nicht doppelt
        if (!On || (Intro.Running && Config.Get("intro-ton", "an") == "an")) return;
        bool booted = File.Exists(flag);
        try { File.Delete(flag); }
        catch { }
        if (booted) Play("Startup", false);
        else if (FreshLogin()) Play("Logon Sound", false);
    }

    // windows wartet ein paar sekunden, deshalb hier bis zum ende abspielen
    public static void Bye(ReasonSessionEnding why)
    {
        if (!On) return;
        bool off = why == ReasonSessionEnding.Shutdown;
        if (off)
        {
            try { File.WriteAllText(flag, ""); }
            catch { }
        }
        Play(off ? "Shutdown" : "Logoff Sound", true);
    }
}
