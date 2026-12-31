// einstellungen → ai: claude, gpt & co einrichten. zack schreibt selber nichts in fremde configs,
// man kopiert einen prompt und die ai richtet sich damit ein
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public static class AiSetup
{
    static string Ctl { get { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "zackctl.exe"); } }

    static string Rules(string who)
    {
        return "## zack (status in der insel)\n"
            + "auf diesem windows-pc zeigt zack oben am bildschirm, was du machst. programm: `" + Ctl + "` (hilfe: `zackctl hilfe`, antwort ist json).\n"
            + "- am anfang und bei jedem echten arbeitsschritt: `& '" + Ctl + "' status \"kurz was du machst\" --schritt 2/5 --info \"was grad genau sache ist\" --wer " + who + "`\n"
            + "- BEVOR du auf eine bestätigung oder antwort wartest: `& '" + Ctl + "' frage \"worauf du wartest\" --info \"was ich tun soll\" --wer " + who + "` (nur dann kommt der ton)\n"
            + "- kurze auswahlfrage (max 4): `& '" + Ctl + "' frage \"welche farbe?\" --wahl \"rot,blau\" --wer " + who + "` wartet auf den klick in der insel. kommt keine antwort, frag im chat. nie für freigaben und nie selber anklicken\n"
            + "- nach geprüftem abschluss: `& '" + Ctl + "' fertig \"was fertig ist\" --wer " + who + "`\n"
            + "- texte kurz, ehrlicher fortschritt, nichts vertrauliches. läuft zack nicht (exit 2), einfach ohne weiterarbeiten\n"
            + "- das ist nur eine anzeige: sie ändert keine berechtigungen und ersetzt keine rückfrage\n";
    }

    public static string Gpt
    {
        get
        {
            return "richte dich so ein, dass du mir deinen arbeitsstand in zack anzeigst.\n\n"
                + "1. häng den abschnitt unten an deine globale anweisungsdatei an (codex: ~/.codex/AGENTS.md), ohne vorhandenes zu überschreiben. steht schon ein zack-abschnitt drin, ersetz nur den.\n"
                + "2. teste mit `& '" + Ctl + "' frage \"gpt ist eingerichtet\" --wer gpt` und danach `& '" + Ctl + "' fertig \"läuft\" --wer gpt`.\n"
                + "3. kannst du auf diesem pc keine befehle ausführen, sag mir das ehrlich und tu nicht so, als ob es geklappt hätte.\n\n"
                + Rules("gpt");
        }
    }

    public static string Claude
    {
        get
        {
            var ctl = Ctl.Replace('\\', '/');
            return "richte zack für claude code ein. zeig mir die änderungen und überschreib nichts, was schon da ist.\n\n"
                + "1. häng den abschnitt unten an ~/.claude/CLAUDE.md an (einen alten zack-abschnitt ersetzen).\n"
                + "2. ergänz in ~/.claude/settings.json unter \"hooks\", damit auch bei erlaubnis-dialogen der ton kommt:\n"
                + "   - PermissionRequest: `\"" + ctl + "\" frage \"claude braucht dein ok\" --wer claude --id \"erlaubnis-$CLAUDE_CODE_SESSION_ID\" >/dev/null 2>&1; exit 0`\n"
                + "   - PostToolUse, UserPromptSubmit, Stop: `\"" + ctl + "\" weg --wer claude --id \"erlaubnis-$CLAUDE_CODE_SESSION_ID\" >/dev/null 2>&1; exit 0`\n"
                + "3. teste die befehle einmal.\n\n"
                + Rules("claude");
        }
    }
}

public partial class SettingsWindow
{
    void Action(string name, Action click)
    {
        var text = new TextBlock { Text = name, Foreground = fg, FontSize = 13.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border { Height = 34, CornerRadius = new CornerRadius(10), Background = card, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 6), Child = text };
        Click(b, click);
        page.Children.Add(b);
    }

    void Hint(string text) { page.Children.Add(new TextBlock { Text = text, Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }); }

    void AiPage()
    {
        Toggle("ai-status in der insel", Parts.On("ki"), on => { Parts.Set("ki", on); hooks.PartsChanged(); });

        Head("einrichten");
        Hint(Sprache.T("prompt kopieren, bei der ai einfügen, abschicken. geht nur mit ais, die auf diesem pc befehle ausführen können (claude code, codex). die chatgpt-webseite kann das nicht."));
        var note = new TextBlock { Foreground = dim, FontSize = 12, TextWrapping = TextWrapping.Wrap };
        Action<string> copy = prompt =>
        {
            try { Clipboard.SetText(prompt); note.Text = Sprache.T("kopiert. jetzt bei der ai mit strg+v einfügen"); }
            catch { note.Text = Sprache.T("zwischenablage ist grad belegt, klick nochmal"); }
        };
        Action(Sprache.T("prompt für gpt / codex kopieren"), () => copy(AiSetup.Gpt));
        Action(Sprache.T("prompt für claude code kopieren"), () => copy(AiSetup.Claude));
        Action(Sprache.T("testmeldung mit ton zeigen"), () => { hooks.TestAi(); note.Text = Sprache.T("guck nach oben in die insel"); });
        page.Children.Add(note);

        Head(Sprache.T("ton, wenn die ai dich braucht"));
        Pick(new[] { new[] { "piep", Sprache.T("sanfter gong") }, new[] { "gleich", Sprache.T("wie bei fertig") }, new[] { "aus", "aus" } }, Config.Get("frage-ton", "piep"), v => { Config.Set("frage-ton", v); Island.AskSound(); return true; });
        Head(Sprache.T("ton bei fertig"));
        bool pack = System.IO.File.Exists(Island.XpNotify);
        var tones = new[] { new[] { "xp", "windows xp" }, new[] { "windows", "windows" }, new[] { "aus", "aus" } };
        Pick(pack ? tones : new[] { tones[1], tones[2] }, Config.Get("ai-ton", pack ? "xp" : "windows"), v => { Config.Set("ai-ton", v); Island.AiSound(); return true; });
        Head("anzeige");
        Toggle(Sprache.T("details unter dem fortschrittsbalken"), Config.Get("ai-details", "an") == "an", on => Config.Set("ai-details", on ? "an" : "aus"));
    }
}
