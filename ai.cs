// ai-zugang: claude, gpt & co reden über zackctl.exe mit dem laufenden zack.
// status, progress und "fertig" landen in der insel. bewusst KEINE befehle wie herunterfahren
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;

public class AiTask
{
    public string Key, Who, Text;
    public string Detail = "";    // zweite zeile unter dem balken: was grad genau sache ist
    public double Progress = -1; // 0..1, -1 = unbekannt
    public string State;         // "status", "fertig", "frage"
    public bool Stopped;         // user hat stopp gedrückt
    public DateTime Since, Seen;
    public bool Manual;          // von der ai selbst gemeldet, nicht von einem hook
    public string[] Choices;     // antwort-buttons, solange eine frage offen ist
    public string Reply;         // was der user angeklickt hat
    public int Question;         // nummer der frage, damit keine alte antwort gelesen wird
    public DateTime Polled;      // zackctl fragt nach = es wartet noch jemand

    // wie lange ein eintrag ohne neue meldung stehen bleibt (ai abgestürzt = verschwindet von selbst)
    public bool Old
    {
        get { return !Stopped && DateTime.Now - Seen > (State == "fertig" ? TimeSpan.FromSeconds(10) : State == "frage" ? TimeSpan.FromMinutes(30) : TimeSpan.FromMinutes(10)); }
    }
}

public partial class Island
{
    const double AiRowH = 52, DetailH = 17, ChoiceH = 34, MiniW = 170, MiniH = 8;
    int questions;
    // zurufe und stopps überleben den eintrag in der insel, bis die ai sie abgeholt hat
    readonly Dictionary<string, string> notes = new Dictionary<string, string>();
    readonly HashSet<string> stopped = new HashSet<string>();
    public Action<string, string> AskNote; // (schlüssel, wer): zack öffnet die eingabe

    readonly List<AiTask> tasks = new List<AiTask>();
    readonly Grid aiBig = new Grid();
    readonly Rectangle aiLine = new Rectangle { Width = BigW - 48, Height = 1, Fill = Gray(45), VerticalAlignment = VerticalAlignment.Top };
    readonly Grid aiBar = new Grid();
    readonly StackPanel aiRows = new StackPanel();
    bool aiShown;
    string aiDrawn;

    double AiHeight { get { return 14 + Sorted().Take(3).Sum(t => RowHeight(t)); } }
    static bool Details { get { return Config.Get("ai-details", "an") == "an"; } }
    static double RowHeight(AiTask t) { return AiRowH + (Details && t.Detail != "" ? DetailH : 0) + (t.Choices != null ? ChoiceH : 0); }
    bool HasAi { get { return tasks.Count > 0 && Parts.On("ki"); } }
    bool AiMini { get { return aiShown && Tucked; } } // fenster maximiert: nur ein schmaler balken
    double PillWidth() { return AiMini ? MiniW : compactW; }
    double PillHeight() { return AiMini ? MiniH : HasItems ? SmallH : TinyH; }

    static SolidColorBrush AiColor(AiTask t)
    {
        var c = t.State == "frage" ? Color.FromRgb(255, 159, 10)
            : t.State == "fertig" ? Color.FromRgb(48, 209, 88)
            : t.Who.StartsWith("claude", StringComparison.OrdinalIgnoreCase) ? Color.FromRgb(217, 119, 87)
            : t.Who.StartsWith("gpt", StringComparison.OrdinalIgnoreCase) || t.Who.StartsWith("codex", StringComparison.OrdinalIgnoreCase) ? Color.FromRgb(16, 163, 127)
            : Color.FromRgb(10, 132, 255);
        return new SolidColorBrush(c);
    }

