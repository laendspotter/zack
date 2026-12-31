// zwei ais auf einem pc: datei-ampel, staffelstab, fragen beim zocken und "musik leiser" als signal
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using IOPath = System.IO.Path;

public partial class Island
{
    // ---------- ampel: wer gerade eine datei ändert, hat sie bis zum ende seines auftrags ----------

    class Lock { public string Key, Who; public DateTime Seen; }
    readonly Dictionary<string, Lock> locks = new Dictionary<string, Lock>(StringComparer.OrdinalIgnoreCase);

    // null = frei und jetzt deine. sonst: wer sie hat (dann wird keine der dateien gesperrt)
    public string TryLock(string key, string who, string[] files, out string file)
    {
        foreach (var old in locks.Where(l => DateTime.Now - l.Value.Seen > TimeSpan.FromMinutes(10)).Select(l => l.Key).ToArray()) locks.Remove(old);
        foreach (var f in files)
        {
            Lock l;
            if (locks.TryGetValue(f, out l) && l.Key != key) { file = f; return l.Who; }
        }
        foreach (var f in files) locks[f] = new Lock { Key = key, Who = who, Seen = DateTime.Now };
        file = null;
        return null;
    }

    public void StillThere(string key)
    {
        foreach (var l in locks.Values) if (l.Key == key) l.Seen = DateTime.Now;
    }

    public void Release(string key)
    {
        foreach (var f in locks.Where(l => l.Value.Key == key).Select(l => l.Key).ToArray()) locks.Remove(f);
    }

    public void Waiting(string key, string file, string holder)
    {
        var t = FindTask(key);
        if (t == null) return;
        t.Detail = Sprache.T("wartet: ") + IOPath.GetFileName(file) + Sprache.T(" ist bei ") + holder;
        var later = AiChanged();
    }

    // ---------- staffelstab: nur auf klick ----------

    class Work { public string Prompt = "", Folder = ""; public readonly List<string> Files = new List<string>(); }
    readonly Dictionary<string, Work> work = new Dictionary<string, Work>();

    public void Remember(string key, string prompt, string folder, string[] files)
    {
        Work w;
        if (!work.TryGetValue(key, out w)) work[key] = w = new Work();
        if (prompt != "") w.Prompt = prompt;
        if (folder != "") w.Folder = folder;
        foreach (var f in files)
            if (!w.Files.Contains(f)) { w.Files.Add(f); if (w.Files.Count > 30) w.Files.RemoveAt(0); }
    }

    static bool IsClaude(string who) { return who.StartsWith("claude", StringComparison.OrdinalIgnoreCase); }
    static bool IsGpt(string who) { return who.StartsWith("gpt", StringComparison.OrdinalIgnoreCase) || who.StartsWith("codex", StringComparison.OrdinalIgnoreCase); }
    static string Partner(string who) { return IsClaude(who) ? "codex" : IsGpt(who) ? "claude" : null; }

    void HandOver(AiTask from)
    {
        Work w;
        if (!work.TryGetValue(from.Key, out w)) w = new Work();
        var message = Sprache.T("staffelstab von ") + from.Who + Sprache.T(": übernimm die aufgabe.\n")
            + (w.Prompt != "" ? Sprache.T("auftrag: ") + w.Prompt + "\n" : "")
            + (w.Folder != "" ? Sprache.T("ordner: ") + w.Folder + "\n" : "")
            + (w.Files.Count > 0 ? Sprache.T("geänderte dateien:\n") + string.Join("\n", w.Files.ToArray()) + "\n" : "")
            + Sprache.T("letzter stand: ") + from.Text + (from.Detail != "" ? " (" + from.Detail + ")" : "") + "\n"
            + Sprache.T("prüf die dateien selbst, bevor du weitermachst.");
        bool copied = true;
        try { Clipboard.SetText(message); }
        catch { copied = false; } // zwischenablage belegt

        bool toCodex = IsClaude(from.Who);
        var to = tasks.Where(t => t.State != "fertig" && (toCodex ? IsGpt(t.Who) : IsClaude(t.Who))).OrderByDescending(t => t.Seen).FirstOrDefault();
        if (to == null && !copied) { from.Detail = Sprache.T("übergabe ging nicht, klick nochmal"); var again = AiChanged(); return; }
        Release(from.Key);
        if (to != null) SetNote(to.Key, message);
        from.Detail = to != null ? "an " + to.Who + Sprache.T(" übergeben") : Sprache.T("kopiert: bei ") + Partner(from.Who) + Sprache.T(" mit strg+v einfügen");
        Stop(from, true); // nicht zu zweit an derselben sache
    }

