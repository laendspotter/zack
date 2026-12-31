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
    public class Item { public DateTime When; public string Text; }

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
                        var p = line.Split(new[] { '\t' }, 2);
                        long ticks;
                        if (p.Length == 2 && long.TryParse(p[0], out ticks)) items.Add(new Item { When = new DateTime(ticks), Text = p[1] });
                    }
            }
            catch { }
            return items;
        }
    }

    static void Save()
    {
        try { File.WriteAllLines(file, All.OrderBy(i => i.When).Select(i => i.When.Ticks + "\t" + i.Text).ToArray()); }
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

    // "in 10 min pizza", "um 18:30 zocken", "morgen 9 uhr mathe", "call mom at 5pm". false = keine zeit drin
    public static bool Parse(string line, DateTime now, out DateTime when, out string what)
    {
        when = now;
        what = line.Trim();
        const RegexOptions any = RegexOptions.IgnoreCase;
        var rel = Regex.Match(what, @"\bin\s+(\d{1,4})\s*(sekunden|sek|seconds|sec|s|minuten|minutes|mins|min|m|stunden|stunde|std|hours|hour|h|tagen|tage|tag|days|day|d)\b", any);
        if (rel.Success)
        {
            double n = double.Parse(rel.Groups[1].Value);
            char unit = char.ToLowerInvariant(rel.Groups[2].Value[0]);
            when = unit == 'm' ? now.AddMinutes(n) : unit == 'h' ? now.AddHours(n) : unit == 't' || unit == 'd' ? now.AddDays(n)
                : rel.Groups[2].Value.ToLowerInvariant().StartsWith("st") ? now.AddHours(n) : now.AddSeconds(n);
            what = Cut(what, rel);
            return true;
        }
        var day = Regex.Match(what, @"\b(morgen|tomorrow)\b", any);
        var rest = day.Success ? Cut(what, day) : what;
        // eine nackte zahl ist keine uhrzeit ("3 eier kaufen"): es braucht "um", doppelpunkt, "uhr" oder am/pm
        foreach (Match m in Regex.Matches(rest, @"(?<![\d:.])(?:\b(um|at)\s+)?(\d{1,2})(?::(\d\d))?(?:\s*(uhr|am|pm)\b)?(?![\d:.])", any))
        {
            string mark = m.Groups[4].Value.ToLowerInvariant();
            if (!m.Groups[1].Success && !m.Groups[3].Success && mark == "") continue;
            int hour = int.Parse(m.Groups[2].Value), minute = m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0;
            if (mark == "pm" && hour < 12) hour += 12;
            if (mark == "am" && hour == 12) hour = 0;
            if (hour > 23 || minute > 59) continue;
            when = now.Date.AddHours(hour).AddMinutes(minute);
            if (day.Success) when = when.AddDays(1);
            else if (when <= now) when = when.AddDays(1);
            what = Cut(rest, m);
            return true;
        }
        if (day.Success) { when = now.Date.AddDays(1).AddHours(9); what = rest; return true; }
        return false;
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

    static string Add(string line)
    {
        DateTime when;
        string what;
        if (Parse(line, DateTime.Now, out when, out what))
        {
            All.Add(new Item { When = when, Text = what.Length == 0 ? Sprache.T("erinnerung") : what.Replace('\t', ' ') });
            Save();
        }
        else
        {
            try
            {
                var old = File.Exists(notes) ? File.ReadAllText(notes).Trim() : "";
                File.WriteAllText(notes, what + (old.Length == 0 ? "" : Environment.NewLine + old)); // neuestes oben
            }
            catch { }
        }
        return what;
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
        var card = Card(stack, 500);
        var window = Float(card);
        window.Title = "zack merker";
        window.Left = (SystemParameters.PrimaryScreenWidth - 548) / 2;
        window.Top = SystemParameters.PrimaryScreenHeight * 0.22;
        Action preview = () =>
        {
            DateTime when;
            string what;
            if (box.Text.Trim().Length == 0) hint.Text = Sprache.T("z. b. „in 10 min pizza“, „um 18:30 zocken“ oder einfach eine notiz");
            else if (Parse(box.Text, DateTime.Now, out when, out what)) hint.Text = "⏰ " + Sprache.T("erinnerung") + " " + Stamp(when) + (what.Length > 0 ? " · " + what : "");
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
            All.Remove(item);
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
