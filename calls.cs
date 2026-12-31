// telefonate in der insel
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

// fragt windows-audio, welcher prozess grad wirklich vom mikro aufnimmt
public class Call
{
    public string Name;
    public string Match;   // teil vom prozessnamen
    public int Pid;        // für das logo
    public DateTime Since;

    static readonly string[][] Apps =
    {
        new[] { "whatsapp", "WhatsApp" }, new[] { "discord", "Discord" }, new[] { "teams", "Teams" }, new[] { "zoom", "Zoom" },
        new[] { "yourphone", "Smartphone-Link" }, new[] { "phoneexperiencehost", "Smartphone-Link" }, new[] { "skype", "Skype" },
        new[] { "telegram", "Telegram" }, new[] { "signal", "Signal" },
        new[] { "webex", "Webex" }, new[] { "slack", "Slack" }, new[] { "messenger", "Messenger" }, new[] { "viber", "Viber" }, new[] { "threema", "Threema" },
    };

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IDevices list); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { int A(); int B(); [PreserveSig] int GetSessionEnumerator(out ISessions s); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, out ISession s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        [PreserveSig] int GetState(out int state);
        int A(); int B(); int C(); int D(); int E(); int F(); int G(); int H(); int I(); int J();
        [PreserveSig] int GetProcessId(out uint pid);
    }

    [StructLayout(LayoutKind.Sequential)] struct BASIC { public IntPtr a, b, c, d, id, parent; }
    [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int what, ref BASIC info, int size, out int ret);

    // alle prozesse, die gerade aufnehmen
    public static List<uint> Recording()
    {
        var found = new List<uint>();
        var e = (IEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IDevices devices;
        int count;
        if (e.EnumAudioEndpoints(1, 1, out devices) != 0 || devices.GetCount(out count) != 0) return found;
        for (int d = 0; d < count; d++)
        {
            IDevice device;
            object o;
            var iid = typeof(IManager).GUID;
            ISessions sessions;
            int n;
            if (devices.Item(d, out device) != 0 || device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) continue;
            if (((IManager)o).GetSessionEnumerator(out sessions) != 0 || sessions.GetCount(out n) != 0) continue;
            for (int i = 0; i < n; i++)
            {
                ISession session;
                int state;
                uint pid;
                if (sessions.GetSession(i, out session) == 0 && session.GetState(out state) == 0 && state == 1
                    && session.GetProcessId(out pid) >= 0 && pid != 0) found.Add(pid);
            }
        }
        return found;
    }

    // whatsapp und co nehmen oft über einen unterprozess auf (webview), deshalb auch die eltern anschauen
    static string[] Known(ref uint pid)
    {
        for (int depth = 0; depth < 4 && pid > 4; depth++)
        {
            try
            {
                using (var p = Process.GetProcessById((int)pid))
                {
                    var name = p.ProcessName.ToLowerInvariant();
                    var hit = Apps.FirstOrDefault(a => name.Contains(a[0]));
                    if (hit != null) return hit;
                    var info = new BASIC();
                    int ret;
                    if (NtQueryInformationProcess(p.Handle, 0, ref info, Marshal.SizeOf(info), out ret) != 0) return null;
                    pid = (uint)info.parent.ToInt64();
                }
            }
            catch { return null; } // prozess weg oder kein zugriff
        }
        return null;
    }

    static Call running;

    // nur bekannte telefonie-apps, sonst wäre jede aufnahme ein "anruf"
    public static Call Current()
    {
        try
        {
            foreach (var recorder in Recording())
            {
                var pid = recorder;
                var hit = Known(ref pid);
                if (hit == null) continue;
                // dauer zählt ab dem moment, wo zack den anruf zum ersten mal sieht
                if (running == null || running.Match != hit[0]) running = new Call { Name = hit[1], Match = hit[0], Pid = (int)pid, Since = DateTime.Now };
                return running;
            }
        }
        catch { }
        return running = null;
    }
}

public partial class Island
{
    const double CallH = 82;
    readonly Grid callBig = new Grid();
    readonly TextBlock callTitle = new TextBlock(), callSub = new TextBlock();
    TextBlock muteGlyph;
    Call call;
    // zweite zeile im anruf, wenn nebenbei musik läuft
    readonly ImageBrush callArt = new ImageBrush { Stretch = Stretch.UniformToFill };
    readonly Grid callMusic = new Grid();
    readonly TextBlock callSong = new TextBlock(), callArtist = new TextBlock(), callPlay = Mac.Glyph("\uE769", 16, Brushes.White);
    bool withMusic;

