// pc wrapped: zählt mit, welche programme vorne sind, was läuft und wie oft die ai was wollte.
// bleibt alles in wrapped-jjjj-mm.txt im zack-ordner, nix geht ins netz
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public static class Wrapped
{
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUT { public uint size, time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUT i);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);

    const int Step = 5;
    static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    static Dictionary<string, long> data;
    static string month;
    static string lastSong;
    static int ticks;
    static DispatcherTimer tick;

    static string FileFor(string m) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wrapped-" + m + ".txt"); }

    static Dictionary<string, long> Load(string m)
    {
        var found = new Dictionary<string, long>();
        try
        {
            if (File.Exists(FileFor(m)))
                foreach (var line in File.ReadAllLines(FileFor(m)))
                {
                    int at = line.LastIndexOf('=');
                    long n;
                    if (at > 0 && long.TryParse(line.Substring(at + 1), out n)) found[line.Substring(0, at)] = n;
                }
        }
        catch { }
        return found;
    }

    static void Save()
    {
        if (data == null) return;
        try { File.WriteAllLines(FileFor(month), data.Select(p => p.Key + "=" + p.Value).ToArray()); }
        catch { }
    }

    static void Add(string key, long n)
    {
        if (!Parts.On("wrapped")) return;
        var now = DateTime.Now.ToString("yyyy-MM");
        if (now != month) { Save(); month = now; data = Load(now); }
        long v;
        data.TryGetValue(key, out v);
        data[key] = v + n;
    }

    public static void Count(string what) { Add("zahl|" + what, 1); }

    public static void Start(Island island)
    {
        tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Step) };
        tick.Tick += delegate
        {
            try { Sample(island); }
            catch { }
            if (++ticks % (60 / Step) == 0) Save();
        };
        tick.Start();
        Application.Current.Exit += delegate { Save(); };
    }

    static void Sample(Island island)
    {
        var input = new LASTINPUT { size = 8 };
        bool away = GetLastInputInfo(ref input) && unchecked((uint)Environment.TickCount - input.time) > 180000;
        if (!away)
        {
            uint pid;
            GetWindowThreadProcessId(GetForegroundWindow(), out pid);
            using (var p = Process.GetProcessById((int)pid))
            {
                var name = p.ProcessName.ToLowerInvariant();
                // sperrbildschirm und desktop zählen nicht
                if (name != "lockapp" && name != "explorer" && name != "idle" && name != "zack") { Add("app|" + name, Step); Add("tag|" + DateTime.Now.ToString("dd"), Step); }
            }
        }
        if (Parts.On("musik") && island.NowPlaying && island.NowIsMusic && island.NowTitle != null)
        {
            var song = (island.NowTitle + " – " + island.NowArtist).Replace("=", "-").Replace("\r", "").Replace("\n", " ");
            Add("zahl|musik", Step);
            if (song != lastSong) { lastSong = song; Add("song|" + song, 1); }
        }
    }

    static string Span(long seconds)
    {
        return seconds >= 3600 ? (seconds / 3600) + " h " + (seconds % 3600 / 60) + " min" : Math.Max(0, seconds / 60) + " min";
    }

    static IEnumerable<KeyValuePair<string, long>> Top(Dictionary<string, long> d, string prefix, int count)
    {
        return d.Where(p => p.Key.StartsWith(prefix)).OrderByDescending(p => p.Value).Take(count)
            .Select(p => new KeyValuePair<string, long>(p.Key.Substring(prefix.Length), p.Value));
    }

    static long Get(Dictionary<string, long> d, string key) { long v; d.TryGetValue(key, out v); return v; }

    // ---------- karte ----------

    static Window window;

    public static void Show()
    {
        if (window != null) { window.Activate(); return; }
        Save();
        var shown = DateTime.Now.ToString("yyyy-MM");
        var d = Load(shown);
        // am monatsanfang ist noch nix da: dann den letzten monat zeigen
        var last = DateTime.Now.AddMonths(-1).ToString("yyyy-MM");
        if (d.Where(p => p.Key.StartsWith("app|")).Sum(p => p.Value) < 3600 && File.Exists(FileFor(last))) { shown = last; d = Load(last); }

        var card = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
        Action<string, double, byte, FontWeight> line = (text, size, alpha, weight) => card.Children.Add(new TextBlock
        {
            Text = text, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = new SolidColorBrush(Color.FromArgb(alpha, 255, 255, 255)),
        });
        Action<string> head = text => { line(" ", 8, 0, FontWeights.Normal); line(text, 12.5, 180, FontWeights.SemiBold); };

        var name = DateTime.ParseExact(shown, "yyyy-MM", CultureInfo.InvariantCulture).ToString("MMMM yyyy", German).ToLowerInvariant();
        line("pc wrapped", 34, 255, FontWeights.Bold);
        line(name, 15, 200, FontWeights.Normal);

        long total = d.Where(p => p.Key.StartsWith("app|")).Sum(p => p.Value);
        head("am rechner");
        line(Span(total), 30, 255, FontWeights.Bold);
        var best = Top(d, "tag|", 1).FirstOrDefault();
        if (best.Key != null) line("längster tag: der " + int.Parse(best.Key) + ". mit " + Span(best.Value), 12.5, 200, FontWeights.Normal);

        head("deine top programme");
        int i = 1;
        foreach (var a in Top(d, "app|", 5).Where(x => x.Value >= 60)) line(i++ + "  " + a.Key + "  ·  " + Span(a.Value), 15, 255, FontWeights.Normal);
        if (i == 1) line("noch nix gezählt", 15, 200, FontWeights.Normal);

        head("musik");
        line(Span(Get(d, "zahl|musik")), 22, 255, FontWeights.Bold);
        i = 1;
        foreach (var s in Top(d, "song|", 3)) line(i++ + "  " + s.Key + "  ·  " + s.Value + "×", 13, 230, FontWeights.Normal);

        head("deine ai");
        line(Get(d, "zahl|frage") + "× wollte sie was von dir", 15, 255, FontWeights.Normal);
        line(Get(d, "zahl|fertig") + "× war sie fertig", 15, 255, FontWeights.Normal);
        line(Get(d, "zahl|geparkt") + " fenster in die insel geworfen", 15, 255, FontWeights.Normal);

        var picture = new Border
        {
            Width = 400, CornerRadius = new CornerRadius(26), Child = card,
            Background = new LinearGradientBrush(Color.FromRgb(58, 24, 120), Color.FromRgb(8, 70, 110), 65),
        };

        Func<string, Brush, TextBlock> button = (text, back) => new TextBlock
        {
            Text = text, Foreground = Brushes.White, FontSize = 13.5, Background = back, Padding = new Thickness(18, 9, 18, 9),
            Margin = new Thickness(5, 0, 5, 0), Cursor = Cursors.Hand,
        };
        var copy = button("als bild kopieren", Config.Accent);
        var close = button("schließen", new SolidColorBrush(Color.FromRgb(50, 50, 54)));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 10, 0, 0) };
        row.Children.Add(copy);
        row.Children.Add(close);
        var all = new StackPanel();
        all.Children.Add(picture);
        all.Children.Add(row);

        window = new Window
        {
            Title = "pc wrapped", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen,
            FontFamily = Mac.Ui, Content = all, Topmost = true,
        };
        window.MouseLeftButtonDown += (o, e) => { if (e.ButtonState == MouseButtonState.Pressed) window.DragMove(); };
        window.KeyDown += (o, e) => { if (e.Key == Key.Escape) window.Close(); };
        window.Closed += delegate { window = null; };
        copy.MouseLeftButtonDown += (o, e) => e.Handled = true;
        close.MouseLeftButtonDown += (o, e) => e.Handled = true;
        close.MouseLeftButtonUp += delegate { window.Close(); };
        copy.MouseLeftButtonUp += delegate
        {
            try
            {
                var shot = new RenderTargetBitmap((int)picture.ActualWidth * 2, (int)picture.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen()) dc.DrawRectangle(new VisualBrush(picture), null, new Rect(0, 0, picture.ActualWidth, picture.ActualHeight));
                shot.Render(visual);
                Clipboard.SetImage(shot);
                copy.Text = "kopiert ✓";
            }
            catch { copy.Text = "ging nicht, nochmal"; }
        };
        Feder.FadeIn(all);
        window.Show();
        window.Activate();
    }
}
