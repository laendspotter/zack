// einstellungen › widgets: oben wählen, für welches, darunter aussehen, farbe und einrasten
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class SettingsWindow
{
    string widgetId = ""; // leer = alle

    public void ShowWidget(string id)
    {
        widgetId = id;
        Show("widgets", WidgetPage);
    }

    void Again() { double at = scroll.VerticalOffset; Show("widgets", WidgetPage); scroll.ScrollToVerticalOffset(at); }

    void Look(string head, string key, string fallback, params string[] pairs)
    {
        var options = new List<string[]>();
        for (int i = 0; i < pairs.Length; i += 2) options.Add(new[] { pairs[i], pairs[i + 1] });
        Pick(options.ToArray(), widgetId == "" ? Config.Get("widget-" + key, fallback) : Widgets.Opt(widgetId, key, fallback), v => { Widgets.Style(widgetId, key, v); return true; }, head);
    }

    void WidgetPage()
    {
        bool all = widgetId == "";
        var who = new List<string[]> { new[] { "", "alle" } };
        who.AddRange(Widgets.Kinds);
        Head("welches widget?");
        Pick(who.ToArray(), widgetId, v => { ShowWidget(v); return false; });
        Hint(Sprache.T(all ? "gilt für alle und überschreibt einzelne anpassungen." : "gilt nur für dieses widget."));

        if (all)
        {
            Head("auf dem desktop");
            foreach (var k in Widgets.Kinds) { var id = k[0]; Toggle(k[1], Widgets.Shown(id), on => Widgets.Set(id, on)); }
            Head("fertige looks");
            Pick(Array.ConvertAll(Widgets.Looks, l => new[] { l[0], l[1] }), "", v => { Widgets.UseLook(v); Again(); return false; });
        }
        else Toggle("anzeigen", Widgets.Shown(widgetId), on => Widgets.Set(widgetId, on));

        if (!all) Own();

        Head("kachel");
        Look("stil", "stil", "normal", "normal", "glas", "klar", "klarsicht", "getoent", "getönt", "verlauf", "verlauf", "hell", "hell", "schwarz", "schwarz", "neon", "neon", "ohne", "ohne kachel");
        Look("größe", "groesse", "mittel", "klein", "klein", "mittel", "mittel", "gross", "groß", "riesig", "riesig");
        Look("ecken", "ecken", "rund", "eckig", "eckig", "weich", "weich", "rund", "rund", "kreis", "sehr rund");
        Look("deckkraft", "deckkraft", "mittel", "leicht", "durchsichtig", "mittel", "mittel", "dunkel", "deckend");
        Look("schrift", "schrift", "zack", "zack", "wie zack", "schmal", "schmal", "serif", "serif", "mono", "mono", "hand", "handschrift");
        Head("farbe");
        WidgetColor();

        if (all || widgetId == "uhr")
        {
            Head("uhr");
            Action redo = () => Widgets.Redo("uhr", false);
            Option("zifferblatt", "uhr-blatt", "hell", redo, "hell", "hell", "dunkel", "dunkel", "farbe", "in farbe", "minimal", "minimal", "digital", "digital");
            Option("sekunden", "uhr-sekunden", "gleiten", redo, "gleiten", "gleiten", "ticken", "ticken", "aus", "aus");
        }
        if (all || widgetId == "system")
        {
            Head("system");
            Option("ringe", "system-ringe", "bunt", () => Widgets.Redo("system", false), "bunt", "bunt", "farbe", "in farbe", "schlicht", "schlicht");
        }
        if (!all)
        {
            Head("zurücksetzen");
            Pick(new[] { new[] { "ja", "wie alle anderen" } }, "", v => { Widgets.LikeAll(widgetId); Again(); return false; });
            return;
        }
        Head("einrasten");
        Option("beim ziehen", "widget-rasten", "magnet", null, "magnet", "magnetisch", "raster", "raster", "aus", "aus");
        Option("abstand", "widget-abstand", "normal", Widgets.Arrange, "eng", "eng", "normal", "normal", "weit", "weit");
        Option("widgets festhalten", "widget-fest", "aus", null, "aus", "verschiebbar", "an", "fest");
        Option("widgets heben sich unter der maus", "widget-hover", "an", Widgets.Reload, "an", "an", "aus", "aus");
        Pick(new[] { new[] { "ja", "alle neu anordnen" }, new[] { "standard", "widgets auf standard" } }, "", v =>
        {
            if (v == "ja") { Widgets.Arrange(); return false; }
            foreach (var pair in new[] { "widget-rasten=magnet", "widget-abstand=normal", "widget-fest=aus", "widget-hover=an", "uhr-blatt=hell", "uhr-sekunden=gleiten", "system-ringe=bunt" })
                Config.Set(pair.Split('=')[0], pair.Split('=')[1]);
            Widgets.UseLook("standard");
            Widgets.Style("", "groesse", "mittel");
            Again();
            return false;
        });
        Hint(Sprache.T("alt halten = frei verschieben. liegt was im weg, rutscht das widget auf den nächsten freien platz."));
    }

    // was nur dieses eine widget kann
    void Own()
    {
        var id = widgetId;
        Action redo = () => Widgets.Redo(id, false);
        if (id == "wetter") { Head("stadt"); Saved("wetter-ort", "", redo); Hint(Sprache.T("mit enter übernehmen. die stadt geht an open-meteo.com, sonst nix.")); }
        if (id == "countdown")
        {
            Head("worauf wartest du?");
            Saved("countdown-name", "", redo);
            Head("wann?");
            Saved("countdown-datum", "", redo);
            Hint(Sprache.T("z. b. 24.12. (jedes jahr) oder 24.12.2027, dann enter"));
        }
        if (id == "foto")
        {
            Head("foto");
            var path = new TextBlock { Text = Config.Get("foto-pfad", ""), Foreground = dim, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(4, 0, 0, 5) };
            page.Children.Add(path);
            Pick(new[] { new[] { "bild", "foto wählen …" }, new[] { "ordner", "ordner wählen …" } }, "", v =>
            {
                string got = null;
                if (v == "bild")
                    using (var d = new System.Windows.Forms.OpenFileDialog { Filter = "fotos|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.heic" }) { if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) got = d.FileName; }
                else
                    using (var d = new System.Windows.Forms.FolderBrowserDialog()) { if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) got = d.SelectedPath; }
                if (got == null) return false;
                Config.Set("foto-pfad", got);
                path.Text = got;
                redo();
                return false;
            });
            Option("nächstes foto nach", "foto-tempo", "60", redo, "15", "15 s", "60", "1 min", "600", "10 min", "3600", "1 h");
        }
        if (id == "weltuhr")
        {
            Head("städte (höchstens 4)");
            foreach (var t in Widgets.Towns)
            {
                var town = t[0];
                Toggle(t[1], Widgets.Chosen.Contains(town), on =>
                {
                    var now = Widgets.Chosen;
                    now.Remove(town);
                    if (on && now.Count >= 4) now.RemoveAt(0); // die älteste macht platz
                    if (on) now.Add(town);
                    Config.Set("weltuhr", string.Join(",", now.ToArray()));
                    redo();
                    Again();
                });
            }
        }
        if (id == "timer") { Head("timer-knöpfe (minuten)"); Pick(new[] { new[] { "1,3,5", "1 · 3 · 5" }, new[] { "5,10,25", "5 · 10 · 25" }, new[] { "15,30,60", "15 · 30 · 60" } }, Config.Get("timer", "5,10,25"), v => { Config.Set("timer", v); if (hooks.TimersChanged != null) hooks.TimersChanged(); redo(); return true; }); }
    }

    // textfeld, das erst mit enter oder beim verlassen übernimmt
    void Saved(string key, string fallback, Action apply)
    {
        var input = new TextBox
        {
            Height = 30, FontSize = 13, Text = Config.Get(key, fallback), Foreground = fg, CaretBrush = fg, Background = card,
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 60,
        };
        Action save = () =>
        {
            var v = input.Text.Trim().Replace("\r", " ").Replace("\n", " ");
            if (v == Config.Get(key, fallback)) return;
            Config.Set(key, v);
            apply();
        };
        input.MouseLeftButtonDown += (o, e) => e.Handled = true;
        input.KeyDown += (o, e) => { if (e.Key == Key.Enter) { save(); e.Handled = true; } };
        input.LostFocus += delegate { save(); };
        page.Children.Add(input);
    }

    void WidgetColor()
    {
        var now = widgetId == "" ? Config.Get("widget-farbe", "akzent") : Widgets.Opt(widgetId, "farbe", "akzent");
        var row = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
        foreach (var c in new[] { "akzent", "#FFFFFF", "#FF375F", "#FF453A", "#FF9F0A", "#FFD60A", "#30D158", "#40C8E0", "#0A84FF", "#5E5CE6", "#BF5AF2", "#8E8E93" })
        {
            var value = c;
            bool on = string.Equals(now, value, StringComparison.OrdinalIgnoreCase);
            var dot = new Border
            {
                Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 8, 7), Cursor = Cursors.Hand,
                Background = value == "akzent" ? Config.Accent : new SolidColorBrush(Config.Parse(value).Value),
                BorderThickness = new Thickness(on ? 3 : 1), BorderBrush = on ? fg : dim, ToolTip = value == "akzent" ? Sprache.T("wie akzent") : value,
            };
            if (value == "akzent") dot.Child = new TextBlock { Text = "A", Foreground = Brushes.White, FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Click(dot, () => { Widgets.Style(widgetId, "farbe", value); Again(); });
            row.Children.Add(dot);
        }
        Row(row);
        var line = new DockPanel { MinHeight = 38 };
        var input = new TextBox
        {
            Width = 150, Height = 27, FontSize = 13, Text = now == "akzent" ? "" : now, Foreground = fg, CaretBrush = fg, Background = card,
            BorderThickness = new Thickness(0), Padding = new Thickness(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 30,
        };
        var note = new TextBlock { Text = Sprache.T("eigene farbe, dann enter"), Foreground = fg, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        input.MouseLeftButtonDown += (o, e) => e.Handled = true;
        input.KeyDown += (o, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            var c = Config.Parse(input.Text);
            if (c == null) { note.Text = Sprache.T("versteh ich nicht. z. b. #ff6600 oder 255, 102, 0"); return; }
            Widgets.Style(widgetId, "farbe", Config.Hex(c.Value));
            Again();
        };
        DockPanel.SetDock(input, System.Windows.Controls.Dock.Right);
        line.Children.Add(input);
        line.Children.Add(note);
        Row(line);
    }
}
