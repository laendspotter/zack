// extras in der insel: uhr, datum, akku, lautstärke und timer. jedes einzeln abwählbar
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WF = System.Windows.Forms;

// was die insel zeigt. gespeichert wird nur, was AUS ist, neue sachen sind also erstmal an
public static class Parts
{
    public static readonly string[][] All =
    {
        new[] { "musik", "musik und liedtext" }, new[] { "anrufe", "anrufe" }, new[] { "uhr", "uhrzeit" }, new[] { "datum", "datum" },
        new[] { "akku", "akku" }, new[] { "lautstaerke", "lautstärke-anzeige" }, new[] { "timer", "timer" }, new[] { "ki", "ai-status" },
        new[] { "ablage", "datei-ablage" }, new[] { "downloads", "download-anzeige" }, new[] { "geraete", "geräte-akku" }, new[] { "limits", "ai-limits" },
        new[] { "localsend", "handy-dateien (localsend)" }, new[] { "vitals", "pc-werte (cpu, gpu, ping)" },
        new[] { "parken", "fenster an der insel parken" }, new[] { "wrapped", "pc wrapped mitzählen" },
        new[] { "punkt", "statuspunkt (mikro, kamera)" },
        new[] { "immer", "insel immer sichtbar (auch maximiert/vollbild)" },
    };

    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "insel-teile.txt");
    static readonly HashSet<string> off = Load();

    static HashSet<string> Load()
    {
        try { if (File.Exists(file)) return new HashSet<string>(File.ReadAllLines(file)); }
        catch { } // dann halt alles an
        return new HashSet<string>();
    }

    // standardmäßig aus: da wird gespeichert, dass sie AN sind ("+name")
    static readonly string[] optIn = { "vitals", "immer" };

    public static bool On(string key) { return optIn.Contains(key) ? off.Contains("+" + key) : !off.Contains(key); }

    public static void Set(string key, bool on)
    {
        if (optIn.Contains(key)) { if (on) off.Add("+" + key); else off.Remove("+" + key); }
        else if (on) off.Remove(key); else off.Add(key);
        try { File.WriteAllLines(file, off.ToArray()); }
        catch { }
    }
}

public partial class Island
{
    static readonly CultureInfo German = CultureInfo.GetCultureInfo(Sprache.En ? "en-US" : "de-DE");

