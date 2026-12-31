// die einstellungs-app: links die bereiche, rechts die schalter. alles wirkt sofort
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

// was die app am laufenden zack umstellen kann
public class Hooks
{
    public Func<bool> AutoStart, Skin, Island;
    public Action<bool> SetAutoStart, SetSkin, SetIsland;
    public Func<string, bool> SetHotkey;      // false = tastenkombi ist schon belegt
    public Action PartsChanged, Rebuild, FontChanged, WallChanged, TimersChanged, Intro, DrawPath, TestAi, Umzug;
}

public partial class SettingsWindow : Window
{
    public static readonly string[][] Hotkeys =
    {
        new[] { "alt", "alt + leertaste" }, new[] { "strg", "strg + leertaste" }, new[] { "strgalt", "strg + alt + leertaste" },
    };

    readonly Hooks hooks;
    readonly StackPanel nav = new StackPanel { Margin = new Thickness(10, 16, 10, 10) };
    readonly StackPanel page = new StackPanel { Margin = new Thickness(26, 20, 26, 20) };
    readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    Brush fg, dim, card;
    readonly Dictionary<string, Border> tabs = new Dictionary<string, Border>();
    readonly Dictionary<string, ImageSource> previews = new Dictionary<string, ImageSource>();

    public SettingsWindow(Hooks hooks)
    {
        this.hooks = hooks;
        Title = Sprache.T("zack einstellungen");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Width = 720;
        Height = Math.Min(540, SystemParameters.WorkArea.Height - 40);
        FontFamily = Mac.Ui;
        bool light = global::Skin.Light();
        fg = new SolidColorBrush(light ? Color.FromRgb(28, 28, 30) : Color.FromRgb(245, 245, 247));
        dim = new SolidColorBrush(light ? Color.FromRgb(110, 110, 116) : Color.FromRgb(160, 160, 168));
        card = new SolidColorBrush(light ? Color.FromArgb(18, 0, 0, 0) : Color.FromArgb(22, 255, 255, 255));

        var all = new Grid();
        all.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
        all.ColumnDefinitions.Add(new ColumnDefinition());
        all.Children.Add(new Border { Background = card, CornerRadius = new CornerRadius(20, 0, 0, 20), Child = nav });
        scroll.Content = page;
        var bars = new ListBox();
        Dark(bars);
        scroll.Resources.MergedDictionaries.Add(bars.Resources.MergedDictionaries[0]);
        scroll.Margin = new Thickness(0, 34, 6, 8);
        Grid.SetColumn(scroll, 1);
        all.Children.Add(scroll);

        nav.Children.Add(Light(Close));

        Tab("allgemein", "\uE713", General);
        Tab("aussehen", "\uE790", Looks);
        Tab("anpassen", "\uE771", Customize);
        Tab("insel", "\uE7F4", IslandPage);
        Tab("ai", "\uE99A", AiPage);
        Tab("dock", "\uE71D", DockPage);
        Tab("hintergrund", "\uE91B", Walls);
        Tab("ladescreen", "\uE768", IntroPage);

        var frame = new Border
        {
            CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(60, 128, 128, 128)),
            Background = new SolidColorBrush(light ? Color.FromRgb(244, 244, 246) : Color.FromRgb(30, 30, 36)), Child = all,
        };
        frame.MouseLeftButtonDown += (o, e) => DragMove();
        Content = frame;
        KeyDown += (o, e) => { if (e.Key == Key.Escape) Close(); };
        Show("allgemein", General);
    }

    // der rote schließen-knopf wie beim mac, das x kommt beim drüberfahren
    public static Border Light(Action close)
    {
        var x = Mac.Glyph("\uE8BB", 7, new SolidColorBrush(Color.FromRgb(90, 20, 15)));
        x.Visibility = Visibility.Hidden;
        var b = new Border
        {
            Width = 13, Height = 13, CornerRadius = new CornerRadius(6.5), Background = new SolidColorBrush(Color.FromRgb(255, 95, 87)),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(6, 0, 0, 16), Cursor = Cursors.Hand, Child = x,
        };
        b.MouseEnter += delegate { x.Visibility = Visibility.Visible; };
        b.MouseLeave += delegate { x.Visibility = Visibility.Hidden; };
        Click(b, close);
        return b;
    }

    void Tab(string name, string glyph, Action build)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var color = name == "allgemein" ? Color.FromRgb(142, 142, 147) : name == "aussehen" ? Color.FromRgb(175, 82, 222) : name == "anpassen" ? Color.FromRgb(255, 149, 0)
            : name == "insel" ? Color.FromRgb(72, 72, 78) : name == "ai" ? Color.FromRgb(94, 92, 230) : name == "dock" ? Color.FromRgb(0, 122, 255)
            : name == "hintergrund" ? Color.FromRgb(50, 173, 230) : Color.FromRgb(255, 45, 85);
        row.Children.Add(new Border
        {
            Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = new LinearGradientBrush(Color.Add(color, Color.FromArgb(0, 28, 28, 28)), color, 90), Child = Mac.Glyph(glyph, 12, Brushes.White),
        });
        row.Children.Add(new TextBlock { Text = Sprache.T(name), Foreground = fg, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
        var b = new Border { Height = 34, CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 0, 0, 0), Margin = new Thickness(0, 1, 0, 1), Background = Brushes.Transparent, Cursor = Cursors.Hand, Child = row };
        Click(b, () => Show(name, build));
        tabs[name] = b;
        nav.Children.Add(b);
    }

    void Show(string name, Action build)
    {
        foreach (var t in tabs)
        {
            bool on = t.Key == name;
            t.Value.Background = on ? (Brush)Config.Accent : Brushes.Transparent;
            var row = (StackPanel)t.Value.Child;
            foreach (var text in row.Children.OfType<TextBlock>()) text.Foreground = on ? Brushes.White : fg;
        }
        page.Children.Clear();
        group = null;
        page.Children.Add(new TextBlock { Text = Sprache.T(name), FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = fg, Margin = new Thickness(0, 0, 0, 12) });
        scroll.ScrollToTop();
        build();
    }

    // klicks auf bedienelemente sollen nicht als fenster-ziehen zählen
    static void Click(UIElement e, Action action)
    {
        e.MouseLeftButtonDown += (o, a) => a.Handled = true;
        e.MouseLeftButtonUp += (o, a) => { a.Handled = true; action(); };
    }

    Border group;

    void Row(FrameworkElement content)
    {
        var last = page.Children.Count > 0 ? page.Children[page.Children.Count - 1] : null;
        if (group == null || last != group)
        {
            group = new Border { Background = card, CornerRadius = new CornerRadius(11), Padding = new Thickness(13, 3, 13, 3), Margin = new Thickness(0, 0, 0, 2), Child = new StackPanel() };
            page.Children.Add(group);
        }
        var rows = (StackPanel)group.Child;
        if (rows.Children.Count > 0) rows.Children.Add(new Border { Height = 1, Background = card });
        rows.Children.Add(content);
    }

    void Head(string text) { page.Children.Add(new TextBlock { Text = Sprache.T(text), Foreground = dim, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 16, 0, 6) }); }

    void Toggle(string name, bool on, Action<bool> set)
    {
        var knob = new Ellipse { Width = 18, Height = 18, Fill = Brushes.White, Margin = new Thickness(2, 0, 2, 0), VerticalAlignment = VerticalAlignment.Center };
        var track = new Border { Width = 38, Height = 22, CornerRadius = new CornerRadius(11), Child = knob };
        Action draw = () =>
        {
            track.Background = on ? new SolidColorBrush(Color.FromRgb(48, 209, 88)) : new SolidColorBrush(Color.FromArgb(90, 128, 128, 128));
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        };
        draw();
        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, MinHeight = 34 };
        DockPanel.SetDock(track, System.Windows.Controls.Dock.Right);
        row.Children.Add(track);
        row.Children.Add(new TextBlock { Text = Sprache.T(name), Foreground = fg, FontSize = 13.5, VerticalAlignment = VerticalAlignment.Center });
        Click(row, () => { on = !on; draw(); set(on); });
        Row(row);
    }

    // auswahl aus ein paar werten, als reihe von knöpfen
    void Pick(string[][] options, string current, Func<string, bool> set, string label = null)
    {
        var row = new WrapPanel();
        var all = new List<Border>();
        foreach (var option in options)
        {
            var key = option[0];
            var text = new TextBlock { Text = Sprache.T(option[1]), FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Height = 25, CornerRadius = new CornerRadius(6), Padding = new Thickness(13, 0, 13, 0), Margin = new Thickness(1), Cursor = Cursors.Hand, Child = text, Tag = key };
            all.Add(b);
            row.Children.Add(b);
        }
        Action mark = () =>
        {
            foreach (var b in all)
            {
                bool on = (string)b.Tag == current;
                b.Background = on ? (Brush)Config.Accent : Brushes.Transparent;
                ((TextBlock)b.Child).Foreground = on ? Brushes.White : fg;
            }
        };
        foreach (var b in all)
        {
            var chip = b;
            Click(chip, () => { if (set((string)chip.Tag)) { current = (string)chip.Tag; mark(); } });
        }
        mark();
        var control = new Border { Background = card, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Margin = new Thickness(0, 7, 0, 7), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = row };
        if (label == null) { Row(control); return; }
        // wie am mac: beschriftung links, schalter rechts
        row.MaxWidth = 290;
        var line = new DockPanel { MinHeight = 38 };
        control.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(control, System.Windows.Controls.Dock.Right);
        line.Children.Add(control);
        line.Children.Add(new TextBlock { Text = Sprache.T(label), Foreground = fg, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
        Row(line);
    }

    // eine zeile: überschrift, auswahl, speichern und sofort anwenden
    void Option(string head, string key, string fallback, Action apply, params string[] pairs)
    {
        var options = new string[pairs.Length / 2][];
        for (int i = 0; i < options.Length; i++) options[i] = new[] { pairs[2 * i], pairs[2 * i + 1] };
        Pick(options, Config.Get(key, fallback), v => { Config.Set(key, v); if (apply != null) apply(); return true; }, head);
    }

    void Customize()
    {
        Action widgets = Widgets.Reload;
        Head("downloads-ordner");
        var path = new TextBlock { Text = Ordner.Downloads, Foreground = fg, FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) };
        page.Children.Add(path);
        Pick(new[] { new[] { "waehlen", "ordner wählen …" }, new[] { "standard", "wie in windows" } }, "", v =>
        {
            if (v == "waehlen")
                using (var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = Ordner.Downloads })
                {
                    if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return false;
                    Config.Set("downloads-ordner", dialog.SelectedPath);
                }
            else Config.Set("downloads-ordner", "");
            path.Text = Ordner.Downloads;
            return false;
        });
        Head("bewegung");
        Option("animationen: tempo", "anim-tempo", "normal", null, "ruhig", "ruhig", "normal", "normal", "flott", "flott", "aus", "aus");
        Option("animationen: nachfedern", "anim-federn", "normal", null, "keins", "keins", "normal", "normal", "viel", "viel");
        Option("widgets heben sich unter der maus", "widget-hover", "an", widgets, "an", "an", "aus", "aus");
        Head("downloads-stapel");
        Option("dateien im stapel", "stapel-anzahl", "6", null, "4", "4", "6", "6", "8", "8", "12", "12");
        Option("form vom stapel", "stapel-bogen", "an", null, "an", "bogen", "aus", "gerade");
        Option("widget-größe", "widget-groesse", "mittel", Widgets.Resize, "klein", "klein", "mittel", "mittel", "gross", "groß");
        Option("widget-ecken", "widget-ecken", "rund", widgets, "eckig", "eckig", "rund", "rund", "kreis", "sehr rund");
        Head("aussehen der widgets");
        Option("widget-stil", "widget-stil", "normal", widgets, "normal", "normal", "klar", "klarsicht", "getoent", "getönt");
        Option("widget-hintergrund", "widget-deckkraft", "mittel", widgets, "leicht", "durchsichtig", "mittel", "mittel", "dunkel", "dunkel");
        Option("widgets festhalten", "widget-fest", "aus", null, "aus", "verschiebbar", "an", "fest");
        Option("uhr: zifferblatt", "uhr-blatt", "hell", widgets, "hell", "hell", "dunkel", "dunkel");
        Option("uhr: sekundenzeiger", "uhr-sekunden", "gleiten", widgets, "gleiten", "gleiten", "ticken", "ticken", "aus", "aus");
        Option("fokus-modus: wie dunkel", "fokus-staerke", "150", () => { if (Fokus.On) { Fokus.Toggle(); Fokus.Toggle(); } }, "90", "leicht", "150", "mittel", "210", "stark");
        Option("screenshot-vorschau: wo", "schnappschuss-seite", "rechts", null, "links", "unten links", "rechts", "unten rechts");
        Option("screenshot-vorschau: wie groß", "schnappschuss-groesse", "mittel", null, "klein", "klein", "mittel", "mittel", "gross", "groß");
        Option("screenshot-vorschau: wie lange", "schnappschuss-dauer", "6", null, "3", "3 s", "6", "6 s", "12", "12 s", "0", "bleibt");
        Action bar = hooks.WallChanged; // baut leiste und dock neu auf
        Head("menüleiste");
        Option("stil der leiste", "leiste-stil", "klar", bar, "klar", "durchsichtig", "glas", "glas", "dunkel", "dunkel");
        Option("uhr in der leiste", "leiste-stunden", Sprache.En ? "12" : "24", bar, "24", "24 h", "12", "12 h");
        Option("sekunden in der leiste", "leiste-sekunden", "aus", bar, "aus", "aus", "an", "an");
        Option("datum in der leiste", "leiste-datum", "an", bar, "an", "an", "aus", "aus");
        Option("dock-hintergrund", "dock-hintergrund", "mittel", bar, "aus", "unsichtbar", "leicht", "durchsichtig", "mittel", "normal", "getoent", "getönt");
        Option("dock-ecken", "dock-ecken", "rund", bar, "eckig", "eckig", "rund", "rund", "kreis", "sehr rund");
        Head("alles zurücksetzen");
        Pick(new[] { new[] { "ja", "anpassungen auf standard" } }, "", v =>
        {
            foreach (var pair in new[] { "downloads-ordner=", "stapel-anzahl=6", "stapel-bogen=an", "widget-groesse=mittel", "widget-ecken=rund", "widget-deckkraft=mittel", "widget-fest=aus", "uhr-blatt=hell", "uhr-sekunden=gleiten", "fokus-staerke=150", "schnappschuss-seite=rechts", "schnappschuss-groesse=mittel", "schnappschuss-dauer=6", "leiste-stunden=" + (Sprache.En ? "12" : "24"), "leiste-sekunden=aus", "leiste-datum=an", "dock-hintergrund=mittel", "anim-tempo=normal", "anim-federn=normal", "widget-hover=an", "leiste-stil=klar", "widget-stil=normal", "dock-ecken=rund" })
                Config.Set(pair.Split('=')[0], pair.Split('=')[1]);
            Widgets.Reload();
            hooks.WallChanged();
            Show("anpassen", Customize);
            return false;
        });
    }

    void General()
    {
        Toggle("mit windows starten", hooks.AutoStart(), hooks.SetAutoStart);
        Toggle("mac-skin (leiste, dock, schreibtisch)", hooks.Skin(), hooks.SetSkin);
        Toggle("liquid glass (dickes 3d-glas)", Glas.On, Glas.Set);
        Head("sprache");
        Pick(new[] { new[] { "de", "deutsch" }, new[] { "en", "english" } }, Config.Get("sprache", "de"), key => { Config.Set("sprache", key); return true; });
        page.Children.Add(new TextBlock { Text = Sprache.T("gilt nach einem neustart von zack"), Foreground = dim, FontSize = 12 });
        Toggle(Sprache.T("vorschau nach screenshots"), Config.Get("schnappschuss", "an") == "an", on => Config.Set("schnappschuss", on ? "an" : "aus"));
        Toggle("zack selbst updaten", Config.Get("auto-update", "an") == "an", on => Config.Set("auto-update", on ? "an" : "aus"));
        Head("mitteilungen");
        Toggle(Sprache.T("karte, wenn ein download fertig ist"), Config.Get("download-karte", "an") == "an", on => Config.Set("download-karte", on ? "an" : "aus"));
        Toggle(Sprache.T("karte, wenn ein stick eingesteckt wird"), Config.Get("stick-karte", "an") == "an", on => Config.Set("stick-karte", on ? "an" : "aus"));
        Head("widgets");
        foreach (var k in Widgets.Kinds) { var id = k[0]; Toggle(k[1], Widgets.Shown(id), on => Widgets.Set(id, on)); }
        Option("mission control mit strg+alt+pfeil hoch", "mission-taste", "an", Zack.ExtraKeys, "an", "an", "aus", "aus");
        Option("notiz/erinnerung mit strg+alt+n", "merker-taste", "an", Zack.ExtraKeys, "an", "an", "aus", "aus");
        Head("aktive ecke unten rechts");
        Pick(new[] { new[] { "aus", "aus" }, new[] { "fenster", "mission control" }, new[] { "desktop", "schreibtisch" } }, Config.Get("ecke", "aus"), key => { Config.Set("ecke", key); return true; });
        Head("suche öffnen mit");
        var note = new TextBlock { Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Pick(Hotkeys, Config.Get("hotkey", "alt"), key =>
        {
            bool ok = hooks.SetHotkey(key);
            note.Text = ok ? "" : Sprache.T("die kombi benutzt schon ein anderes programm");
            return ok;
        });
        page.Children.Add(note);
        Head("websuche mit");
        Pick(Config.Engines, Config.Get("suchmaschine", "duckduckgo"), key => { Config.Set("suchmaschine", key); return true; });
        Head("platz auf c:");
        var move = new Border { Height = 34, CornerRadius = new CornerRadius(10), Background = card, Cursor = Cursors.Hand,
            Child = new TextBlock { Text = Sprache.T("programme umziehen …"), Foreground = fg, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Click(move, () => hooks.Umzug());
        page.Children.Add(move);
    }

    static void Dark(ListBox list)
    {
        const string xaml = "<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>"
            + "<Style TargetType='ListBoxItem'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ListBoxItem'>"
            + "<Border x:Name='b' Background='Transparent' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border>"
            + "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#22FFFFFF'/></Trigger>"
            + "<Trigger Property='IsSelected' Value='True'><Setter TargetName='b' Property='Background' Value='#44FFFFFF'/></Trigger></ControlTemplate.Triggers>"
            + "</ControlTemplate></Setter.Value></Setter></Style>"
            + "<Style TargetType='ScrollBar'><Setter Property='Width' Value='8'/><Setter Property='MinWidth' Value='8'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>"
            + "<Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'>"
            + "<Border Background='#55FFFFFF' CornerRadius='4'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>"
            + "</ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>";
        list.Resources.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(xaml));
    }

    void Looks()
    {
        Head("akzentfarbe");
        var swatches = new WrapPanel();
        var input = new TextBox
        {
            Width = 190, Height = 30, FontSize = 13, Text = Config.Hex(Config.Accent.Color), Foreground = fg, CaretBrush = fg, Background = card,
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        var sample = new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Config.Accent, Margin = new Thickness(10, 0, 10, 0) };
        var note = new TextBlock { Foreground = dim, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Text = Sprache.T("hex oder rgb, dann enter") };
        Action<Color> use = c =>
        {
            Config.SetAccent(c);
            input.Text = Config.Hex(c);
            note.Text = Sprache.T("übernommen");
        };
        foreach (var hex in new[] { Config.Blue, "#BF5AF2", "#FF375F", "#FF453A", "#E8710A", "#C99700", "#28A745", "#6E727C" })
        {
            var color = Config.Parse(hex).Value;
            var dot = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = new SolidColorBrush(color), Margin = new Thickness(0, 0, 10, 8), Cursor = Cursors.Hand };
            Click(dot, () => use(color));
            swatches.Children.Add(dot);
        }
        page.Children.Add(swatches);
        Action typed = () =>
        {
            var c = Config.Parse(input.Text);
            if (c == null) note.Text = Sprache.T("versteh ich nicht. z. b. #ff6600 oder 255, 102, 0");
            else use(c.Value);
        };
        input.KeyDown += (o, e) => { if (e.Key == Key.Enter) { typed(); e.Handled = true; } };
        input.MouseLeftButtonDown += (o, e) => e.Handled = true;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(input);
        row.Children.Add(sample);
        row.Children.Add(note);
        page.Children.Add(row);

        Head("schriftart (suche, insel, dock, menüs)");
        var filter = new TextBox
        {
            Height = 30, FontSize = 13, Foreground = fg, CaretBrush = fg, Background = card, BorderThickness = new Thickness(0),
            Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        var list = new ListBox { Height = 190, Background = card, BorderThickness = new Thickness(0), Foreground = fg, Margin = new Thickness(0, 6, 0, 0) };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        Dark(list);
        var names = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n).ToList();
        names.Insert(0, Mac.Standard);
        string chosen = Config.Get("schrift", Mac.Standard);
        bool filling = false;
        Action fill = () =>
        {
            filling = true;
            list.Items.Clear();
            var q = filter.Text.Trim();
            foreach (var n in names.Where(n => n.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
            {
                var item = new ListBoxItem { Content = n, Tag = n, FontSize = 14, Padding = new Thickness(8, 4, 8, 4), Foreground = fg };
                item.FontFamily = n == Mac.Standard ? Mac.Default : new FontFamily(n);
                list.Items.Add(item);
                if (n == chosen) list.SelectedItem = item;
            }
            filling = false;
        };
        list.SelectionChanged += delegate
        {
            var item = list.SelectedItem as ListBoxItem;
            if (filling || item == null) return;
            chosen = (string)item.Tag;
            Config.Set("schrift", chosen);
            FontFamily = Mac.Ui;
            hooks.FontChanged();
        };
        list.MouseLeftButtonDown += (o, e) => e.Handled = true;
        filter.MouseLeftButtonDown += (o, e) => e.Handled = true;
        filter.TextChanged += delegate { fill(); };
        fill();
        page.Children.Add(new TextBlock { Text = Sprache.T("tippen zum suchen"), Foreground = dim, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 3) });
        page.Children.Add(filter);
        page.Children.Add(list);
    }

    void IslandPage()
    {
        Toggle("insel oben anzeigen", hooks.Island(), hooks.SetIsland);
        Head("was sie zeigt");
        foreach (var p in Parts.All)
        {
            var key = p[0];
            Toggle(p[1], Parts.On(key), on => { Parts.Set(key, on); hooks.PartsChanged(); });
        }
        bool pack = System.IO.File.Exists(Island.XpNotify);
        if (pack) Toggle("xp-sounds beim hochfahren, an- und abmelden, herunterfahren", Config.Get("xp-sounds", "aus") == "an", on => Config.Set("xp-sounds", on ? "an" : "aus"));
        Head("timer-knöpfe (minuten)");
        Pick(new[] { new[] { "1,3,5", "1 · 3 · 5" }, new[] { "5,10,25", "5 · 10 · 25" }, new[] { "15,30,60", "15 · 30 · 60" } },
            Config.Get("timer", "5,10,25"), v => { Config.Set("timer", v); hooks.TimersChanged(); return true; });
    }

    // textfeld, das beim tippen speichert
    void Field(string key, string fallback)
    {
        var input = new TextBox
        {
            Height = 30, FontSize = 13, Text = Config.Get(key, fallback), Foreground = fg, CaretBrush = fg, Background = card,
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 120,
        };
        input.MouseLeftButtonDown += (o, e) => e.Handled = true;
        input.TextChanged += delegate { Config.Set(key, input.Text.Replace("\r", " ").Replace("\n", " ")); };
        page.Children.Add(input);
    }

    void Choice(string title, string key, string fallback, params string[] pairs)
    {
        Head(title);
        var options = new List<string[]>();
        for (int i = 0; i + 1 < pairs.Length; i += 2) options.Add(new[] { pairs[i], pairs[i + 1] });
        Pick(options.ToArray(), Config.Get(key, fallback), v => { Config.Set(key, v); return true; });
    }

    void IntroPage()
    {
        Toggle(Sprache.T("ladescreen beim start (mit mac-skin)"), Config.Get("intro", "an") == "an", on => Config.Set("intro", on ? "an" : "aus"));
        Head("theme");
        Pick(IntroTheme.All.Select(t => new[] { t.Key, t.Name }).ToArray(), IntroTheme.Now.Key, v => { Config.Set("intro-stil", v); return true; });
        Choice("art", "intro-weg", "streifen", "streifen", Sprache.T("3 streifen"), "pfad", Sprache.T("mein pfad"));
        var paint = new Border { Height = 34, CornerRadius = new CornerRadius(10), Background = card, Cursor = Cursors.Hand,
            Child = new TextBlock { Text = Sprache.T("pfad zeichnen"), Foreground = fg, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Click(paint, () => hooks.DrawPath());
        page.Children.Add(paint);
        Choice(Sprache.T("farbe vom streifen"), "intro-farbe", "akzent", "akzent", "akzentfarbe", "#FFFFFF", Sprache.T("weiß"), "#0A84FF", "blau", "#BF5AF2", "lila", "#FF375F", "pink", "#FF9F0A", "orange", "#30D158", Sprache.T("grün"));
        page.Children.Add(new TextBlock { Text = Sprache.T("oder eigene farbe (hex oder rgb)"), Foreground = dim, FontSize = 11.5, Margin = new Thickness(0, 2, 0, 3) });
        Field("intro-farbe", "akzent");
        Choice(Sprache.T("bildrate (höchstens so viel, wie dein monitor kann)"), "intro-fps", "144", "60", "60 fps", "90", "90", "120", "120", "144", "144");
        Choice("tempo", "intro-tempo", "normal", "gemuetlich", Sprache.T("gemütlich"), "normal", "normal", "flott", "flott");
        Choice(Sprache.T("breite vom streifen"), "intro-breite", "normal", "schmal", "schmal", "normal", "normal", "breit", "breit");
        Head("danach");
        Toggle("anmelde-ton", Config.Get("intro-ton", "an") == "an", on => Config.Set("intro-ton", on ? "an" : "aus"));
        Toggle("willkommens-banner", Config.Get("intro-banner", "an") == "an", on => Config.Set("intro-banner", on ? "an" : "aus"));
        Field("intro-text", global::Intro.Welcome);
        Choice(Sprache.T("banner bleibt"), "intro-dauer", "4", "2", "2 s", "4", "4 s", "7", "7 s");

        var go = new Border { Height = 34, CornerRadius = new CornerRadius(10), Background = Config.Accent, Cursor = Cursors.Hand, Margin = new Thickness(0, 14, 0, 0),
            Child = new TextBlock { Text = Sprache.T("vorschau abspielen"), Foreground = Brushes.White, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        Click(go, () => hooks.Intro());
        page.Children.Add(go);
    }

    void DockPage()
    {
        Head("symbolgröße");
        Pick(new[] { new[] { "klein", "klein" }, new[] { "mittel", "mittel" }, new[] { "gross", "groß" } },
            Config.Get("dock-groesse", "mittel"), v => { Config.Set("dock-groesse", v); hooks.Rebuild(); return true; });
        Head("lupe beim drüberfahren");
        Pick(new[] { new[] { "aus", "aus" }, new[] { "normal", "normal" }, new[] { "stark", "stark" } },
            Config.Get("dock-lupe", "normal"), v => { Config.Set("dock-lupe", v); hooks.Rebuild(); return true; });
        page.Children.Add(new TextBlock { Text = Sprache.T("das dock gibts nur mit eingeschaltetem mac-skin."), Foreground = dim, FontSize = 12, Margin = new Thickness(0, 14, 0, 0) });
    }

    // theme = hintergrund und akzentfarbe zusammen: schlüssel, name, wand, farbe
    static readonly string[][] ThemeSets =
    {
        new[] { "mitternacht", "wellen", "#0A64E6" }, new[] { "lagune", "ozean", "#0FB5AE" }, new[] { "abendrot", "daemmerung", "#FF7A3D" },
        new[] { "aurora", "polarlicht", "#30D158" }, new[] { "kosmos", "nebel", "#BF5AF2" }, new[] { "gipfel", "berge", "#5E8BFF" },
        new[] { "frost", "schnee", "#64C8FF" }, new[] { "mono", "grafit", "#8E8E93" },
    };

    void Walls()
    {
        Head("themes");
        var now = ThemeSets.FirstOrDefault(l => l[1] == Scene.Choice && l[2] == Config.Hex(Config.Accent.Color));
        Pick(ThemeSets.Select(l => new[] { l[0], Sprache.T(l[0]) }).ToArray(), now == null ? "" : now[0], key =>
        {
            var look = ThemeSets.First(l => l[0] == key);
            Scene.Choice = look[1];
            Config.SetAccent(Config.Parse(look[2]).Value);
            hooks.WallChanged();
            return true;
        });
        Head("hintergrund");
        var grid = new WrapPanel();
        var tiles = new Dictionary<string, Border>();
        Action mark = () =>
        {
            foreach (var t in tiles) t.Value.BorderBrush = t.Key == Scene.Choice ? (Brush)Config.Accent : Brushes.Transparent;
        };
        foreach (var s in Scene.All)
        {
            var key = s[0];
            ImageSource img;
            if (!previews.TryGetValue(key, out img)) previews[key] = img = global::Skin.Preview(key);
            var tile = new Border
            {
                Width = 152, Height = 86, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(3),
                Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill }, Cursor = Cursors.Hand,
            };
            var box = new StackPanel { Margin = new Thickness(0, 0, 8, 10) };
            box.Children.Add(tile);
            box.Children.Add(new TextBlock { Text = s[1], Foreground = fg, FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
            Click(box, () => { Scene.Choice = key; mark(); hooks.WallChanged(); });
            tiles[key] = tile;
            grid.Children.Add(box);
        }
        mark();
        page.Children.Add(grid);
        page.Children.Add(new TextBlock
        {
            Text = Sprache.T("sichtbar mit mac-skin. animierte halten an, wenn der desktop verdeckt ist, brauchen sonst aber spürbar mehr leistung als standbilder."),
            Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0),
        });
    }
}
