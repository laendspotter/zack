// deutsch oder englisch. der deutsche text ist der schlüssel, fehlt er, bleibt er deutsch
using System.Collections.Generic;

public static class Sprache
{
    public static readonly bool En = Config.Get("sprache", "de") == "en";

    public static string T(string de)
    {
        string en;
        return En && de != null && map.TryGetValue(de, out en) ? en : de;
    }

    static readonly Dictionary<string, string> map = new Dictionary<string, string>();

    static Sprache()
    {
        var pairs = new[]
        {
            // leiste und menüs
            "Ablage", "File", "Bearbeiten", "Edit", "Darstellung", "View", "Fenster", "Window", "Hilfe", "Help", "Schreibtisch", "Desktop",
            "Über diesen PC", "About This PC", "Systemeinstellungen …", "System Settings …", "Ruhezustand", "Sleep", "Neustart …", "Restart …", "Ausschalten …", "Shut Down …", "Bildschirm sperren", "Lock Screen",
            "Ausblenden", "Hide", "Neu", "New", "Neuer Tab", "New Tab", "Öffnen …", "Open …", "Sichern", "Save", "Drucken …", "Print …", "Tab schließen", "Close Tab", "Fenster schließen", "Close Window",
            "Widerrufen", "Undo", "Wiederholen", "Redo", "Ausschneiden", "Cut", "Kopieren", "Copy", "Einsetzen", "Paste", "Alles auswählen", "Select All", "Suchen …", "Find …",
            "Vergrößern", "Zoom In", "Verkleinern", "Zoom Out", "Originalgröße", "Actual Size", "Neu laden", "Reload", "Vollbild", "Full Screen",
            "Im Dock ablegen", "Minimize", "Zoomen", "Zoom", "Links anordnen", "Tile Left", "Rechts anordnen", "Tile Right",
            // kontrollzentrum und suche
            "Ton", "Sound", "Mikro an/aus", "Mic on/off", "Bildschirm", "Display", "Nicht stören", "Do Not Disturb", "Bildschirmfoto", "Screenshot",
            "gerade läuft nix", "Not Playing", "an", "On", "aus", "Off", "suchen", "search", "Suchen", "Search",
            // einstellungen
            "allgemein", "general", "aussehen", "appearance", "insel", "island", "hintergrund", "wallpaper", "ladescreen", "boot screen",
            "mit windows starten", "start with windows", "mac-skin (leiste, dock, schreibtisch)", "mac skin (menu bar, dock, desktop)", "liquid glass (dickes 3d-glas)", "liquid glass (thick 3d glass)",
            "suche öffnen mit", "open search with", "alt + leertaste", "alt + space", "strg + leertaste", "ctrl + space", "strg + alt + leertaste", "ctrl + alt + space",
            "die kombi benutzt schon ein anderes programm", "another app already uses this shortcut", "websuche mit", "web search", "platz auf c:", "space on c:", "programme umziehen …", "move apps …",
            "akzentfarbe", "accent color", "schriftart (suche, insel, dock, menüs)", "font (search, island, dock, menus)", "tippen zum suchen", "type to search",
            "insel oben anzeigen", "show island", "was sie zeigt", "what it shows", "timer-knöpfe (minuten)", "timer buttons (minutes)",
            "symbolgröße", "icon size", "klein", "small", "mittel", "medium", "groß", "large", "lupe beim drüberfahren", "magnification", "stark", "strong",
            "das dock gibts nur mit eingeschaltetem mac-skin.", "the dock needs the mac skin.", "danach", "afterwards", "anmelde-ton", "login sound", "willkommens-banner", "welcome banner",
            "vorschau abspielen", "play preview", "pfad zeichnen", "draw path", "sprache", "language", "gilt nach einem neustart von zack", "applies after restarting zack",
        };
        for (int i = 0; i < pairs.Length; i += 2) map[pairs[i]] = pairs[i + 1];
    }
}
