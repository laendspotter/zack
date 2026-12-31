// demo-modus zum abfilmen: zack zeigt selber, was er kann. alles private ist zugedeckt,
// die insel zeigt nur erfundene sachen, echte anrufe, titel und ai-meldungen bleiben draußen
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using WF = System.Windows.Forms;

public static class Demo
{
    public static bool Running;
    public static string Theme;  // ladescreen-theme nur für die demo, deine einstellung bleibt
    public static string Song;   // erfundener titel für die insel
    public static bool Hold;     // insel noch versteckt, erst kommt der ladescreen
}

public partial class Zack
{
    bool stopDemo;
    Window demoCaption;

    async Task Pause(int ms)
    {
        for (int t = 0; t < ms && !stopDemo; t += 50) await Task.Delay(50);
        if (stopDemo) throw new OperationCanceledException();
    }

    async Task Reveal(string theme)
    {
        if (demoCaption != null) demoCaption.Hide();
        Demo.Theme = theme;
        var intro = Intro.Show();
        if (intro != null)
        {
            intro.Ready();
            while (Intro.Running && !stopDemo) await Task.Delay(50);
        }
        Demo.Theme = null;
        await Pause(500);
    }

    static Window Layer(D2 bounds, Brush back, bool clickThrough)
    {
        var w = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true,
            AllowsTransparency = clickThrough, Background = back, Title = Sprache.T("zack demo"),
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, Width = 100, Height = 100,
        };
        var h = new WindowInteropHelper(w).EnsureHandle();
        Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80 | 0x08000000 | (clickThrough ? 0x20 : 0));
        w.Show();
        Native.SetWindowPos(h, (IntPtr)(-1), bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x10);
        return w;
    }

    static void Raise(Window w) { Native.SetWindowPos(new WindowInteropHelper(w).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);

    public async void StartDemo()
    {
        if (Demo.Running || Intro.Running) return;
        Demo.Running = true;
        stopDemo = false;
        var sheets = new List<Window>();
        var scenes = new List<Scene>();
        Window caption = null;
        DispatcherTimer keep = null;
        bool islandWas = island.Enabled;
        try
        {
            double s = Skin.Scale();
            foreach (var screen in WF.Screen.AllScreens)
            {
                var b = screen.Bounds;
                var scene = new Scene("nebel", b.Width, b.Height);
                scene.Root.LayoutTransform = new ScaleTransform(1 / s, 1 / s);
                var sheet = Layer(new D2(b.X, b.Y, b.Width, b.Height), Brushes.Black, false);
                sheet.Content = scene.Root;
                sheet.MouseDown += delegate { stopDemo = true; };
                scene.Play();
                scenes.Add(scene);
                sheets.Add(sheet);
            }

            var label = new TextBlock { FontFamily = Mac.Ui, FontSize = 40, FontWeight = FontWeights.Bold, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 560 };
            var glass = new Border
            {
                Child = label, CornerRadius = new CornerRadius(26), Padding = new Thickness(30, 16, 30, 18),
                Background = new SolidColorBrush(Color.FromArgb(200, 14, 12, 24)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            var main = WF.Screen.PrimaryScreen.Bounds;
            // unteres drittel, über dem dock und mittig: passt auch in den hochkant-ausschnitt
            caption = Layer(new D2(main.X + main.Width / 2 - (int)(320 * s), main.Y + (int)(main.Height * 0.68), (int)(640 * s), (int)(180 * s)), Brushes.Transparent, true);
            caption.Content = new Grid { Children = { glass } };
            demoCaption = caption;
            Action<string> say = text =>
            {
                label.Text = text;
                caption.Show();
                glass.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
            };

            // leiste, dock und beschriftung bleiben über dem hintergrund; esc bricht ab
            keep = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            keep.Tick += delegate
            {
                if ((GetAsyncKeyState(0x1B) & 0x8000) != 0) stopDemo = true;
                if (Intro.Running) return;
                // leiste und dock direkt unter die insel hängen. erst drüber und dann wieder drunter flackert
                var top = island.IsVisible ? new WindowInteropHelper(island).Handle : (IntPtr)(-1);
                foreach (var bar in Application.Current.Windows.OfType<SkinWindow>().ToList())
                    Native.SetWindowPos(new WindowInteropHelper(bar).Handle, top, 0, 0, 0, 0, 0x13);
                Raise(caption);
            };
            keep.Start();

            Demo.Hold = true;
            island.Hide();
            island.DemoStart();

            for (int i = 3; i > 0; i--) { say(Sprache.T("aufnahme starten … ") + i); await Pause(1000); }
            await Reveal("neon");
            Demo.Hold = false;
            island.DemoStart();
            say(Sprache.T("das ist zack"));
            await Pause(2200);

            say(Sprache.T("musik in der insel"));
            island.DemoSong("zack theme", Sprache.T("die demo band"));
            await Pause(900);
            island.Expand(true);
            say(Sprache.T("mit liedtext zum mitsingen"));
            await Pause(5500);
            island.Expand(false);
            await Pause(500);

            say(Sprache.T("deine ai zeigt, was sie macht"));
            island.Report("demo/claude", "claude", "status", Sprache.T("lese dein projekt"), 0.15);
            await Pause(1200);
            island.Report("demo/gpt", "gpt", "status", Sprache.T("schreibe tests"), -1);
            await Pause(800);
            island.Expand(true);
            foreach (var p in new[] { 0.4, 0.65, 0.9 }) { await Pause(700); island.Report("demo/claude", "claude", "status", Sprache.T("baue die app"), p); }
            await Pause(600);
            island.Report("demo/claude", "claude", "fertig", Sprache.T("build ist durch"), -1);
            await Pause(2200);
            island.Expand(false);
            island.DemoClear();

            say(Sprache.T("eine suche für alles"));
            Open();
            foreach (var word in new[] { "rech", "12*8" })
            {
                box.Clear();
                await Pause(350);
                for (int i = 1; i <= word.Length; i++) { box.Text = word.Substring(0, i); box.CaretIndex = i; await Pause(170); }
                await Pause(1500);
            }
            Dismiss();
            await Pause(300);

            foreach (var theme in new[] { "weltraum", "ozean", "sunset" }) await Reveal(theme);

            say(Sprache.T("zack: launcher + mac-look für windows"));
            await Pause(3500);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Log(ex); }
        finally
        {
            if (keep != null) keep.Stop();
            Demo.Theme = null;
            Demo.Hold = false;
            Dismiss();
            island.DemoStop(islandWas);
            foreach (var scene in scenes) scene.Stop();
            foreach (var sheet in sheets) sheet.Close();
            if (caption != null) caption.Close();
            demoCaption = null;
            Demo.Running = false;
        }
    }
}

public struct D2
{
    public int X, Y, Width, Height;
    public D2(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; }
}

public partial class Island
{
    readonly List<AiTask> parked = new List<AiTask>();

    public void DemoStart()
    {
        // echte ai-meldungen beiseitelegen, anruf und titel vergessen
        parked.Clear();
        parked.AddRange(tasks);
        tasks.Clear();
        EndCall();
        LyricsSong(null, "", 0, 0, false);
        track = "";
        art.ImageSource = null;
        Tint(null);
        Demo.Song = null;
        Enabled = true;
        Idle();
    }

    public void DemoSong(string title, string by)
    {
        Demo.Song = title;
        var cover = new DrawingGroup();
        cover.Children.Add(new GeometryDrawing(new LinearGradientBrush(Color.FromRgb(64, 156, 255), Color.FromRgb(125, 80, 235), 45), null, new RectangleGeometry(new Rect(0, 0, 100, 100))));
        cover.Children.Add(new GeometryDrawing(Brushes.White, null, Geometry.Parse("M42,24 L76,17 L76,64 A11,9 0 1 1 68,55.5 L68,33 L50,37 L50,72 A11,9 0 1 1 42,63.5 Z")));
        art.ImageSource = new DrawingImage(cover);
        Tint(Color.FromRgb(110, 170, 255));
        hasMusic = true;
        Wake();
        SetTrack(title, by, true, 42, 180);
        var words = new Lyrics();
        var lines = new[] { Sprache.T("alles geht auf zack"), Sprache.T("die insel tanzt da oben mit"), Sprache.T("ein klick und du bist da"), Sprache.T("zack, zack, alles klar"), Sprache.T("dein desktop, dein vibe"), Sprache.T("und los geht die show") };
        for (int i = 0; i < lines.Length; i++) { words.Lines.Add(lines[i]); words.Times.Add(41.5 + i * 1.3); }
        lyricsCache[title + "|" + by + "|180"] = words;
        LyricsSong(title, by, 180, 42, true);
        if (!IsVisible || leaving) Appear();
        Raise();
    }

    public void DemoClear()
    {
        tasks.Clear();
        Demo.Song = null;
        LyricsSong(null, null, 0, 0, false);
        track = "";
        art.ImageSource = null;
        Tint(null);
        var later = AiChanged();
    }

    // vom Refresh während der demo: nix echtes lesen
    void DemoRefresh()
    {
        hasMusic = Demo.Song != null;
        if (ShowAi()) return;
        if (Demo.Song == null) { Idle(); return; }
        Wake();
        if (!IsVisible || leaving) Appear();
        Raise();
    }

    public void DemoStop(bool enabledBefore)
    {
        Demo.Song = null;
        LyricsSong(null, null, 0, 0, false);
        Expand(false);
        tasks.Clear();
        tasks.AddRange(parked);
        parked.Clear();
        LeaveAi();
        track = "";
        art.ImageSource = null;
        Tint(null);
        Enabled = enabledBefore;
        var later = AiChanged();
    }
}
