// schnellnotiz und erinnerungen: eine zeile tippen. steht eine zeit drin, erinnert zack, sonst wandert sie in die notiz
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public static class Merker
{
    public class Item { public DateTime When; public string Text, Every = ""; }

    static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "erinnerungen.txt");
    static readonly string notes = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "notiz.txt");
    static List<Item> items;
    static readonly Dictionary<Item, Window> showing = new Dictionary<Item, Window>();
    static readonly DispatcherTimer check = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
    static Window input;

    public static List<Item> All
    {
        get
        {
            if (items != null) return items;
            items = new List<Item>();
            try
            {
                if (File.Exists(file))
                    foreach (var line in File.ReadAllLines(file))
                    {
                        var p = line.Split('\t');
                        long ticks;
                        if (p.Length >= 2 && long.TryParse(p[0], out ticks)) items.Add(new Item { When = new DateTime(ticks), Text = p[1], Every = p.Length > 2 ? p[2] : "" });
                    }
            }
            catch { }
            return items;
        }
    }

    static void Save()
    {
        try { File.WriteAllLines(file, All.OrderBy(i => i.When).Select(i => i.When.Ticks + "\t" + i.Text + "\t" + i.Every).ToArray()); }
        catch { }
    }

    public static void Start()
    {
        check.Tick += delegate
        {
            foreach (var i in All.Where(x => x.When <= DateTime.Now && !showing.ContainsKey(x)).ToList()) Ring(i);
        };
        check.Start();
    }

    // "in 10 min pizza", "um halb 9 zocken", "freitag 15 uhr training", "jeden tag um 8 zähne", "call mom at 5pm". false = keine zeit drin
    public static bool Parse(string line, DateTime now, out DateTime when, out string what)
    {
        string every;
        return Parse(line, now, out when, out what, out every);
    }

    static readonly string[] Days = { "sonntag|sunday", "montag|monday", "dienstag|tuesday", "mittwoch|wednesday", "donnerstag|thursday", "freitag|friday", "samstag|saturday" };

    // every: "" einmal, "d" täglich, "w" wöchentlich
    public static bool Parse(string line, DateTime now, out DateTime when, out string what, out string every)
    {
        when = now;
        every = "";
        what = line.Trim();
        const RegexOptions any = RegexOptions.IgnoreCase;
        var rel = Regex.Match(what, @"\bin\s+(\d{1,4}|einer|einem|an?)\s*(sekunden|sek|seconds|sec|s|minuten|minute|minutes|mins|min|m|stunden|stunde|std|hours|hour|h|tagen|tage|tag|days|day|d)\b", any);
        if (rel.Success)
        {
            double n;
            if (!double.TryParse(rel.Groups[1].Value, out n)) n = 1;
            string unit = rel.Groups[2].Value.ToLowerInvariant();
            when = unit.StartsWith("se") || unit == "s" ? now.AddSeconds(n) : unit.StartsWith("m") ? now.AddMinutes(n)
                : unit.StartsWith("t") || unit.StartsWith("d") ? now.AddDays(n) : now.AddHours(n);
            what = Cut(what, rel);
            return true;
        }
        var rest = what;
        DateTime date = now.Date;
        bool dated = false, evening = false;
        var repeat = Regex.Match(rest, @"\b(jeden tag|täglich|every day|daily)\b", any);
        if (repeat.Success) { every = "d"; rest = Cut(rest, repeat); }
        else
        {
            repeat = Regex.Match(rest, @"\b(jeden|jede woche|every|weekly)\b", any);
            if (repeat.Success) { every = "w"; rest = Cut(rest, repeat); }
        }
        var day = Regex.Match(rest, @"\b(übermorgen|morgen|tomorrow|heute abend|heute|today|tonight)\b", any);
        if (day.Success)
        {
            var d = day.Value.ToLowerInvariant();
            date = date.AddDays(d == "übermorgen" ? 2 : d == "morgen" || d == "tomorrow" ? 1 : 0);
            evening = d == "heute abend" || d == "tonight";
            dated = true;
            rest = Cut(rest, day);
        }
        else
            for (int i = 0; i < 7; i++)
            {
                var named = Regex.Match(rest, @"\b(?:(?:am|on|next|nächsten)\s+)?(" + Days[i] + @")\b", any);
                if (!named.Success) continue;
                int ahead = (i - (int)now.DayOfWeek + 7) % 7;
                date = date.AddDays(ahead == 0 ? 7 : ahead);
                dated = true;
                rest = Cut(rest, named);
                break;
            }
        var half = Regex.Match(rest, @"\b(?:um\s+)?halb\s+(\d{1,2})\b", any);
        if (half.Success)
        {
            int h = int.Parse(half.Groups[1].Value) - 1;
            if (h >= 0 && h < 24)
            {
                when = Next(date, h, 30, dated, evening, now);
                what = Cut(rest, half);
                return true;
            }
        }
        // eine nackte zahl ist keine uhrzeit ("3 eier kaufen"): es braucht "um", doppelpunkt, "uhr" oder am/pm
        foreach (Match m in Regex.Matches(rest, @"(?<![\d:.])(?:\b(um|at)\s+)?(\d{1,2})(?::(\d\d))?(?:\s*(uhr|am|pm)\b)?(?![\d:.])", any))
        {
            string mark = m.Groups[4].Value.ToLowerInvariant();
            if (!m.Groups[1].Success && !m.Groups[3].Success && mark == "") continue;
            int hour = int.Parse(m.Groups[2].Value), minute = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            if (mark == "pm" && hour < 12) hour += 12;
            if (mark == "am" && hour == 12) hour = 0;
            if (hour > 23 || minute > 59) continue;
            // "um 9" ohne weiteres: das nächste mal 9, morgens oder abends
            bool vague = mark == "" && !m.Groups[3].Success;
            when = vague ? Next(date, hour, minute, dated, evening, now) : Next(date, evening && hour < 12 ? hour + 12 : hour, minute, true, false, now);
            if (when <= now) when = when.AddDays(every == "w" ? 7 : 1);
            what = Cut(rest, m);
            return true;
        }
        if (dated || every != "")
        {
            when = date.AddHours(evening ? 20 : 9);
            if (when <= now) when = when.AddDays(every == "w" ? 7 : 1);
            what = rest;
            return true;
        }
        every = "";
        return false;
    }

    static DateTime Next(DateTime date, int hour, int minute, bool dated, bool evening, DateTime now)
    {
        if (evening && hour < 12) hour += 12;
        var t = date.AddHours(hour).AddMinutes(minute);
        if (t > now) return t;
        if (!dated && hour < 12 && t.AddHours(12) > now) return t.AddHours(12);
        return t.AddDays(1);
    }

    static string Cut(string s, Match m)
    {
        return Regex.Replace(s.Remove(m.Index, m.Length), @"\s{2,}", " ").Trim(' ', ',', '-');
    }

    public static string Stamp(DateTime when)
    {
        var culture = CultureInfo.GetCultureInfo(Sprache.En ? "en-US" : "de-DE");
        string time = when.ToString("t", culture);
        if (when.Date == DateTime.Today) return time;
        if (when.Date == DateTime.Today.AddDays(1)) return Sprache.T("morgen") + " " + time;
        return when.ToString("ddd d.M.", culture) + " " + time;
    }

    public static string Every(string every)
    {
        return every == "d" ? Sprache.T("täglich") : every == "w" ? Sprache.T("jede woche") : "";
    }

    // gibt in einem satz zurück, was passiert ist
    public static string Add(string line)
    {
        DateTime when;
        string what, every, said;
        if (Parse(line, DateTime.Now, out when, out what, out every))
        {
            All.Add(new Item { When = when, Every = every, Text = what.Length == 0 ? Sprache.T("erinnerung") : what.Replace('\t', ' ') });
            Save();
            said = Sprache.T("erinnerung") + " " + Stamp(when);
        }
        else
        {
            try
            {
                var old = File.Exists(notes) ? File.ReadAllText(notes).Trim() : "";
                File.WriteAllText(notes, what + (old.Length == 0 ? "" : Environment.NewLine + old)); // neuestes oben
            }
            catch { }
            said = Sprache.T("kommt in die notiz");
        }
        return said;
    }

    static Border Card(UIElement content, double width)
    {
        return new Border
        {
            Width = width, Margin = new Thickness(24), Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(20),
            Background = new SolidColorBrush(Color.FromArgb(242, 30, 31, 38)), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 24, ShadowDepth = 7, Direction = 270, Opacity = 0.45 }, Child = content,
        };
    }

    static Window Float(UIElement content)
    {
        return new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ShowInTaskbar = false, Topmost = true,
            ResizeMode = ResizeMode.NoResize, SizeToContent = SizeToContent.WidthAndHeight, FontFamily = Mac.Ui, Content = content,
        };
    }

    static TextBlock Line(string text, double size, double alpha)
    {
        return new TextBlock { Text = text, FontSize = size, Foreground = new SolidColorBrush(Color.FromArgb((byte)(alpha * 255), 255, 255, 255)), TextWrapping = TextWrapping.Wrap };
    }

    // das eingabefeld, oben in der mitte wie spotlight
    public static void Ask()
    {
        if (input != null) { input.Activate(); return; }
        var box = new TextBox { FontSize = 19, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = Brushes.White, CaretBrush = Brushes.White };
        var hint = Line("", 12, 0.55);
        hint.Margin = new Thickness(2, 6, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(box);
        stack.Children.Add(hint);
        foreach (var item in All.OrderBy(i => i.When).Take(6)) stack.Children.Add(Row(item, stack));
        var card = Card(stack, 500);
        var window = Float(card);
        window.Title = "zack merker";
        window.Left = (SystemParameters.PrimaryScreenWidth - 548) / 2;
        window.Top = SystemParameters.PrimaryScreenHeight * 0.22;
        Action preview = () =>
        {
            DateTime when;
            string what, every;
            if (box.Text.Trim().Length == 0) hint.Text = Sprache.T("z. b. „in 10 min pizza“, „um 18:30 zocken“ oder einfach eine notiz");
            else if (Parse(box.Text, DateTime.Now, out when, out what, out every)) hint.Text = "⏰ " + Sprache.T("erinnerung") + " " + Stamp(when) + (every == "" ? "" : " · " + Every(every)) + (what.Length > 0 ? " · " + what : "");
            else hint.Text = "📝 " + Sprache.T("kommt in die notiz");
        };
        box.TextChanged += delegate { preview(); };
        preview();
        bool closing = false;
        window.Closing += delegate { closing = true; };
        window.Deactivated += delegate { if (!closing) window.Close(); };
        window.Closed += delegate { input = null; };
        window.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape) window.Close();
            else if (e.Key == Key.Enter)
            {
                if (box.Text.Trim().Length > 0) Add(box.Text);
                window.Close();
            }
        };
        input = window;
        window.Show();
        window.Activate();
        box.Focus();
        Feder.FadeIn(card);
    }

    // eine geplante erinnerung im eingabefeld, mit ✕ zum löschen
    static UIElement Row(Item item, Panel list)
    {
        var row = new DockPanel { Margin = new Thickness(2, 10, 0, 0), Background = Brushes.Transparent };
        var remove = Line("✕", 13, 0.5);
        remove.Cursor = Cursors.Hand;
        remove.Padding = new Thickness(8, 0, 2, 0);
        DockPanel.SetDock(remove, global::System.Windows.Controls.Dock.Right);
        row.Children.Add(remove);
        var stamp = Line(Stamp(item.When) + (item.Every == "" ? "" : " ↻"), 12, 0.55);
        stamp.Width = 120;
        row.Children.Add(stamp);
        var text = Line(item.Text, 13, 0.9);
        text.TextWrapping = TextWrapping.NoWrap;
        text.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(text);
        remove.MouseLeftButtonUp += delegate
        {
            All.Remove(item);
            Save();
            list.Children.Remove(row);
        };
        return row;
    }

    static Border Button(string text, bool main, Action click)
    {
        var button = new Border
        {
            CornerRadius = new CornerRadius(9), Padding = new Thickness(14, 5, 14, 6), Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand,
            Background = main ? Config.Accent : new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Child = Line(text, 12, 1),
        };
        button.MouseLeftButtonUp += delegate { click(); };
        return button;
    }

    // mitteilung oben rechts, bleibt bis man was drückt. nimmt nie den fokus weg
    static void Ring(Item item)
    {
        var stack = new StackPanel();
        stack.Children.Add(Line("⏰ " + Sprache.T("erinnerung") + " · " + Stamp(item.When), 11, 0.55));
        var text = Line(item.Text, 15, 1);
        text.Margin = new Thickness(0, 4, 0, 10);
        stack.Children.Add(text);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        stack.Children.Add(buttons);
        var card = Card(stack, 320);
        var window = Float(card);
        window.Title = "zack erinnerung";
        window.ShowActivated = false;
        window.Left = SystemParameters.WorkArea.Right - 372;
        window.Top = SystemParameters.WorkArea.Top + 30 + showing.Count * 124;
        buttons.Children.Add(Button("+10 min", false, () =>
        {
            item.When = DateTime.Now.AddMinutes(10);
            Save();
            showing.Remove(item);
            window.Close();
        }));
        buttons.Children.Add(Button(Sprache.T("erledigt"), true, () =>
        {
            // wiederholende rücken zum nächsten termin weiter
            if (item.Every == "") All.Remove(item);
            else
                do item.When = item.When.AddDays(item.Every == "w" ? 7 : 1);
                while (item.When <= DateTime.Now);
            Save();
            showing.Remove(item);
            window.Close();
        }));
        showing[item] = window;
        window.Show();
        Feder.FadeIn(card);
        SystemSounds.Asterisk.Play();
    }
}