    // kleine logos, selbst gezeichnet auf 24x24: wer arbeitet grad
    static FrameworkElement Logo(string who, double size)
    {
        var w = who.ToLowerInvariant();
        var c = new Canvas { Width = 24, Height = 24 };
        if (w.StartsWith("claude"))
        {
            // der orange strahlenstern
            var brush = new SolidColorBrush(Color.FromRgb(217, 119, 87));
            var length = new[] { 11.5, 9.0, 11.0, 9.5, 11.5, 8.5, 11.0, 10.0, 11.5, 9.0, 10.5 };
            for (int i = 0; i < length.Length; i++)
            {
                double a = i * 2 * Math.PI / length.Length - 1.45;
                c.Children.Add(new Line { X1 = 12, Y1 = 12, X2 = 12 + Math.Cos(a) * length[i], Y2 = 12 + Math.Sin(a) * length[i], Stroke = brush, StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            }
        }
        else if (w.StartsWith("gpt") || w.StartsWith("codex") || w.StartsWith("chatgpt") || w.StartsWith("openai"))
        {
            // der sechseck-knoten: sechsmal derselbe bogen, immer 60 grad weiter
            for (int i = 0; i < 6; i++)
                c.Children.Add(new Path { Data = Geometry.Parse("M8.5,10 L8.5,5 A3.6,3.6 0 0 1 14,2.6 L18,5"), Stroke = Brushes.White, StrokeThickness = 1.9, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, RenderTransform = new RotateTransform(i * 60, 12, 12) });
        }
        else if (w.StartsWith("gemini"))
            c.Children.Add(new Path { Data = Geometry.Parse("M12,1 C13,7.5 16.5,11 23,12 C16.5,13 13,16.5 12,23 C11,16.5 7.5,13 1,12 C7.5,11 11,7.5 12,1 Z"), Fill = new LinearGradientBrush(Color.FromRgb(66, 133, 244), Color.FromRgb(155, 114, 203), 45) });
        else
        {
            var dot = new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(Color.FromRgb(10, 132, 255)) };
            Canvas.SetLeft(dot, 6); Canvas.SetTop(dot, 6);
            c.Children.Add(dot);
        }
        return new Viewbox { Width = size, Height = size, Child = c };
    }

    void BuildAi(Grid layers)
    {
        aiBig.Width = BigW - 2;
        aiBig.HorizontalAlignment = HorizontalAlignment.Center;
        aiBig.VerticalAlignment = VerticalAlignment.Top;
        aiBig.Opacity = 0;
        aiBig.IsHitTestVisible = false;
        aiRows.Margin = new Thickness(0, 8, 0, 0);
        aiBig.Children.Add(aiLine);
        aiBig.Children.Add(aiRows);

        // der balken liegt unten an der pille und bleibt auch im mini-modus
        aiBar.HorizontalAlignment = HorizontalAlignment.Center;
        aiBar.VerticalAlignment = VerticalAlignment.Top;

        aiBig.Visibility = aiBar.Visibility = Visibility.Collapsed;
        layers.Children.Add(aiBig);
        layers.Children.Add(aiBar);
    }

    // die balken bleiben über jedes neuzeichnen erhalten: sonst springt die wartebewegung bei
    // jeder meldung auf anfang und der fortschritt hüpft, statt zu gleiten
    readonly Dictionary<string, AiBar> bars_ = new Dictionary<string, AiBar>();

    class AiBar
    {
        public readonly Grid View = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        readonly Rectangle back = new Rectangle { Fill = Gray(45) };
        readonly Rectangle fill = new Rectangle { HorizontalAlignment = HorizontalAlignment.Left };
        readonly TranslateTransform move = new TranslateTransform();
        double width = -1;
        bool waiting;

        public AiBar()
        {
            fill.RenderTransform = move;
            View.Children.Add(back);
            View.Children.Add(fill);
        }

        // ohne prozentzahl (progress < 0) wandert ein kurzes stück hin und her
        public void Set(double w, double height, double progress, Brush color, bool live)
        {
            View.Height = height;
            back.RadiusX = back.RadiusY = fill.RadiusX = fill.RadiusY = height / 2;
            fill.Fill = color;
            bool motion = SystemParameters.ClientAreaAnimation;
            bool resized = w != width;
            View.Width = width = w;

            if (progress < 0)
            {
                if (waiting == live && !resized && fill.Width == w * 0.3) return; // läuft schon (oder steht richtig), nicht anfassen
                waiting = live;
                move.BeginAnimation(TranslateTransform.XProperty, null);
                fill.BeginAnimation(WidthProperty, null);
                fill.Width = w * 0.3;
                move.X = w * 0.35;
                if (!motion || !live) return; // unsichtbar läuft nix: sonst zeichnet windows dauernd 60 bilder
                var a = new DoubleAnimation(0, w * 0.7, TimeSpan.FromSeconds(1.1)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(a, 60);
                move.BeginAnimation(TranslateTransform.XProperty, a);
                return;
            }

            // von der wartebewegung aus: da weitergleiten, wo das stück grad ist
            double from = double.IsNaN(fill.Width) ? 0 : fill.Width;
            double x = move.X;
            waiting = false;
            move.BeginAnimation(TranslateTransform.XProperty, null);
            move.X = 0;
            fill.Width = w * progress;
            if (!motion || resized) { fill.BeginAnimation(WidthProperty, null); return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var time = TimeSpan.FromMilliseconds(450);
            // ohne federn: ein überschwingen unter null wäre eine ungültige breite
            fill.BeginAnimation(WidthProperty, new DoubleAnimation(from, w * progress, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
            if (x > 0) move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, time) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        }
    }

    // liefert den balken für diesen platz, vorher aus der alten zeile gelöst
    Grid Bar(string slot, double width, double height, double progress, Brush color, bool live)
    {
        AiBar bar;
        if (!bars_.TryGetValue(slot, out bar)) bars_[slot] = bar = new AiBar();
        var old = bar.View.Parent as Panel;
        if (old != null) old.Children.Remove(bar.View);
        bar.Set(width, height, progress, color, live);
        return bar.View;
    }

    // das wichtigste zuerst: wartet auf dich > grad fertig > feste reihenfolge, sonst springen die zeilen unter der maus
    IEnumerable<AiTask> Sorted()
    {
        return tasks.OrderBy(t => t.State == "frage" ? 0 : t.State == "fertig" ? 1 : 2).ThenBy(t => t.Since);
    }

    // texte und balken neu zeichnen, aber nur wenn sich was geändert hat (sonst ruckelt die animation)
    void DrawAi()
    {
        var sorted = Sorted().Take(3).ToList();
        if (sorted.Count == 0) return;
        var top = sorted[0];
        bool mini = AiMini;
        var key = mini + "|" + expanded + "|" + compactW + "|" + dotSide + "|" + string.Join("|", sorted.Select(t => t.Key + t.State + t.Text + RowHeight(t) + t.Detail + t.Progress + t.Stopped + notes.ContainsKey(t.Key) + (int)(DateTime.Now - t.Since).TotalMinutes).ToArray()) + tasks.Count;
        if (key == aiDrawn) return;
        aiDrawn = key;

        var color = AiColor(top);

        double progress = top.State == "status" ? top.Progress : 1;
        aiBar.Children.Clear();
        aiBar.Children.Add(Bar("pille", mini ? MiniW - (dotSide > 0 ? 36 : 16) : compactW - 36, mini ? 3 : 2.5, progress, color, mini && !expanded));
        foreach (var gone in bars_.Keys.Where(k => k != "pille" && !tasks.Any(t => t.Key == k)).ToArray()) bars_.Remove(gone);
        aiBar.Margin = new Thickness(0, mini ? 1.5 : SmallH - 6, 0, 0);

        var before = new HashSet<string>(aiRows.Children.OfType<Grid>().Select(g => (string)g.Tag));
        aiRows.Children.Clear();
        foreach (var t in sorted)
        {
            var task = t;
            var row = new Grid { Height = RowHeight(t), Width = BigW - 2, Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = t.Choices == null ? Sprache.T("klick = wegräumen") : null };
            Put(row, Logo(t.Who, 16), 15, 12);
            var head = new TextBlock();
            var partner = Partner(t.Who);
            Text(head, 11, 140, t.State == "fertig" ? BigW - 60 : partner == null ? BigW - 180 : BigW - 240);
            int minutes = (int)(DateTime.Now - t.Since).TotalMinutes;
            head.Text = t.Who + (t.State == "frage" ? Sprache.T(" · wartet auf dich") : t.State == "fertig" ? Sprache.T(" · fertig") : "")
                + (t.Stopped ? Sprache.T(" · gestoppt") : "") + (notes.ContainsKey(t.Key) ? Sprache.T(" · zuruf wartet") : "")
                + (minutes > 0 ? " · " + minutes + " min" : "") + (t.State == "status" && t.Progress >= 0 ? " · " + (int)Math.Round(t.Progress * 100) + " %" : "");
            Put(row, head, 38, 4);
            if (t.State != "fertig")
            {
                if (partner != null) Put(row, Chip("→ " + partner, Sprache.T("aufgabe an ") + partner + Sprache.T(" weitergeben, ") + task.Who + Sprache.T(" stoppt"), () => HandOver(task)), BigW - 190, 2);
                Put(row, Chip(Sprache.T("zuruf"), Sprache.T("was reinrufen, kommt beim nächsten schritt an"), () => { if (AskNote != null) AskNote(task.Key, task.Who); }), BigW - 130, 2);
                Put(row, Chip(Sprache.T(t.Stopped ? "weiter" : "stopp"), Sprache.T(t.Stopped ? "darf wieder tools benutzen" : "keine neuen tools mehr, bis du weiter sagst"), () => Stop(task, !task.Stopped)), BigW - 70, 2);
            }
            var text = new TextBlock();
            Text(text, 13, 250, BigW - 60);
            text.Text = t.Text;
            Put(row, text, 38, 20);
            Put(row, Bar(t.Key, BigW - 60, 3, t.State == "status" ? t.Progress : 1, AiColor(t), expanded), 38, 42);
            if (t.Choices != null) Put(row, Buttons(task), 38, RowHeight(t) - ChoiceH + 2);
            if (Details && t.Detail != "")
            {
                var detail = new TextBlock();
                Text(detail, 11, 165, BigW - 60);
                detail.Text = t.Detail;
                Put(row, detail, 38, 48);
            }
            row.MouseLeftButtonUp += delegate { if (task.Choices != null) return; /* knapp daneben räumt die frage nicht weg */ tasks.Remove(task); var later = AiChanged(); };
            row.Tag = t.Key;
            aiRows.Children.Add(row);
            if (!before.Contains(t.Key)) Feder.FadeIn(row, 0.45); // nur neue zeilen, sonst blinkt es bei jeder meldung
        }
        aiBig.Height = AiHeight - 2;
    }

    // die antwort-buttons unter einer frage
    FrameworkElement Buttons(AiTask task)
    {
        // volle breite, längere antworten kriegen mehr platz, damit nix abgeschnitten wird
        var line = new Grid { Width = BigW - 54 };
        foreach (var c in task.Choices)
        {
            var choice = c;
            var label = new TextBlock { Text = choice, FontSize = 12.5, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Height = 26, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(13), Background = Gray(45), Child = label, ToolTip = choice };
            b.MouseEnter += delegate { b.Background = Config.Accent; };
            b.MouseLeave += delegate { b.Background = Gray(45); };
            b.MouseLeftButtonUp += (o, e) =>
            {
                e.Handled = true; // sonst räumt die zeile die frage weg
                Choose(task, choice);
            };
            Feder.Press(b);
            Grid.SetColumn(b, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(choice.Length + 5, GridUnitType.Star) });
            line.Children.Add(b);
        }
        return line;
    }

    static Border Chip(string text, string tip, Action click)
    {
        var label = new TextBlock { Text = text, FontSize = 10.5, Foreground = Brushes.White, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Width = 52, Height = 17, CornerRadius = new CornerRadius(8.5), Background = Gray(40), Child = label, ToolTip = tip };
        b.MouseEnter += delegate { b.Background = Config.Accent; };
        b.MouseLeave += delegate { b.Background = Gray(40); };
        b.MouseLeftButtonUp += (o, e) => { e.Handled = true; click(); };
        Feder.Press(b);
        return b;
    }

    void Stop(AiTask task, bool on)
    {
        task.Stopped = on;
        if (on) stopped.Add(task.Key); else stopped.Remove(task.Key);
        var later = AiChanged();
    }

    public bool IsStopped(string key) { return stopped.Contains(key); }
    public bool HasNote(string key) { return notes.ContainsKey(key); }

    // nur die suche ruft das auf, über die pipe kann niemand einen zuruf fälschen
    public void SetNote(string key, string text)
    {
        string old;
        notes[key] = notes.TryGetValue(key, out old) ? old + " / " + text : text;
        stopped.Remove(key); // wer was neues sagt, will dass es weitergeht
        var t = FindTask(key);
        if (t != null) t.Stopped = false;
        var later = AiChanged();
    }

    public string TakeNote(string key)
    {
        string note;
        if (!notes.TryGetValue(key, out note)) return null;
        notes.Remove(key);
        var later = AiChanged();
        return note;
    }

    public void Unstop(string key) { stopped.Remove(key); }

    // an wen geht ein zuruf ohne knopfdruck: die ai, die sich zuletzt gemeldet hat
    public AiTask Latest { get { return tasks.Where(t => t.State != "fertig").OrderByDescending(t => t.Seen).FirstOrDefault(); } }

    // mcp-meldungen haben keine session-nummer: an den eintrag derselben ai hängen, den die hooks angelegt haben
    public string KeyOf(string who)
    {
        var t = tasks.Where(x => x.Who == who && x.Key != who + "/").OrderByDescending(x => x.Seen).FirstOrDefault();
        return t == null ? who + "/" : t.Key;
    }

    void Choose(AiTask task, string choice)
    {
        task.Reply = choice;
        task.Choices = null;
        task.State = "status";
        task.Text = Sprache.T("antwort: ") + choice;
        task.Detail = "";
        task.Progress = -1;
        task.Manual = false;
        task.Seen = DateTime.Now;
        var later = AiChanged();
    }

    public AiTask FindTask(string key) { return tasks.FirstOrDefault(x => x.Key == key); }

    // niemand fragt mehr nach (abgebrochen): buttons weg, die würden ins leere gehen
    void DropDeadButtons()
    {
        foreach (var t in tasks)
            if (t.Choices != null && DateTime.Now - t.Polled > TimeSpan.FromSeconds(5)) { t.Choices = null; aiDrawn = null; }
    }

    // die insel ist ein stapel aus modulen: anruf oder musik, darunter liedtext, ganz unten immer die ai.
    // eingeklappt gehört die pille nur einem davon
    double MainHeight { get { return call != null ? CallHeight : idle ? PanelH : hasMusic ? BigH : 0; } }
    double AiTop { get { return MainHeight + (lyricsOpen ? lyricsHeight : 0); } }
    double BaseHeight { get { return !HasAi ? AiTop : MainHeight == 0 ? AiHeight : AiTop + AiHeight - 8; } }

    static Visibility Seen(bool on) { return on ? Visibility.Visible : Visibility.Collapsed; }

    // wer ist sichtbar
    void Modules()
    {
        bool music = call == null && !idle && hasMusic;
        small.Visibility = Seen(!AiMini);
        big.Visibility = Seen(music);
        cover.Visibility = Seen(expanded ? music : hasMusic && !idle && !AiMini);
        callBig.Visibility = Seen(call != null);
        aiBig.Visibility = Seen(HasAi);
        aiBar.Visibility = Seen(AiMini && !expanded); // sonst zeigt der ring den fortschritt
        Fit();
    }

    double heightTarget;

    // nur neu animieren, wenn sich das ziel ändert, sonst zappelt die feder bei jedem tick
    void Grow(double height)
    {
        if (height == heightTarget) return;
        heightTarget = height;
        Animate(pill, HeightProperty, height, 320);
    }

    // module untereinander schieben und die insel so hoch machen wie alle zusammen
    void Resize()
    {
        lyricsBox.Margin = new Thickness(0, MainHeight - 2, 0, 0);
        bool below = MainHeight > 0;
        aiBig.Margin = new Thickness(0, below ? AiTop - 8 : 0, 0, 0);
        aiLine.Visibility = Seen(below);
        if (expanded) Grow(BaseHeight);
    }

    // größe und sichtbarkeit passend zum zustand (auch wenn der skin die insel wegräumen will)
    void LayoutAi()
    {
        Modules();
        DrawAi();
        Resize();
        if (hud.Visibility != Visibility.Visible)
        {
            Animate(pill, WidthProperty, expanded ? BigW : PillWidth(), 320);
            if (!expanded) Grow(PillHeight());
        }
    }

    void EnterAi()
    {
        if (aiShown) return;
        Expand(false);
        aiShown = true;
        aiDrawn = null;
        idle = false;
        Modules();
        RefreshExtras();
        UpdateLyrics();
    }

    void LeaveAi()
    {
        if (!aiShown) return;
        Expand(false);
        aiShown = false;
        // zurück zu dem, was darunter liegt: anruf oder musik
        Modules();
        RefreshExtras();
    }

    // vom Refresh aufgerufen. true = die kleine pille gehört grad der ai
    bool ShowAi()
    {
        tasks.RemoveAll(t => t.Old);
        DropDeadButtons();
        if (!HasAi) { LeaveAi(); return false; }
        EnterAi();
        if (!enabled || Gone()) { Vanish(); return true; }
        if (!IsVisible || leaving) Appear();
        LayoutAi();
        Raise();
        return true;
    }

    async Task AiChanged()
    {
        aiDrawn = null;
        while (busy) await Task.Delay(50);
        await Refresh();
    }

    // im anruf bleibt der anruf vorne, die ai bekommt den balken unten und ihren block ganz unten.
    // bei maximiertem fenster ist der anruf eh weggeräumt, da darf die ai die pille haben
    bool AiOwns(bool calling) { return !calling || (Tucked && tasks.Count > 0); }

    void AlongCall()
    {
        Modules();
        if (HasAi) DrawAi();
        Resize();
        if (!expanded) Grow(PillHeight());
    }

    // meldung von zackctl (läuft im ui-thread)
    // auto = kommt von einem hook und überschreibt nichts, was die ai selbst gesagt hat. ergebnis: nummer der frage
    public int Report(string key, string who, string state, string text, double progress, string detail = "", bool auto = false, string[] choices = null)
    {
        var t = tasks.FirstOrDefault(x => x.Key == key);
        if (auto)
        {
            // neue eingabe vom user (start): alles alte ist erledigt
            if (state == "start") { tasks.Remove(t); t = null; state = "status"; }
            else if (t != null && t.Choices != null) { t.Seen = DateTime.Now; return 0; }
            else if (state == "fertig" && (t == null || (t.Manual && t.State != "status"))) return 0;
            else if (state != "fertig" && t != null && t.Manual && (state == "status" || t.State == "frage")) { t.Seen = DateTime.Now; return 0; }
        }
        if (t == null || (t.State == "fertig" && state == "status"))
        {
            tasks.Remove(t);
            tasks.Add(t = new AiTask { Key = key, Who = who, Since = DateTime.Now });
        }
        // nur beim wechsel bimmeln, nicht bei jeder wiederholung
        bool ping = state != "status" && (t.State != state || t.Text != text);
        if (ping) Wrapped.Count(state);
        t.State = state;
        t.Manual = !auto;
        t.Reply = null;
        t.Choices = choices;
        t.Polled = DateTime.Now;
        int number = t.Question = choices != null ? ++questions : 0;
        t.Text = text;
        if (!auto || detail != "" || state != "status") t.Detail = detail;
        if (progress >= 0 || state != "status") t.Progress = progress;
        t.Seen = DateTime.Now;
        t.Stopped = stopped.Contains(key);
        Announce(who, state, text, ping, choices != null);
        return number;
    }

    async void Announce(string who, string state, string text, bool ping, bool buttons)
    {
        await AiChanged();
        if (!ping || !Parts.On("ki")) return;
        bool asks = state == "frage";
        if (!asks) AiSound(); else if (!Duck()) AskSound();
        if (!enabled || Covered()) return;
        // "fertig" bleibt klein (grün neben dem logo). nur wenn die ai dich braucht, geht die insel auf
        if (!asks || (!aiShown && call == null)) return;
        // auch bei maximiertem fenster kurz ganz zeigen
        var was = tucked;
        if (was == true) { tucked = false; Appear(); LayoutAi(); }
        if (!IsVisible || leaving) Appear();
        HideHud();
        Expand(true);
        peek.Stop();
        peek.Interval = TimeSpan.FromSeconds(buttons ? 20 : 6); // zum lesen (und klicken) etwas länger
        peek.Start();
        tucked = was;
    }

    [System.Runtime.InteropServices.DllImport("winmm.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool PlaySound(string name, IntPtr module, uint flags);

    public static string XpNotify { get { return Environment.ExpandEnvironmentVariables(@"%WINDIR%\Media\WinXP\notify.wav"); } }

    // einstellbar: xp-ton (ohne sound-pack der windows-ton), windows-ton oder stumm
    public static void AiSound()
    {
        var choice = Config.Get("ai-ton", "xp");
        if (choice == "aus") return;
        if (choice == "xp" && File.Exists(XpNotify)) PlaySound(XpNotify, IntPtr.Zero, 0x20000 | 0x1); // datei, im hintergrund
        else PlaySound("Notification.Default", IntPtr.Zero, 0x10000 | 0x1); // alias aus den windows-sounds
    }

    // "ich brauch dich" klingt anders als "fertig": ein leiser zweiklang, selbst erzeugt
    static System.Media.SoundPlayer beep;

    public static void AskSound()
    {
        var choice = Config.Get("frage-ton", "piep");
        if (choice == "aus") return;
        if (choice == "gleich") { AiSound(); return; }
        if (beep == null) beep = new System.Media.SoundPlayer(Beeps());
        beep.Stream.Position = 0;
        beep.Play();
    }

    static MemoryStream Beeps()
    {
        const int rate = 44100;
        var samples = new List<short>();
        // sanfter zweiklang wie eine kleine glocke: weich rein, langsam aus, leise
        foreach (var hz in new[] { 523.25, 659.25 })
        {
            int n = rate * (hz < 600 ? 160 : 420) / 1000;
            for (int i = 0; i < n; i++)
            {
                double fade = Math.Min(1, i / 900.0) * Math.Exp(-4.0 * i / n) * Math.Min(1, (n - i) / 900.0);
                samples.Add((short)(Math.Sin(2 * Math.PI * hz * i / rate) * fade * 4200));
            }
        }
        var wav = new MemoryStream();
        var w = new BinaryWriter(wav);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples.Count * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples.Count * 2);
        foreach (var s in samples) w.Write(s);
        w.Flush();
        wav.Position = 0;
        return wav;
    }

    public void Forget(string who, string key)
    {
        tasks.RemoveAll(t => key != null ? t.Key == key : who == null || t.Who == who);
        var later = AiChanged();
    }

    public bool IslandOn { get { return enabled; } }
}

// ---------- die leitung zu zackctl ----------

public partial class Zack
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.RECT r);

    static string PipeName { get { return "zack-ai-" + Process.GetCurrentProcess().SessionId; } }

    void StartAi()
    {
        var t = new Thread(delegate()
        {
            while (true)
            {
                try
                {
                    using (var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
                    {
                        pipe.WaitForConnection();
                        var read = new StreamReader(pipe, new UTF8Encoding(false)).ReadLineAsync();
                        if (!read.Wait(2000) || read.Result == null || read.Result.Length > 8000) continue;
                        var json = new JavaScriptSerializer();
                        object answer;
                        try
                        {
                            var args = json.Deserialize<Dictionary<string, string>>(read.Result);
                            answer = Dispatcher.Invoke(new Func<object>(() => Answer(args)));
                        }
                        catch (Exception ex) { Log(ex); answer = Fail(ex.Message); }
                        var bytes = Encoding.UTF8.GetBytes(json.Serialize(answer) + "\n");
                        pipe.Write(bytes, 0, bytes.Length);
                        pipe.WaitForPipeDrain();
                    }
                }
                catch (IOException) { } // zackctl ist vor der antwort gegangen: sofort wieder zuhören
                catch (Exception ex) { Log(ex); Thread.Sleep(2000); }
            }
        }) { IsBackground = true };
        t.Start();
    }

    static Dictionary<string, object> Ok() { return new Dictionary<string, object> { { "ok", true } }; }
    static Dictionary<string, object> Fail(string why) { return new Dictionary<string, object> { { "ok", false }, { "fehler", why } }; }

    static string Arg(Dictionary<string, string> args, string key)
    {
        string v;
        return args.TryGetValue(key, out v) ? v : "";
    }

    static string Short(string text, int max)
    {
        var t = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        return t.Length > max ? t.Substring(0, max - 1) + "…" : t;
    }

    object Answer(Dictionary<string, string> args)
    {
        string cmd = Arg(args, "cmd"), text = Short(Arg(args, "text"), 120), who = Short(Arg(args, "wer"), 20);
        if (who == "") who = "ai";
        var key = Arg(args, "id") != "" ? who + "/" + Arg(args, "id") : island.KeyOf(who);
        bool auto = Arg(args, "auto") == "1";
        if (auto && (Arg(args, "start") == "1" || cmd == "weg")) island.Unstop(key);
        var files = Arg(args, "datei").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        if (auto)
        {
            island.StillThere(key);
            if (Arg(args, "start") == "1" || cmd == "weg") island.Release(key);
        }
        // nach "fertig" mit offenem zuruf soll die ai weitermachen statt aufzuhören
        if (auto && cmd == "fertig" && island.HasNote(key)) cmd = "ping";
        if (auto && cmd == "fertig") island.Release(key); // auftrag durch, dateien wieder frei
        string held = null, busyFile = null;
        if (files.Length > 0 && !island.IsStopped(key)) held = island.TryLock(key, who, files, out busyFile);
        if (auto && held == null) island.Remember(key, Short(Arg(args, "prompt"), 1500), Arg(args, "cwd"), files);
        var answer = Handle(cmd, key, who, text, args);
        var reply = answer as Dictionary<string, object>;
        if (held != null && reply != null)
        {
            island.Waiting(key, busyFile, held);
            reply["sperre"] = "die datei " + busyFile + " bearbeitet grad " + held + " (zack-ampel). ändere sie nicht, auch nicht per shell. mach was anderes oder sag dem user, dass du wartest.";
            return reply; // ein zuruf bleibt liegen, der abgelehnte aufruf könnte ihn nicht zustellen
        }
        // zuruf und stopp hängen an der antwort: für hooks nur, wenn sie ihn auch weitergeben können
        if (reply != null && cmd != "weg" && cmd != "antwort")
        {
            if (island.IsStopped(key)) reply["stopp"] = true;
            else if (!auto || Arg(args, "will") == "1")
            {
                var note = island.TakeNote(key);
                if (note != null) reply["zuruf"] = note;
            }
        }
        return answer;
    }

    object Handle(string cmd, string key, string who, string text, Dictionary<string, string> args)
    {
        switch (cmd)
        {
            case "status":
            case "fertig":
            case "frage":
            {
                if (text == "" && cmd == "status") return Fail("status braucht einen text");
                if (text == "") text = cmd == "fertig" ? "fertig" : Sprache.T("braucht dich kurz");
                double p;
                if (!double.TryParse(Arg(args, "p"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out p)) p = -1;
                var choices = cmd != "frage" ? null : Arg(args, "wahl").Split(',').Select(c => Short(c, 30)).Where(c => c != "").Distinct().ToArray();
                if (choices != null && choices.Length == 0) choices = null;
                if (choices != null && choices.Length > 4) return Fail("höchstens 4 antworten");
                if (choices != null && (Demo.Running || !Parts.On("ki") || !island.IslandOn)) return Fail("insel ist grad nicht zu sehen, frag im chat");
                if (Demo.Running) { var busy = Ok(); busy["hinweis"] = Sprache.T("demo läuft, meldung nicht angezeigt"); return busy; }
                int number = island.Report(key, who, cmd == "status" && Arg(args, "start") == "1" ? "start" : cmd, text, p < 0 ? -1 : Math.Min(100, p) / 100, Short(Arg(args, "info"), 160), Arg(args, "auto") == "1", choices);
                var ok = Ok();
                if (number > 0) ok["frage"] = number;
                if (!Parts.On("ki") || !island.IslandOn)
                {
                    ok["hinweis"] = "insel oder ai-anzeige ist aus, der user sieht den status nicht";
                    if (cmd != "status") tray.ShowBalloonTip(5000, who, text, WF.ToolTipIcon.None);
                }
                return ok;
            }
            case "antwort":
            {
                var task = island.FindTask(key);
                if (task == null || task.Question.ToString() != Arg(args, "frage")) return Fail("frage wurde weggeklickt oder ersetzt");
                var ok = Ok();
                if (task.Reply != null) ok["antwort"] = task.Reply;
                else if (task.Choices == null) return Fail("frage ist abgelaufen");
                else task.Polled = DateTime.Now;
                return ok;
            }
            case "ping": return Ok();
            case "weg":
                island.Forget(who, Arg(args, "alle") == "1" ? null : key);
                if (Arg(args, "alle") == "1") island.Forget(null, null);
                return Ok();
            case "erinnere":
                if (text == "") return Fail("erinnere \"in 10 min pizza\"");
                var said = Ok();
                Dispatcher.Invoke((Action)(() => said["info"] = Merker.Add(text)));
                return said;
            case "musik":
                if (text != "toggle" && text != "next" && text != "prev") return Fail("musik toggle|next|prev");
                island.Command(text);
                return Ok();
            case "apps":
            {
                if (apps.Count == 0) return Fail("apps werden noch eingelesen, gleich nochmal");
                var q = text.ToLowerInvariant();
                var ok = Ok();
                ok["apps"] = apps.Where(a => q == "" || Score(a.Name, q) > 0).Select(a => a.Name).ToArray();
                return ok;
            }
            case "oeffnen": return OpenFor(text);
            case "fenster": return Windows();
            case "info": return Info();
            case "intro": PreviewIntro(); return Ok();
            case "pfad": DrawPath(); return Ok();
            case "demo": Dispatcher.BeginInvoke((Action)StartDemo); return Ok();
            default: return Fail("unbekannter befehl: " + cmd);
        }
    }

    // nur eindeutige treffer starten, sonst die kandidaten zurückgeben
    object OpenFor(string name)
    {
        if (name == "") return Fail("oeffnen braucht einen namen");
        if (apps.Count == 0) return Fail("apps werden noch eingelesen, gleich nochmal");
        var q = name.ToLowerInvariant();
        var hits = apps.Where(a => a.Name.ToLowerInvariant() == q).ToList();
        if (hits.Count == 0)
        {
            var scored = apps.Select(a => new { a, score = Score(a.Name, q) - (Launchpad.Junk(a) ? 15 : 0) }).Where(x => x.score >= 45).ToList();
            if (scored.Count > 0) { int best = scored.Max(x => x.score); hits = scored.Where(x => x.score == best).Select(x => x.a).ToList(); }
        }
        if (hits.Count != 1)
        {
            var no = Fail(hits.Count == 0 ? "keine app gefunden" : "nicht eindeutig, nimm den genauen namen");
            no["kandidaten"] = hits.Select(a => a.Name).Take(10).ToArray();
            return no;
        }
        Process.Start("explorer.exe", "\"shell:AppsFolder\\" + hits[0].Id + "\"");
        var ok = Ok();
        ok["gestartet"] = hits[0].Name;
        return ok;
    }

    static object Windows()
    {
        var list = new List<object>();
        var front = Native.GetForegroundWindow();
        foreach (var w in OpenWindows())
        {
            Native.RECT r;
            GetWindowRect(w.Handle, out r);
            list.Add(new Dictionary<string, object>
            {
                { "titel", w.Title }, { "programm", w.Process }, { "vorne", w.Handle == front }, { "minimiert", Native.IsIconic(w.Handle) },
                { "x", r.l }, { "y", r.t }, { "breite", r.r - r.l }, { "hoehe", r.b - r.t },
            });
        }
        var ok = Ok();
        ok["fenster"] = list;
        return ok;
    }

    object Info()
    {
        var ok = Ok();
        ok["bildschirme"] = WF.Screen.AllScreens.Select(s => new Dictionary<string, object>
        {
            { "x", s.Bounds.X }, { "y", s.Bounds.Y }, { "breite", s.Bounds.Width }, { "hoehe", s.Bounds.Height }, { "haupt", s.Primary },
        }).ToArray();
        ok["skalierung"] = Skin.Scale();
        ok["maus"] = new[] { WF.Cursor.Position.X, WF.Cursor.Position.Y };
        ok["macSkin"] = skin.Active;
        ok["insel"] = island.IslandOn;
        ok["hinweis"] = skin.Active
            ? "mac-skin an: taskleiste ist versteckt, oben mitte liegt die insel, unten das dock. apps lieber mit zackctl oeffnen statt klicken"
            : "oben mitte liegt die insel. apps lieber mit zackctl oeffnen statt klicken";
        return ok;
    }
}