    static readonly SolidColorBrush Green = new SolidColorBrush(Color.FromRgb(48, 209, 88));
    static readonly SolidColorBrush Red = new SolidColorBrush(Color.FromRgb(255, 69, 58));

    static Border Round(UIElement child, Brush back, Action click)
    {
        var b = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = back, Child = child, Cursor = Cursors.Hand };
        b.MouseLeftButtonUp += delegate { click(); };
        Feder.Press(b);
        return b;
    }

    void BuildCall()
    {
        callBig.Width = BigW - 2;
        callBig.Height = CallH - 2;
        callBig.HorizontalAlignment = HorizontalAlignment.Center;
        callBig.VerticalAlignment = VerticalAlignment.Top;
        callBig.Opacity = 0;
        callBig.IsHitTestVisible = false;
        Text(callTitle, 16, 255, 220);
        callTitle.FontWeight = FontWeights.SemiBold;
        Put(callBig, callTitle, 24, 18);
        Text(callSub, 13, 150, 220);
        Put(callBig, callSub, 24, 42);

        muteGlyph = Mac.Glyph("\uE720", 18, Brushes.White);
        Put(callBig, Round(muteGlyph, Gray(45), () => { Audio.MicMuted = !Audio.MicMuted; Sense.Muted = Audio.MicMuted; ShowMute(); }), 274, 18);
        Put(callBig, Round(Mac.Glyph("\uE8A7", 17, Brushes.White), Green, OpenCallApp), 328, 18);

        callMusic.Width = BigW - 2;
        callMusic.Height = 64;
        Put(callMusic, new Rectangle { Width = BigW - 48, Height = 1, Fill = Gray(45) }, 23, 0);
        Put(callMusic, new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(9), Background = callArt }, 24, 12);
        Text(callSong, 13.5, 255, 140);
        callSong.FontWeight = FontWeights.SemiBold;
        Put(callMusic, callSong, 74, 13);
        Text(callArtist, 12, 150, 140);
        Put(callMusic, callArtist, 74, 33);
        Put(callMusic, Round(callPlay, Gray(30), () => Command("toggle")), 274, 10);
        Put(callMusic, Round(Mac.Glyph("\uE893", 16, Brushes.White), Gray(30), () => Command("next")), 328, 10);
        Put(callBig, callMusic, 0, CallH - 4);

        callBig.Visibility = callMusic.Visibility = Visibility.Collapsed;
    }

    double CallHeight { get { return withMusic ? CallH + 64 : CallH; } }

    void ShowCallMusic(bool on, string song, string by, bool isPlaying)
    {
        if (on)
        {
            callSong.Text = song;
            callArtist.Text = by;
            callArt.ImageSource = art.ImageSource;
            callPlay.Text = isPlaying ? "\uE769" : "\uE768";
        }
        if (on == withMusic) return;
        withMusic = on;
        callMusic.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        callBig.Height = CallHeight - 2;
        Resize();
    }

    void ShowMute()
    {
        bool muted = Sense.Muted;
        muteGlyph.Text = muted ? "\uF781" : "\uE720";
        muteGlyph.Foreground = muted ? Red : Brushes.White;
    }

    void OpenCallApp()
    {
        if (call == null) return;
        var p = Process.GetProcesses().FirstOrDefault(x => x.ProcessName.ToLowerInvariant().Contains(call.Match) && x.MainWindowHandle != IntPtr.Zero);
        if (p == null) return;
        if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, 9);
        Native.SetForegroundWindow(p.MainWindowHandle);
    }

    // schaltet zwischen musik- und anruf-ansicht um
    void Mode(bool calling)
    {
        if ((callBig.Visibility == Visibility.Visible) == calling) return;
        Expand(false);
        Modules();
    }

    public void ShowCall(Call current)
    {
        call = current;
        Mode(true);
        var t = DateTime.Now - current.Since;
        if (t.Ticks < 0) t = TimeSpan.Zero;
        var time = t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
        callTitle.Text = current.Name;
        callSub.Text = Sprache.T("anruf läuft") + " · " + time;
        ShowMute();
    }

    void EndCall()
    {
        if (call == null) return;
        call = null;
        Audio.UnmuteIfOurs();
        Mode(false);
    }
}