    readonly Grid idlePanel = new Grid { Opacity = 0, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly TextBlock bigClock = new TextBlock(), bigDate = new TextBlock(), bigBattery = new TextBlock(), timerLeft = new TextBlock();
    readonly StackPanel timerStart = new StackPanel { Orientation = Orientation.Horizontal };
    readonly StackPanel timerRuns = new StackPanel { Orientation = Orientation.Horizontal };
    // kurze einblendung über der kleinen insel
    readonly Border hud = new Border { Background = Gray(8), CornerRadius = new CornerRadius(16), Visibility = Visibility.Collapsed };
    readonly TextBlock hudGlyph = Mac.Glyph("\uE767", 14, Brushes.White), hudText = new TextBlock();
    readonly Rectangle hudBack = new Rectangle { Width = 140, Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = Gray(55) };
    readonly Rectangle hudFill = new Rectangle { Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = Gray(230) };
    readonly DispatcherTimer hudHide = new DispatcherTimer();
    readonly DispatcherTimer extras = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    DateTime? timerEnd;
    float lastVolume = -1;

    bool HasInfo { get { return Parts.On("uhr") || Parts.On("datum") || Parts.On("akku"); } }
    bool HasLimits { get { return !Demo.Running && Parts.On("limits") && Limits.All.Count > 0; } }
    bool HasVitals { get { return !Demo.Running && Parts.On("vitals"); } }
    bool HasPanel { get { return HasInfo || HasLimits || HasVitals || Parts.On("timer"); } }
    double PanelH { get { return (HasInfo ? 76 : 10) + (HasLimits ? 22 : 0) + (HasVitals ? 22 : 0) + (Parts.On("timer") ? 46 : 8); } }
    readonly TextBlock vitalsLine = new TextBlock();

    readonly TextBlock limitLine = new TextBlock();
    Shelf shelf;

    // ablage, limits und geräte: alles, was neben der insel mitläuft
    void BuildMore()
    {
        shelf = new Shelf(this);
        pill.AllowDrop = true;
        pill.DragEnter += (o, e) => shelf.Over(e);
        pill.DragOver += (o, e) => shelf.Over(e);
        pill.Drop += (o, e) => shelf.Take(e);
        Action<string> note = text => Dispatcher.BeginInvoke((Action)delegate { if (!Intro.Running && !Demo.Running) ShowNote(text, 4); });
        Limits.Warn = note;
        Devices.Note = note;
        Limits.Start();
        Devices.Start();
        LocalSend.Received = shelf.FromPhone;
        LocalSend.Start();
        Parking.Note = note;
        Parking.Start(global::Skin.Scale());
        Wrapped.Start(this);
        StartDots();
        Sense.Start();
    }

    void BuildExtras(Grid layers)
    {
        idlePanel.Width = BigW - 2;
        idlePanel.HorizontalAlignment = HorizontalAlignment.Center;
        idlePanel.VerticalAlignment = VerticalAlignment.Top;
        Text(bigClock, 34, 255, BigW - 2);
        bigClock.FontWeight = FontWeights.SemiBold;
        bigClock.TextAlignment = TextAlignment.Center;
        Put(idlePanel, bigClock, 0, 8);
        Text(bigDate, 13, 150, BigW - 2);
        bigDate.TextAlignment = TextAlignment.Center;
        Put(idlePanel, bigDate, 0, 52);
        Text(bigBattery, 12, 200, 80);
        bigBattery.TextAlignment = TextAlignment.Right;
        Put(idlePanel, bigBattery, BigW - 102, 16);

        TimerChips();
        Text(timerLeft, 18, 255, 90);
        timerLeft.Foreground = Orange;
        timerLeft.VerticalAlignment = VerticalAlignment.Center;
        timerRuns.Children.Add(timerLeft);
        timerRuns.Children.Add(Chip("stopp", delegate { timerEnd = null; RefreshExtras(); }));
        foreach (var row in new[] { timerStart, timerRuns })
        {
            row.HorizontalAlignment = HorizontalAlignment.Center;
            row.VerticalAlignment = VerticalAlignment.Bottom;
            row.Margin = new Thickness(8, 0, 0, 12); // chips haben rechts 8 abstand
            idlePanel.Children.Add(row);
        }
        Text(limitLine, 12, 170, BigW - 2);
        limitLine.TextAlignment = TextAlignment.Center;
        Put(idlePanel, limitLine, 0, 74);
        Text(vitalsLine, 12, 170, BigW - 2);
        vitalsLine.TextAlignment = TextAlignment.Center;
        Put(idlePanel, vitalsLine, 0, 74);
        layers.Children.Add(idlePanel);

        var inner = new Grid { Width = SmallW - 2, Height = SmallH - 2 };
        Put(inner, hudGlyph, 16, 8);
        Put(inner, hudBack, 44, 14);
        Put(inner, hudFill, 44, 14);
        Text(hudText, 12, 235, 190);
        Put(inner, hudText, 40, 7);
        hud.Width = SmallW - 2;
        hud.Height = SmallH - 2;
        hud.HorizontalAlignment = HorizontalAlignment.Center;
        hud.VerticalAlignment = VerticalAlignment.Top;
        hud.Child = inner;
        layers.Children.Add(hud);
        hudHide.Tick += delegate { HideHud(); };

        extras.Tick += delegate { ExtrasTick(); };
        extras.Start();
    }

    public DateTime? TimerEnd { get { return timerEnd; } }
    public void StopTimer() { timerEnd = null; RefreshExtras(); }

    public void StartTimer(int minutes)
    {
        timerEnd = DateTime.Now.AddMinutes(minutes);
        RefreshExtras();
    }

    public void TimerChips()
    {
        timerStart.Children.Clear();
        foreach (var m in Config.Timers)
        {
            var minutes = m;
            timerStart.Children.Add(Chip(minutes + " min", delegate { timerEnd = DateTime.Now.AddMinutes(minutes); RefreshExtras(); }));
        }
    }

    static readonly SolidColorBrush Orange = new SolidColorBrush(Color.FromRgb(255, 159, 10));

    static Border Chip(string text, Action click)
    {
        var b = new Border
        {
            Height = 28, CornerRadius = new CornerRadius(14), Background = Gray(38), Cursor = Cursors.Hand,
            Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(0, 0, 8, 0),
            Child = new TextBlock { Text = text, FontSize = 12.5, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center },
        };
        b.MouseEnter += delegate { b.Background = Gray(62); };
        b.MouseLeave += delegate { b.Background = Gray(38); };
        b.MouseLeftButtonUp += delegate { click(); };
        Feder.Press(b);
        return b;
    }

    void ExtrasTick()
    {
        if (Moving) return;
        Sense.WantVolume = enabled && Parts.On("lautstaerke");
        if (Sense.WantVolume)
        {
            float v = Sense.Volume;
            if (v >= 0 && lastVolume >= 0 && Math.Abs(v - lastVolume) > 0.004) ShowVolume(v);
            lastVolume = v;
        }
        else lastVolume = -1;

        if (timerEnd != null && DateTime.Now >= timerEnd)
        {
            timerEnd = null;
            System.Media.SystemSounds.Exclamation.Play();
            ShowDone();
        }
        RefreshExtras();
    }

    string TimerText()
    {
        return timerEnd == null ? "" : Time(Math.Ceiling((timerEnd.Value - DateTime.Now).TotalSeconds));
    }

    static string Battery()
    {
        var power = WF.SystemInformation.PowerStatus;
        if (power.BatteryChargeStatus.HasFlag(WF.BatteryChargeStatus.NoSystemBattery) || power.BatteryLifePercent > 1) return null;
        return (power.PowerLineStatus == WF.PowerLineStatus.Online ? "⚡ " : "") + (int)(power.BatteryLifePercent * 100) + " %";
    }

    // texte und sichtbarkeit nachziehen
    void RefreshExtras()
    {
        var now = DateTime.Now;
        string left = TimerText(), battery = Parts.On("akku") ? Battery() : null;
        bigClock.Text = Parts.On("uhr") ? now.ToString("HH:mm") : "";
        bigDate.Text = Parts.On("datum") ? now.ToString(Sprache.En ? "dddd, MMMM d" : "dddd, d. MMMM", German) : "";
        bigBattery.Text = battery ?? "";
        limitLine.Text = HasLimits ? Limits.Line() : "";
        limitLine.Margin = new Thickness(0, HasInfo ? 74 : 10, 0, 0);
        vitalsLine.Visibility = HasVitals ? Visibility.Visible : Visibility.Collapsed;
        vitalsLine.Margin = new Thickness(0, (HasInfo ? 74 : 10) + (HasLimits ? 22 : 0), 0, 0);
        // messen nur, während die aufgeklappte karte zu sehen ist
        if (HasVitals && idle && expanded)
        {
            vitalsLine.Inlines.Clear();
            foreach (var v in Vitals.Read())
            {
                if (vitalsLine.Inlines.Count > 0) vitalsLine.Inlines.Add("  ·  ");
                vitalsLine.Inlines.Add(new System.Windows.Documents.Run(v.Text) { Foreground = v.Bad ? Brushes.Tomato : Gray(170) });
            }
        }
        idlePanel.Height = PanelH - 2;
        idlePanel.Visibility = idle && call == null ? Visibility.Visible : Visibility.Collapsed;
        timerStart.Visibility = Parts.On("timer") && left == "" ? Visibility.Visible : Visibility.Collapsed;
        timerRuns.Visibility = left != "" ? Visibility.Visible : Visibility.Collapsed;
        timerLeft.Text = left;

        Fit();
    }

    void ShowVolume(float v)
    {
        hudGlyph.Text = v < 0.005f ? "\uE74F" : "\uE767";
        hudBack.Visibility = hudFill.Visibility = Visibility.Visible;
        hudText.Visibility = Visibility.Collapsed;
        Feder.To(hudFill, WidthProperty, 140 * v, 0.22);
        ShowHud(1.6);
    }

    void ShowDone()
    {
        hudGlyph.Text = "\uE823";
        hudBack.Visibility = hudFill.Visibility = Visibility.Collapsed;
        hudText.Visibility = Visibility.Visible;
        hudText.Text = Sprache.T("timer fertig");
        Expand(false);
        ShowHud(8);
    }

    void ShowNote(string text, double seconds)
    {
        hudGlyph.Text = "\uE946";
        hudBack.Visibility = hudFill.Visibility = Visibility.Collapsed;
        hudText.Visibility = Visibility.Visible;
        hudText.Text = text;
        Expand(false);
        ShowHud(seconds);
    }

    void ShowHud(double seconds)
    {
        if (!enabled || expanded || AiMini || Gone()) return;
        if (!IsVisible || leaving) Appear();
        if (hud.Visibility != Visibility.Visible) Feder.FadeIn(hud, 0.3);
        hud.Visibility = Visibility.Visible;
        Animate(pill, WidthProperty, SmallW, 320);
        Grow(SmallH);
        Raise();
        hudHide.Stop();
        hudHide.Interval = TimeSpan.FromSeconds(seconds);
        hudHide.Start();
    }

    void HideHud()
    {
        hudHide.Stop();
        if (hud.Visibility != Visibility.Visible) return;
        hud.Visibility = Visibility.Collapsed;
        if (!expanded) { Animate(pill, WidthProperty, PillWidth(), 320); Grow(PillHeight()); }
        RefreshExtras();
    }

    // im tray oder setup wurde was umgestellt
    public void PartsChanged()
    {
        Expand(false);
        HideHud();
        lastVolume = -1;
        RefreshExtras();
    }
}
