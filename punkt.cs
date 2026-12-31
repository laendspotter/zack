// statuspunkt wie am iphone: orange = mikro, grün = kamera.
// die registry (ConsentStore) pflegt windows nicht mehr, deshalb direkt fragen: mikro bei windows-audio, kamera bei media foundation.
// bildschirmaufnahme verrät windows ohne adminrechte niemandem, deshalb gibts dafür keinen punkt
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

// der punkt sitzt rechts in der insel. ist die insel weg (maximiert, vollbild, aus), übernimmt ein kleines eigenes fenster oben in der mitte
public partial class Island
{
    static Border thePill;
    static double dotSide, wanted; // platz pro seite, und wie breit die pille ohne punkt wäre
    readonly StackPanel dotRow = new StackPanel
    {
        Orientation = Orientation.Horizontal, Background = Brushes.Transparent,
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
    };
    StatusDots loose;
    string dotsShown = "";
    readonly DateTime[] dotSeen = new DateTime[2];
    readonly List<string>[] dotUsers = { new List<string>(), new List<string>() };

    void BuildDots(Grid layers)
    {
        thePill = pill;
        wanted = pill.Width;
        layers.Children.Add(dotRow);
        pill.SizeChanged += delegate { PlaceDots(); };
    }

    // in jeder größe an seinem platz: klein mittig, aufgeklappt oben in der ecke, mini im balken
    void PlaceDots()
    {
        double h = pill.ActualHeight;
        bool big = h > SmallH + 4;
        double size = h < 14 ? 4 : 8;
        foreach (Ellipse dot in dotRow.Children) dot.Width = dot.Height = size;
        dotRow.Margin = new Thickness(0, big ? 9 : Math.Max(0, (h - 2 - size) / 2), big ? 18 : h < 14 ? 6 : 10, 0);
    }

    void StartDots()
    {
        loose = new StatusDots();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        int tick = 0;
        timer.Tick += delegate
        {
            if (tick++ % 4 == 0 && !Moving) CheckDots(); // nachschauen einmal pro sekunde
            // nur zeigen, wenn die insel selber nicht zu sehen ist
            bool alone = dotsShown != "" && (!IsVisible || leaving);
            if (alone != loose.IsVisible) { if (alone) { Feder.FadeIn((UIElement)loose.Content); loose.Show(); } else loose.Hide(); }
        };
        timer.Start();
    }

    void CheckDots()
    {
        Sense.WantDots = Parts.On("punkt");
        var users = new[] { Sense.Mic, Sense.Cam }; // der fühler fragt im hintergrund nach
        for (int i = 0; i < users.Length; i++)
        {
            var now = Sense.WantDots ? users[i] : new List<string>();
            // kurze aussetzer überbrücken, sonst flackert der punkt
            if (now.Count > 0) { dotUsers[i] = now; dotSeen[i] = DateTime.Now; }
            else if (!Parts.On("punkt") || (DateTime.Now - dotSeen[i]).TotalSeconds > 2) dotUsers[i] = now;
        }
        var text = string.Join("\n", dotUsers.Select((u, i) => u.Count == 0 ? null : StatusDots.Kinds[i] + ": " + string.Join(", ", u)).Where(x => x != null));
        if (text == dotsShown) return;
        dotsShown = text;
        var on = Enumerable.Range(0, 2).Where(i => dotUsers[i].Count > 0).ToList();
        StatusDots.Fill(dotRow, on);
        loose.Set(on, text);
        dotRow.ToolTip = text == "" ? null : text;
        double side = on.Count * 12;
        if (side != dotSide) { dotSide = side; Animate(pill, WidthProperty, wanted, 320); aiDrawn = null; Fit(); if (aiShown) DrawAi(); }
        PlaceDots();
    }
}

public class StatusDots : Window
{
    public static readonly string[] Kinds = { "mikro", "kamera" };
    static readonly Color[] Fills = { Color.FromRgb(255, 159, 10), Color.FromRgb(48, 209, 88) };

    readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal };
    readonly Border back = new Border { Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.FromRgb(8, 8, 8)), Padding = new Thickness(5, 0, 5, 0) };

    public StatusDots()
    {
        Title = Sprache.T("zack punkt");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        back.Child = dots;
        Content = back;
        Top = 0;
        SizeChanged += delegate { Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2; };
        Guard.Keep(this);
        SourceInitialized += delegate
        {
            // nie den fokus klauen und nicht in alt+tab auftauchen
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80);
        };
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int index, int value);

    public static void Fill(Panel row, List<int> kinds)
    {
        row.Children.Clear();
        foreach (var i in kinds)
            row.Children.Add(new Ellipse
            {
                Width = 8, Height = 8, Fill = new SolidColorBrush(Fills[i]),
                Margin = new Thickness(row.Children.Count == 0 ? 0 : 4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            });
    }

    public void Set(List<int> kinds, string tip)
    {
        Fill(dots, kinds);
        back.ToolTip = tip;
    }

    public static List<string> Names(Func<List<uint>> ask)
    {
        var found = new List<string>();
        try
        {
            foreach (var pid in ask().Distinct())
            {
                try { using (var p = Process.GetProcessById((int)pid)) found.Add(p.ProcessName); }
                catch { } // prozess grad beendet
            }
        }
        catch { } // grad kein audiogerät o. ä.: nächste sekunde nochmal
        return found.Distinct().ToList();
    }
}

// windows meldet von selbst, sobald sich an einer kamera was tut
public static class Camera
{
    [ComImport, Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ICallback { [PreserveSig] int OnActivitiesReport(IReport report); }
    [ComImport, Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IReport { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetActivityReport(uint i, out IDeviceReport r); }
    [ComImport, Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDeviceReport
    {
        int GetFriendlyName();
        [PreserveSig] int GetSymbolicLink([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder link, uint size, out uint written);
        [PreserveSig] int GetProcessCount(out uint n);
        [PreserveSig] int GetProcessActivity(uint i, out IProcessActivity a);
    }
    [ComImport, Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IProcessActivity { [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int GetStreamingState(out bool on); }
    [ComImport, Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMonitor { [PreserveSig] int Start(); [PreserveSig] int Stop(); }

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfsensorgroup.dll")] static extern int MFCreateSensorActivityMonitor(ICallback callback, out IMonitor monitor);

    class Listener : ICallback
    {
        // pro kamera: wer sie grad streamt
        readonly Dictionary<string, List<uint>> cameras = new Dictionary<string, List<uint>>();

        public int OnActivitiesReport(IReport report)
        {
            uint count;
            if (report.GetCount(out count) != 0) return 0;
            lock (cameras)
            {
                for (uint i = 0; i < count; i++)
                {
                    IDeviceReport device;
                    uint n;
                    if (report.GetActivityReport(i, out device) != 0 || device.GetProcessCount(out n) != 0) continue;
                    var link = new StringBuilder(1024);
                    uint written;
                    if (device.GetSymbolicLink(link, 1024, out written) != 0) continue;
                    var on = new List<uint>();
                    for (uint j = 0; j < n; j++)
                    {
                        IProcessActivity a;
                        uint pid;
                        bool streaming;
                        if (device.GetProcessActivity(j, out a) == 0 && a.GetStreamingState(out streaming) == 0 && streaming && a.GetProcessId(out pid) == 0) on.Add(pid);
                    }
                    cameras[link.ToString()] = on;
                }
            }
            return 0;
        }

        public List<uint> Users() { lock (cameras) return cameras.Values.SelectMany(x => x).ToList(); }
    }

    static Listener listener;
    static IMonitor monitor; // muss festgehalten werden, sonst kommen keine meldungen mehr

    public static List<uint> Users()
    {
        if (listener == null)
        {
            listener = new Listener();
            MFStartup(0x20070, 0);
            if (MFCreateSensorActivityMonitor(listener, out monitor) == 0) monitor.Start();
        }
        return listener.Users();
    }
}
