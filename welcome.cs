// die süße einführung: neue user richten alles ein, nach einem update nur das, was neu ist.
// baut auf den seiten der einstellungen auf, nur schritt für schritt, dunkel mit rosa knöpfen
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

public partial class SettingsWindow
{
    // hochzählen, wenn es wieder was neues zum einrichten gibt
    public const int Intro2 = 2;

    static string Flag { get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "eingerichtet"); } }
    public static bool NewUser { get { return !File.Exists(Flag); } }
    public static bool HasNews
    {
        get { int seen; return !int.TryParse(Config.Get("einfuehrung", "1"), out seen) || seen < Intro2; }
    }

    class Step { public string Name, Title, Text; public Action Build; }

    readonly List<Step> steps = new List<Step>();
    bool wantAuto, wantSkin, finished, fresh;
    readonly Dictionary<string, bool> widgetChoices = new Dictionary<string, bool>();
    string SearchKey()
    {
        string key = hooks.ActiveKey == null ? Config.Get("hotkey", "alt") : hooks.ActiveKey();
        return Sprache.T((Hotkeys.FirstOrDefault(k => k[0] == key) ?? Hotkeys[0])[1]);
    }
    int at;
    Border next, back;
    Action drop; // nimmt den schwarzen vorhang wieder weg

    public SettingsWindow(Hooks hooks, bool isNew) : this(hooks)
    {
        fresh = isNew;
        Title = Sprache.T("willkommen bei zack");
        Width = 780;
        Height = Math.Min(620, SystemParameters.WorkArea.Height - 40);
        wantAuto = hooks.AutoStart();
        wantSkin = hooks.Skin();

        var frame = (Border)Content;
        frame.Background = new LinearGradientBrush(Color.FromRgb(34, 26, 36), Color.FromRgb(24, 22, 36), 35);

        var all = (Grid)frame.Child;
        all.RowDefinitions.Add(new RowDefinition());
        all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRowSpan((UIElement)all.Children[0], 2);
        var footer = new DockPanel { Margin = new Thickness(26, 4, 26, 18), LastChildFill = false };
        next = Pill("weiter \u2661", true, Advance);
        back = Pill("zurück", false, () => Go(at - 1));
        DockPanel.SetDock(next, System.Windows.Controls.Dock.Right);
        DockPanel.SetDock(back, System.Windows.Controls.Dock.Left);
        footer.Children.Add(next);
        footer.Children.Add(back);
        Grid.SetColumn(footer, 1);
        Grid.SetRow(footer, 1);
        all.Children.Add(footer);

        Plan();
        Go(0);
        Topmost = true;
        Closed += delegate
        {
            if (!finished) Skip();
            if (drop != null) drop();
        };
        Loaded += delegate
        {
            drop = global::Intro.Curtain(this);
            Activate();
            Focus();
        };
        KeyDown += (o, e) => { if (e.Key == Key.Enter && !e.IsRepeat && !(e.OriginalSource is TextBox)) { e.Handled = true; Advance(); } };
        // zum vorführen und testen: klickt sich selber durch
        if (Environment.GetEnvironmentVariable("ZACK_TOUR") == "1")
        {
            var tour = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
            tour.Tick += delegate
            {
                if (finished) tour.Stop();
                else if (at == steps.Count - 1 && fresh && !taught) { Tutorial(); Go(at + 1); }
                else Advance();
            };
            Closed += delegate { tour.Stop(); };
            tour.Start();
        }
    }

    void Advance() { if (at == steps.Count - 1) Finish(); else Go(at + 1); }

    void Add(string name, string title, string text, Action build) { steps.Add(new Step { Name = name, Title = title, Text = text, Build = build }); }

    void Plan()
    {
        if (fresh)
        {
            Add("hallo", "hallo, ich bin zack \u2661", "schön, dass du da bist. wir richten alles kurz zusammen ein. du kannst später jede sache in den einstellungen ändern.", () => { LanguagePicker(true); Hearts(); });
            Add("start", "wie soll ich starten?", "der mac-skin versteckt die taskleiste und wechselt das hintergrundbild. beim beenden ist alles wieder wie vorher.", () =>
            {
                Toggle("mac-skin (leiste, dock, schreibtisch)", wantSkin, on => wantSkin = on);
                Toggle("mit windows starten", wantAuto, on => wantAuto = on);
                Toggle("liquid glass (dickes 3d-glas)", Glas.On, Glas.Set);
                Head("suche öffnen mit");
                var note = new TextBlock { Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap };
                Pick(Hotkeys, hooks.ActiveKey == null ? Config.Get("hotkey", "alt") : hooks.ActiveKey(), key =>
                {
                    bool ok = hooks.SetHotkey(key);
                    note.Text = ok ? "" : Sprache.T("die kombi benutzt schon ein anderes programm");
                    return ok;
                });
                page.Children.Add(note);
            });
            Add("farben", "deine farbe, deine schrift", "gilt für suche, dock und menüs.", Looks);
            Add("hintergrund", "such dir einen hintergrund aus", "sichtbar mit mac-skin. die animierten bewegen sich.", Walls);
            Add("widgets", "deine widgets", "wähle, was nach der einrichtung auf dem desktop erscheint. widgets funktionieren auch ohne mac-skin.", () =>
            {
                foreach (var item in Widgets.Kinds)
                {
                    string id = item[0];
                    bool on;
                    if (!widgetChoices.TryGetValue(id, out on)) on = Widgets.Shown(id);
                    Toggle(item[1], on, value => widgetChoices[id] = value);
                }
            });
            Add("insel", "die insel oben", "musik, anrufe, timer, und was die ai grad macht.", () =>
            {
                Hint(Sprache.T("für ai-meldungen in den einstellungen unter ai den passenden prompt kopieren."));
                IslandPage();
            });
        }
        else
        {
            Add("neu", "zack kann jetzt mehr \u2661", "du hast grad geupdated. ich zeig dir nur die neuen sachen, deine einstellungen bleiben, wie sie sind.", Hearts);
            Add("ai", "die insel zeigt, was die ai macht", "claude, gpt und co. melden zwischenstände mit balken, fertig und fragen. befehle: zackctl hilfe.", () =>
            {
                Toggle("ai-status in der insel", Parts.On("ki"), on => { Parts.Set("ki", on); hooks.PartsChanged(); });
                Sounds();
            });
        }
        Add("ladescreen", "dein ladescreen", "beim start wischt ein licht alles frei. such dir theme und weg aus, oder mal selber.", IntroPage);
        if (fresh)
        {
            Add("tutorial?", "alles bereit \u2661", "willst du noch ein kurzes tutorial? vier seiten, was zack alles kann.", () =>
            {
                Tip(SearchKey(), "suche öffnen, tippen, enter. esc leert zuerst das feld und schließt dann.");
                var ask = Pill("ja, zeig mir alles", false, () => { Tutorial(); Go(at + 1); });
                ask.HorizontalAlignment = HorizontalAlignment.Center;
                ask.Margin = new Thickness(0, 34, 0, 0);
                if (!taught) page.Children.Add(ask);
            });
        }
        else Add("fertig", "alles bereit \u2661", "einstellungen findest du am symbol bei der uhr.", () => { Tip(SearchKey(), "suche öffnen, tippen, enter. esc leert zuerst das feld und schließt dann."); Hearts(); });
    }

    // die ton-auswahl, auch ohne die ganze insel-seite
    void Sounds()
    {
        Head("ton bei fertig und frage");
        bool pack = File.Exists(Island.XpNotify);
        var tones = new[] { new[] { "xp", "windows xp" }, new[] { "windows", "windows" }, new[] { "aus", "aus" } };
        Pick(pack ? tones : tones.Skip(1).ToArray(), Config.Get("ai-ton", pack ? "xp" : "windows"), v => { Config.Set("ai-ton", v); Island.AiSound(); return true; });
        if (pack) Toggle("xp-sounds beim hochfahren, an- und abmelden, herunterfahren", Config.Get("xp-sounds", "aus") == "an", on => Config.Set("xp-sounds", on ? "an" : "aus"));
    }

    // ein paar herzen, die reinploppen
    void Hearts()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 46, 0, 0) };
        var colors = new[] { Color.FromRgb(196, 160, 255), Color.FromRgb(255, 126, 189), Color.FromRgb(160, 205, 255) };
        for (int i = 0; i < colors.Length; i++)
        {
            double size = i == 1 ? 110 : 64;
            var heart = new System.Windows.Shapes.Path { Data = Geometry.Parse(IntroTheme.Heart), Fill = new SolidColorBrush(colors[i]), Stretch = Stretch.Uniform, Width = size, Height = size, Margin = new Thickness(12, 0, 12, 0), Stroke = Brushes.White, StrokeThickness = 3 };
            var pop = new ScaleTransform(1, 1);
            heart.RenderTransform = pop;
            heart.RenderTransformOrigin = new Point(0.5, 0.5);
            if (SystemParameters.ClientAreaAnimation)
            {
                pop.ScaleX = pop.ScaleY = 0;
                var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60 + 140 * i) };
                wait.Tick += delegate { wait.Stop(); Feder.Scale(pop, 1, 0.55, 0.55); };
                wait.Start();
            }
            row.Children.Add(heart);
        }
        page.Children.Add(row);
    }

    Border Pill(string text, bool main, Action click)
    {
        var b = new Border
        {
            Height = 38, MinWidth = 120, CornerRadius = new CornerRadius(19), Padding = new Thickness(22, 0, 22, 0), Cursor = Cursors.Hand,
            Background = main ? new SolidColorBrush(Color.FromRgb(236, 78, 150)) : card,
            Child = new TextBlock { Text = Sprache.T(text), FontSize = 14, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        Click(b, click);
        return b;
    }

    void Go(int to)
    {
        Title = Sprache.T("willkommen bei zack");
        ((TextBlock)back.Child).Text = Sprache.T("zurück");
        at = Math.Max(0, Math.Min(steps.Count - 1, to));
        var step = steps[at];
        nav.Children.Clear();
        nav.Children.Add(Light(Close));
        for (int i = 0; i < steps.Count; i++)
        {
            int target = i;
            var row = new Border
            {
                Height = 32, CornerRadius = new CornerRadius(16), Padding = new Thickness(12, 0, 0, 0), Margin = new Thickness(0, 1, 0, 1), Cursor = Cursors.Hand,
                Background = i == at ? new SolidColorBrush(Color.FromRgb(236, 78, 150)) : Brushes.Transparent,
                Child = new TextBlock { Text = (i < at ? "\u2661  " : "") + Sprache.T(steps[i].Name), FontSize = 13, Foreground = i == at ? Brushes.White : i < at ? fg : dim, VerticalAlignment = VerticalAlignment.Center },
            };
            Click(row, () => Go(target));
            nav.Children.Add(row);
        }
        page.Children.Clear();
        page.Children.Add(new TextBlock { Text = Sprache.T(step.Title), FontSize = 24, FontWeight = FontWeights.SemiBold, Foreground = fg, TextWrapping = TextWrapping.Wrap });
        page.Children.Add(new TextBlock { Text = Sprache.T(step.Text), FontSize = 13.5, Foreground = dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 14) });
        step.Build();
        scroll.ScrollToTop();
        ((TextBlock)next.Child).Text = Sprache.T(at == steps.Count - 1 ? "los gehts \u2661" : "weiter \u2661");
        back.Visibility = at == 0 ? Visibility.Hidden : Visibility.Visible;
        var rise = new TranslateTransform();
        page.RenderTransform = rise;
        Feder.Set(rise, TranslateTransform.YProperty, 14);
        Feder.To(rise, TranslateTransform.YProperty, 0, 0.4, 0.85);
        Feder.FadeIn(page, 0.35);
    }

    void Remember()
    {
        finished = true;
        try { File.WriteAllText(Flag, ""); }
        catch { MessageBox.Show(Sprache.T("in diesen ordner darf zack nicht schreiben. pack ihn woanders hin, z. b. in deine dokumente."), "zack"); }
        Config.Set("einfuehrung", Intro2.ToString());
    }

    // weggeklickt: beim neuen user nix am pc umstellen, und nicht nochmal nerven
    void Skip()
    {
        Remember();
        if (fresh && !hooks.Skin()) hooks.SetSkin(false);
    }

    void Finish()
    {
        if (finished) return;
        if (fresh)
            foreach (var item in widgetChoices)
                Config.Set("widget-" + item.Key, item.Value ? "an" : "aus");
        Remember();
        // das große reveal: erst schwarz drüber, dann darunter alles umstellen, dann aufwischen
        var reveal = (!fresh || wantSkin) && global::Intro.On && SystemParameters.ClientAreaAnimation ? global::Intro.Reveal() : null;
        Close();
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, (Action)delegate
        {
            if (fresh)
            {
                hooks.SetAutoStart(wantAuto);
                hooks.SetSkin(wantSkin);
            }
            if (reveal != null) reveal.Ready();
        });
    }
}