    // ---------- gaming: bei vollbild ein punkt oben, antworten mit strg+alt ----------

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);

    Window dot;
    IntPtr dotHandle;
    readonly TextBlock dotText = new TextBlock { Foreground = Brushes.White, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 620 };
    int keysFor, keys; // frage und anzahl der belegten tasten

    void BuildDot()
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Ellipse { Width = 9, Height = 9, Margin = new Thickness(0, 0, 8, 0), Fill = new SolidColorBrush(Color.FromRgb(255, 159, 10)) });
        line.Children.Add(dotText);
        dot = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
            Topmost = true, ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, FontFamily = Mac.Ui,
            Content = new Border { Background = Gray(8), CornerRadius = new CornerRadius(13), Padding = new Thickness(12, 5, 14, 6), Child = line },
        };
        dotHandle = new WindowInteropHelper(dot).EnsureHandle();
        SetWindowLong(dotHandle, -20, GetWindowLong(dotHandle, -20) | 0x80 | 0x20 | 0x08000000); // klicks gehen durchs spiel
        dot.SizeChanged += delegate { dot.Left = (SystemParameters.PrimaryScreenWidth - dot.ActualWidth) / 2; dot.Top = DotTop; };
        HwndSource.FromHwnd(dotHandle).AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
        {
            if (msg != 0x0312) return IntPtr.Zero;
            handled = true;
            int n = wp.ToInt32() % 100;
            var t = tasks.FirstOrDefault(x => x.Question == keysFor && x.Choices != null);
            if (t != null && n < t.Choices.Length) { Choose(t, t.Choices[n]); UpdateDot(); }
            return IntPtr.Zero;
        });
    }

    // die tasten gehören uns nur, solange eine frage offen ist
    void Keys(int question, int count)
    {
        if (question == keysFor && count == keys) return;
        for (int i = 0; i < keys; i++) { UnregisterHotKey(dotHandle, 100 + i); UnregisterHotKey(dotHandle, 200 + i); }
        keysFor = question;
        keys = count;
        for (int i = 0; i < count; i++)
        {
            RegisterHotKey(dotHandle, 100 + i, 0x4003, (uint)(0x61 + i));     // strg+alt+numpad 1-4
            RegisterHotKey(dotHandle, 200 + i, 0x4007, (uint)(0x31 + i));     // strg+alt+shift+1-4 (ohne shift wäre es altgr)
        }
    }

    // "immer sichtbar": die insel ist auch im vollbild da, der hinweis gehört darunter statt drauf
    double DotTop { get { return Always && IsVisible ? rest + TopGap + heightTarget + 6 : 6; } }

    void UpdateDot()
    {
        var ask = enabled && !Demo.Running && Parts.On("ki")
            ? tasks.Where(t => t.State == "frage").OrderByDescending(t => t.Choices != null).ThenByDescending(t => t.Seen).FirstOrDefault() : null;
        if (ask == null && dot == null) return;
        if (dot == null) BuildDot();
        Keys(ask == null ? 0 : ask.Question, ask == null || ask.Choices == null ? 0 : ask.Choices.Length);
        if (ask == null || !Fullscreen()) { if (dot.IsVisible) dot.Hide(); return; }
        dotText.Text = ask.Who + ": " + ask.Text + (ask.Choices == null ? ""
            : "    strg+alt+numpad  " + string.Join("  ·  ", ask.Choices.Select((c, i) => (i + 1) + " " + c).ToArray()));
        dot.Top = DotTop;
        if (!dot.IsVisible) { Feder.FadeIn((UIElement)dot.Content); dot.Show(); }
        Native.SetWindowPos(dotHandle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
    }

    // ---------- "ich brauch dich": läuft musik, wird sie kurz leiser statt zu piepen ----------

    DispatcherTimer duck;

    bool Duck()
    {
        if (!playing || Config.Get("frage-duck", "an") != "an" || Config.Get("frage-ton", "piep") == "aus") return false;
        if (duck != null && duck.IsEnabled) return true;
        float before = Audio.Volume;
        if (before < 0.08f) return false;
        Audio.Volume = before * 0.3f;
        float low = Audio.Volume;
        duck = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.2) };
        duck.Tick += delegate
        {
            duck.Stop();
            if (Math.Abs(Audio.Volume - low) < 0.02f) Audio.Volume = before; // selber verstellt? dann finger weg
        };
        duck.Start();
        return true;
    }
}
