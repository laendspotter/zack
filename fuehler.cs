// fühler: fragt mikro, anrufe, kamera und lautstärke in einem eigenen thread ab.
// diese abfragen dauern unter last bis zu 100 ms. im ui-thread stand die insel so lange still
using System;
using System.Collections.Generic;
using System.Threading;

public static class Sense
{
    // was gebraucht wird, setzt die insel bei jedem tick
    public static volatile bool WantCall, WantDots, WantVolume;

    // letzter stand. die listen werden nie verändert, nur ersetzt
    public static volatile Call Call;
    public static volatile List<string> Mic = new List<string>(), Cam = new List<string>();
    public static volatile bool Muted;
    public static volatile float Volume = -1;

    static bool started;

    public static void Start()
    {
        if (started) return;
        started = true;
        new Thread(Loop) { IsBackground = true, Name = Sprache.T("fühler") }.Start();
    }

    static void Loop()
    {
        for (int n = 0; ; n++)
        {
            try
            {
                Volume = WantVolume ? Audio.Volume : -1;
                if (n % 3 == 0)
                {
                    Call = WantCall ? global::Call.Current() : null;
                    if (Call != null) Muted = Audio.MicMuted;
                    Mic = WantDots ? StatusDots.Names(global::Call.Recording) : new List<string>();
                    Cam = WantDots ? StatusDots.Names(Camera.Users) : new List<string>();
                }
            }
            catch { } // audiodienst grad weg: gleich nochmal
            Thread.Sleep(250);
        }
    }
}
