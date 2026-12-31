// optionales tutorial am ende der einführung: was es gibt und wie man es benutzt
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class SettingsWindow
{
    bool taught;

    // ein kurzer hinweis: links die taste oder geste, rechts was passiert
    void Tip(string key, string text)
    {
        var row = new DockPanel { Margin = new Thickness(0, 5, 0, 5) };
        var chip = new Border
        {
            Width = 190, CornerRadius = new CornerRadius(9), Background = card, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top,
            Child = new TextBlock { Text = Sprache.T(key), Foreground = fg, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap },
        };
        DockPanel.SetDock(chip, System.Windows.Controls.Dock.Left);
        row.Children.Add(chip);
        row.Children.Add(new TextBlock { Text = Sprache.T(text), Foreground = fg, FontSize = 13, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        page.Children.Add(row);
    }

    void Tutorial()
    {
        if (taught) return;
        taught = true;
        var hotkey = (Hotkeys.FirstOrDefault(k => k[0] == Config.Get("hotkey", "alt")) ?? Hotkeys[0])[1];
        Add("suche", "die suche", "ein feld für alles.", () =>
        {
            Tip(hotkey, "suche öffnen, tippen, enter. esc schließt.");
            Tip("app-name", "programm starten. strg + umschalt + enter startet als admin.");
            Tip("12*8", "rechnen, enter kopiert das ergebnis.");
            Tip("play, sperren, standby", "befehle. neu starten und herunterfahren brauchen zweimal enter.");
            Tip(Sprache.T("einstellungen"), "öffnet alles zum anpassen.");
        });
        Add("die insel", "die insel oben", "drüberfahren klappt sie auf.", () =>
        {
            Tip("musik", "titel, steuerung und bei spotify / apple music der liedtext. mausrad verschiebt den text.");
            Tip("anrufe", "wer dran ist, wie lang, mikro stumm.");
            Tip("leere insel", "uhr, datum, akku und timer.");
            Tip("ai-status", "claude oder gpt zeigen balken, fertig und fragen. klick räumt den eintrag weg.");
        });
        Add("mac-look", "leiste, dock und co", "nur mit eingeschaltetem mac-skin.", () =>
        {
            Tip("windows-taste", "launchpad mit allen apps.");
            Tip("maximiertes fenster", "alles geht weg. maus kurz an den oberen oder unteren rand holt es zurück.");
            Tip("blitz oben links", "menü, darin „zack …“ mit allen schaltern.");
            Tip("symbol bei der uhr", "ohne skin findest du dort an/aus, hintergrund, demo und beenden.");
            Tip("zuruecksetzen.cmd", "notfall: holt taskleiste und altes hintergrundbild zurück.");
        });
        Add("extras", "ladescreen, ai und videos", "das neue zeug.", () =>
        {
            Tip("einstellungen > ladescreen", "theme, farbe, tempo, banner-text oder den weg selber malen.");
            Tip("ai einrichten", "steht in LIESMICH.txt: ein kurzer text für claude oder codex.");
            Tip("demo für videos", "im zack-menü: zeigt alles von selbst, zum abfilmen. esc stoppt.");
        });
    }
}
