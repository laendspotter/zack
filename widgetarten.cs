// die zweite ladung widgets: wetter, foto, timer, countdown, netz, weltuhr, jahr, ai-limits, akkus
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;
using WF = System.Windows.Forms;

public static partial class Widgets
{
    const double Inner = Side - 2 * Pad;

    static TextBlock Header(string id, string text, byte r, byte g, byte b)
    {
        var head = Text(text, 11, 1, true);
        head.Foreground = Title(id, r, g, b);
        head.Margin = new Thickness(0, 0, 0, 4);
        return head;
    }

    static void Level(Panel into, string id, string name, string value, double part)
    {
        var head = new DockPanel { Margin = new Thickness(0, 6, 0, 3) };
        var right = Text(value, 11.5, 0.8, false);
        DockPanel.SetDock(right, global::System.Windows.Controls.Dock.Right);
        head.Children.Add(right);
        head.Children.Add(Text(name, 12, 1, true));
        into.Children.Add(head);
        if (part < 0) return;
        var track = new Grid { Height = 6, Width = Inner };
        track.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(80, 140, 140, 150)), CornerRadius = new CornerRadius(3) });
        track.Children.Add(new Border { Background = Paint(id), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, Width = Inner * Math.Max(0, Math.Min(1, part)) });
        into.Children.Add(track);
    }

    // klick auf einen knopf im widget, zählt nicht als ziehen
    static Border Knob(string text, Action run)
    {
        var label = Text(text, 12, 1, true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { Height = 26, MinWidth = 42, Margin = new Thickness(2, 0, 2, 0), CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(Color.FromArgb(70, 140, 140, 150)), Cursor = Cursors.Hand, Child = label };
        b.MouseLeftButtonDown += (o, e) => e.Handled = true;
        b.MouseLeftButtonUp += (o, e) => { e.Handled = true; run(); };
        return b;
    }

    // ---------- wetter (open-meteo, kein konto, gefragt wird nur mit eingetragener stadt) ----------

    class Day { public string Name; public int Code, Low, High; }
    class Sky { public string Place; public int Now, Code; public bool Light; public List<Day> Days = new List<Day>(); }
    static Sky sky;
    static string skyFor;
    static bool skyBusy;
    static DateTime skyNext = DateTime.MinValue;

    static string Fetch(string url)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // tls 1.2
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "zack-launcher";
        request.Timeout = 10000;
        using (var response = request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8)) return reader.ReadToEnd();
    }

    static double Num(object o) { return Convert.ToDouble(o, CultureInfo.InvariantCulture); }

    // null = stadt gibts nicht
    static Sky LoadSky(string town)
    {
        var json = new JavaScriptSerializer();
        var found = (Dictionary<string, object>)json.DeserializeObject(Fetch("https://geocoding-api.open-meteo.com/v1/search?count=1&language=" + (Sprache.En ? "en" : "de") + "&name=" + Uri.EscapeDataString(town)));
        if (!found.ContainsKey("results") || ((object[])found["results"]).Length == 0) return null;
        var place = (Dictionary<string, object>)((object[])found["results"])[0];
        var all = (Dictionary<string, object>)json.DeserializeObject(Fetch(string.Format(CultureInfo.InvariantCulture,
            "https://api.open-meteo.com/v1/forecast?latitude={0:0.##}&longitude={1:0.##}&current=temperature_2m,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4", Num(place["latitude"]), Num(place["longitude"]))));
        var now = (Dictionary<string, object>)all["current"];
        var daily = (Dictionary<string, object>)all["daily"];
        var s = new Sky { Place = (string)place["name"], Now = (int)Math.Round(Num(now["temperature_2m"])), Code = (int)Num(now["weather_code"]), Light = Num(now["is_day"]) > 0 };
        object[] when = (object[])daily["time"], code = (object[])daily["weather_code"], low = (object[])daily["temperature_2m_min"], high = (object[])daily["temperature_2m_max"];
        for (int i = 0; i < when.Length; i++)
            s.Days.Add(new Day { Name = DateTime.Parse((string)when[i], CultureInfo.InvariantCulture).ToString("ddd", Culture), Code = (int)Num(code[i]), Low = (int)Math.Round(Num(low[i])), High = (int)Math.Round(Num(high[i])) });
        return s;
    }

    static string Glyph(int code, bool day)
    {
        return code <= 1 ? (day ? "☀" : "🌙") : code == 2 ? (day ? "⛅" : "☁") : code == 3 ? "☁" : code <= 48 ? "🌫" : code <= 67 || code >= 80 && code <= 82 ? "🌧" : code <= 86 ? "❄" : "⛈";
    }

    static TextBlock Emoji(int code, bool day, double size)
    {
        var t = new TextBlock { Text = Glyph(code, day), FontSize = size, FontFamily = new FontFamily("Segoe UI Emoji"), HorizontalAlignment = HorizontalAlignment.Center };
        if (code <= 2 && day) t.Foreground = Title("wetter", 255, 204, 0);
        else if (code > 48) t.Foreground = Title("wetter", 120, 200, 255);
        return t;
    }

    static Action Weather(Grid content)
    {
        var box = new StackPanel();
        content.Children.Add(box);
        string note = null;
        object drawn = null;
        Action show = delegate
        {
            var key = (object)note ?? sky;
            if (key == drawn && key != null) return;
            drawn = key;
            box.Children.Clear();
            if (note != null || sky == null)
            {
                box.Children.Add(Header("wetter", Sprache.T("wetter"), 100, 210, 255));
                var t = Text(note ?? Sprache.T("wird geladen …"), 13, 0.6, false);
                t.TextWrapping = TextWrapping.Wrap;
                box.Children.Add(t);
                return;
            }
            box.Children.Add(Text(sky.Place, 13, 1, true));
            var line = new DockPanel();
            var icon = Emoji(sky.Code, sky.Light, 34);
            icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, global::System.Windows.Controls.Dock.Right);
            line.Children.Add(icon);
            line.Children.Add(Text(sky.Now + "°", 42, 1, false));
            box.Children.Add(line);
            if (sky.Days.Count > 0) box.Children.Add(Text("↑ " + sky.Days[0].High + "°   ↓ " + sky.Days[0].Low + "°", 11, 0.65, false));
            var row = new global::System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 5, 0, 0) };
            foreach (var d in sky.Days.Skip(1).Take(3))
            {
                var c = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
                var one = new StackPanel();
                var name = Text(d.Name, 10, 0.6, true);
                var high = Text(d.High + "°", 11, 1, true);
                name.HorizontalAlignment = high.HorizontalAlignment = HorizontalAlignment.Center;
                one.Children.Add(name);
                one.Children.Add(Emoji(d.Code, true, 13));
                one.Children.Add(high);
                c.Children.Add(one);
                row.Children.Add(c);
            }
            box.Children.Add(row);
        };
        Action draw = async delegate
        {
            var town = Config.Get("wetter-ort", "").Trim();
            if (town == "") { note = Sprache.T("klicken und stadt eintragen"); show(); return; }
            if (town != skyFor) { sky = null; skyNext = DateTime.MinValue; }
            if (!skyBusy && DateTime.Now >= skyNext)
            {
                skyBusy = true;
                skyFor = town;
                skyNext = DateTime.Now.AddMinutes(20);
                try
                {
                    var got = await Task.Run(() => LoadSky(town));
                    if (got == null) { note = Sprache.T("stadt nicht gefunden"); sky = null; }
                    else { note = null; sky = got; }
                }
                catch { if (sky == null) note = Sprache.T("grad kein wetter da"); skyNext = DateTime.Now.AddMinutes(1); }
                skyBusy = false;
            }
            else if (sky != null) note = null;
            show();
        };
        draw();
        refresh["wetter"] = draw;
        return () => { if (Customize != null) Customize("wetter"); };
    }

    // ---------- foto ----------

    static int photoAt;

    static List<string> Photos(string path)
    {
        if (File.Exists(path)) return new List<string> { path };
        if (!Directory.Exists(path)) return new List<string>();
        var good = new[] { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".heic" };
        return Directory.EnumerateFiles(path).Where(f => good.Contains(global::System.IO.Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f).Take(2000).ToList();
    }

    static ImageSource Photo(string file)
    {
        var b = new BitmapImage();
        b.BeginInit();
        b.CacheOption = BitmapCacheOption.OnLoad;
        b.DecodePixelWidth = 480;
        b.UriSource = new Uri(file);
        b.EndInit();
        b.Freeze();
        return b;
    }

    static Action Picture(Grid content)
    {
        var fill = new ImageBrush { Stretch = Stretch.UniformToFill };
        // füllt die ganze kachel, auch den innenrand
        var frame = new Border { Margin = new Thickness(-Pad), CornerRadius = new CornerRadius(Round("foto")), Background = fill };
        var hint = Text(Sprache.T("klicken und foto oder ordner wählen"), 13, 0.6, false);
        hint.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(frame);
        content.Children.Add(hint);
        var next = DateTime.MinValue;
        bool busy = false;
        Action draw = async delegate
        {
            if (busy || DateTime.Now < next) return;
            busy = true;
            int pace;
            if (!int.TryParse(Config.Get("foto-tempo", "60"), out pace) || pace < 5) pace = 60;
            next = DateTime.Now.AddSeconds(pace);
            var path = Config.Get("foto-pfad", "");
            int at = photoAt++;
            try
            {
                var image = await Task.Run(() =>
                {
                    var all = Photos(path);
                    // kaputte oder unbekannte bilder einfach überspringen
                    for (int i = 0; i < Math.Min(5, all.Count); i++)
                        try { return Photo(all[(at + i) % all.Count]); } catch { }
                    return null;
                });
                hint.Visibility = image == null ? Visibility.Visible : Visibility.Collapsed;
                if (image != null && fill.ImageSource != null) Feder.FadeIn(frame, 0.6);
                fill.ImageSource = image;
            }
            catch { }
            busy = false;
        };
        draw();
        refresh["foto"] = draw;
        return () =>
        {
            if (Config.Get("foto-pfad", "") == "") { if (Customize != null) Customize("foto"); return; }
            next = DateTime.MinValue;
            draw();
        };
    }

    // ---------- timer: derselbe wie in der insel ----------

    static double timerAll;
    static DateTime? timerSeen;

    static Action Countdown(Grid content)
    {
        var ring = new Canvas { Width = 104, Height = 104, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        ring.Children.Add(new Ellipse { Width = 104, Height = 104, StrokeThickness = 8, Stroke = new SolidColorBrush(Color.FromArgb(70, 140, 140, 150)) });
        var arc = new Path { Stroke = Opt("timer", "farbe", "akzent") == "akzent" ? Title("timer", 255, 159, 10) : Paint("timer"), StrokeThickness = 8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        ring.Children.Add(arc);
        var left = Text("", 23, 1, true);
        left.HorizontalAlignment = HorizontalAlignment.Center;
        left.Margin = new Thickness(0, 36, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom };
        content.Children.Add(ring);
        content.Children.Add(left);
        content.Children.Add(row);
        string mode = null;
        Action draw = null;
        draw = delegate
        {
            var end = island == null ? null : island.TimerEnd;
            if (end != timerSeen) { timerSeen = end; timerAll = end == null ? 0 : (end.Value - DateTime.Now).TotalSeconds; }
            double rest = end == null ? 0 : Math.Max(0, (end.Value - DateTime.Now).TotalSeconds);
            var now = end == null ? string.Join(",", Config.Timers) : "an";
            if (now != mode)
            {
                mode = now;
                row.Children.Clear();
                if (end != null) row.Children.Add(Knob(Sprache.T("stopp"), () => { island.StopTimer(); draw(); }));
                else foreach (var m in Config.Timers) { var minutes = m; row.Children.Add(Knob(minutes + "′", () => { if (island != null) island.StartTimer(minutes); draw(); })); }
            }
            var t = TimeSpan.FromSeconds(Math.Ceiling(rest));
            left.Text = end == null ? "–:––" : t.TotalHours >= 1 ? (int)t.TotalHours + ":" + t.ToString(@"mm\:ss") : t.ToString(@"m\:ss");
            arc.Data = rest <= 0 || timerAll <= 0 ? null : Arc(52, 48, Math.Min(0.999, rest / timerAll));
        };
        draw();
        refresh["timer"] = draw;
        return null;
    }

    static Geometry Arc(double center, double r, double part)
    {
        double a = Math.Max(0.001, part) * 2 * Math.PI;
        var figure = new PathFigure { StartPoint = new Point(center, center - r) };
        figure.Segments.Add(new ArcSegment(new Point(center + r * Math.Sin(a), center - r * Math.Cos(a)), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true));
        return new PathGeometry(new[] { figure });
    }

    // ---------- tage bis ----------

    // "24.12." ohne jahr = jedes jahr wieder
    public static DateTime? Goal(string text, DateTime today)
    {
        text = (text ?? "").Trim();
        DateTime d;
        var de = CultureInfo.GetCultureInfo("de-DE");
        if (DateTime.TryParseExact(text, new[] { "d.M.yyyy", "d.M.yy", "yyyy-M-d" }, de, DateTimeStyles.None, out d)) return d;
        // mit schaltjahr davor lesen, sonst gibt es den 29.2. nicht
        if (!DateTime.TryParseExact(text.TrimEnd('.') + ".2000", "d.M.yyyy", de, DateTimeStyles.None, out d)) return null;
        for (int y = today.Year; ; y++)
        {
            if (d.Day > DateTime.DaysInMonth(y, d.Month)) continue;
            var next = new DateTime(y, d.Month, d.Day);
            if (next >= today) return next;
        }
    }

    static Action DaysUntil(Grid content)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(box);
        string seen = null;
        Action draw = delegate
        {
            string name = Config.Get("countdown-name", ""), date = Config.Get("countdown-datum", "");
            var key = name + "|" + date + "|" + DateTime.Today.DayOfYear;
            if (key == seen) return;
            seen = key;
            box.Children.Clear();
            var goal = Goal(date, DateTime.Today);
            if (goal == null)
            {
                box.Children.Add(Header("countdown", Sprache.T("countdown"), 191, 130, 255));
                var t = Text(Sprache.T("klicken und datum eintragen"), 13, 0.6, false);
                t.TextWrapping = TextWrapping.Wrap;
                box.Children.Add(t);
                return;
            }
            int days = (goal.Value - DateTime.Today).Days;
            box.Children.Add(Header("countdown", name == "" ? Sprache.T("countdown") : name, 191, 130, 255));
            box.Children.Add(new Viewbox { Height = 74, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = Text(Math.Abs(days).ToString(), 62, 1, true) });
            box.Children.Add(Text(days == 0 ? Sprache.T("heute!") : Sprache.T(days < 0 ? "tage her" : days == 1 ? "tag noch" : "tage noch"), 13, 0.9, true));
            box.Children.Add(Text(goal.Value.ToString(Sprache.En ? "MMM d, yyyy" : "d. MMMM yyyy", Culture), 11, 0.55, false));
        };
        draw();
        refresh["countdown"] = draw;
        return () => { if (Customize != null) Customize("countdown"); };
    }

    // ---------- netz ----------

    static string Speed(double bytes)
    {
        return bytes >= 1e6 ? (bytes / 1e6).ToString(bytes >= 1e7 ? "0" : "0.0", Culture) + " MB/s" : (bytes / 1e3).ToString("0", Culture) + " KB/s";
    }

    static Action Network(Grid content)
    {
        var box = new StackPanel();
        box.Children.Add(Header("netz", Sprache.T("netz"), 100, 210, 255));
        TextBlock down = Text("↓ 0 KB/s", 18, 1, true), up = Text("↑ 0 KB/s", 13, 0.7, true);
        box.Children.Add(down);
        box.Children.Add(up);
        content.Children.Add(box);
        var line = new Polyline { Stroke = Paint("netz"), StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        var area = new Polygon { Fill = Paint("netz"), Opacity = 0.25 };
        var chart = new Canvas { Width = Inner, Height = 58, VerticalAlignment = VerticalAlignment.Bottom, ClipToBounds = true };
        chart.Children.Add(area);
        chart.Children.Add(line);
        content.Children.Add(chart);
        var past = new Queue<double>();
        var before = new Dictionary<string, long[]>();
        var last = DateTime.MinValue;
        bool busy = false;
        Action draw = async delegate
        {
            if (busy) return;
            busy = true;
            try
            {
                var now = await Task.Run(() =>
                {
                    var all = new Dictionary<string, long[]>();
                    foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        try { var s = n.GetIPStatistics(); all[n.Id] = new[] { s.BytesReceived, s.BytesSent }; } catch { }
                    }
                    return all;
                });
                double span = (DateTime.Now - last).TotalSeconds, d = 0, u = 0;
                // vpn und filter zählen dieselben daten doppelt: nur der schnellste anschluss gilt
                if (span > 0.2 && span < 30)
                    foreach (var n in now)
                    {
                        long[] old;
                        if (!before.TryGetValue(n.Key, out old)) continue;
                        d = Math.Max(d, (n.Value[0] - old[0]) / span);
                        u = Math.Max(u, (n.Value[1] - old[1]) / span);
                    }
                before = now;
                last = DateTime.Now;
                down.Text = "↓ " + Speed(d);
                up.Text = "↑ " + Speed(u);
                past.Enqueue(d);
                while (past.Count > 40) past.Dequeue();
                double top = Math.Max(1e5, past.Max());
                var points = new PointCollection();
                int i = 40 - past.Count;
                foreach (var p in past) points.Add(new Point(i++ * Inner / 39, 56 - p / top * 52));
                line.Points = points;
                var closed = new PointCollection(points) { new Point(Inner, 58), new Point(points[0].X, 58) };
                area.Points = closed;
            }
            catch { }
            busy = false;
        };
        draw();
        refresh["netz"] = draw;
        return () => Start("ms-settings:network-status");
    }

    // ---------- weltuhr ----------

    public static readonly string[][] Towns =
    {
        new[] { "newyork", "new york", "Eastern Standard Time" }, new[] { "losangeles", "los angeles", "Pacific Standard Time" }, new[] { "saopaulo", "são paulo", "E. South America Standard Time" },
        new[] { "london", "london", "GMT Standard Time" }, new[] { "berlin", "berlin", "W. Europe Standard Time" }, new[] { "istanbul", "istanbul", "Turkey Standard Time" }, new[] { "dubai", "dubai", "Arabian Standard Time" },
        new[] { "delhi", "delhi", "India Standard Time" }, new[] { "tokio", "tokio", "Tokyo Standard Time" }, new[] { "seoul", "seoul", "Korea Standard Time" }, new[] { "sydney", "sydney", "AUS Eastern Standard Time" },
    };

    public static List<string> Chosen { get { return Config.Get("weltuhr", "newyork,london,tokio").Split(',').Where(x => x != "").ToList(); } }

    static Action World(Grid content)
    {
        var box = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(box);
        bool half = Config.Get("leiste-stunden", Sprache.En ? "12" : "24") == "12";
        string seen = null;
        Action draw = delegate
        {
            var key = Config.Get("weltuhr", "") + DateTime.Now.ToString("HHmm");
            if (key == seen) return;
            seen = key;
            box.Children.Clear();
            foreach (var t in Towns.Where(t => Chosen.Contains(t[0])).Take(4))
            {
                DateTime there;
                try { there = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "UTC", t[2]); } catch { continue; }
                int off = (there.Date - DateTime.Today).Days;
                var line = new DockPanel { Margin = new Thickness(0, 2, 0, 2) };
                var time = Text(there.ToString(half ? "h:mm" : "HH:mm", CultureInfo.InvariantCulture), 20, 1, true);
                DockPanel.SetDock(time, global::System.Windows.Controls.Dock.Right);
                line.Children.Add(time);
                var who = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                who.Children.Add(Text(Sprache.T(t[1]), 11.5, 1, true));
                who.Children.Add(Text(Sprache.T(off == 0 ? "heute" : off > 0 ? "morgen" : "gestern") + (half ? there.ToString(" tt", CultureInfo.InvariantCulture).ToLowerInvariant() : ""), 9.5, 0.55, false));
                line.Children.Add(who);
                box.Children.Add(line);
            }
            if (box.Children.Count == 0) box.Children.Add(Text(Sprache.T("klicken zum anlegen"), 13, 0.55, false));
        };
        draw();
        refresh["weltuhr"] = draw;
        return () => { if (Customize != null) Customize("weltuhr"); };
    }

    // ---------- jahr: jeder tag ein punkt ----------

    static Action Year(Grid content)
    {
        var box = new Grid();
        content.Children.Add(box);
        int seen = 0;
        Action draw = delegate
        {
            var today = DateTime.Today;
            if (today.DayOfYear == seen) return;
            seen = today.DayOfYear;
            box.Children.Clear();
            int days = DateTime.IsLeapYear(today.Year) ? 366 : 365;
            var head = new DockPanel { VerticalAlignment = VerticalAlignment.Top };
            var part = Text((int)Math.Floor((seen - 1) * 100.0 / days) + " %", 11, 0.7, true);
            DockPanel.SetDock(part, global::System.Windows.Controls.Dock.Right);
            head.Children.Add(part);
            head.Children.Add(Header("jahr", today.Year.ToString(), 255, 105, 97));
            box.Children.Add(head);
            var groups = new[] { new GeometryGroup(), new GeometryGroup(), new GeometryGroup() };
            const int columns = 23;
            const double step = Inner / columns;
            for (int i = 1; i <= days; i++)
                groups[i < seen ? 0 : i == seen ? 1 : 2].Children.Add(new EllipseGeometry(new Point(((i - 1) % columns + 0.5) * step, ((i - 1) / columns + 0.5) * step), i == seen ? 3 : 2, i == seen ? 3 : 2));
            var dots = new Canvas { Width = Inner, Height = 16 * step, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
            foreach (var g in groups) g.Freeze();
            var ink = Ink("jahr");
            dots.Children.Add(new Path { Data = groups[0], Fill = ink, Opacity = 0.9 });
            dots.Children.Add(new Path { Data = groups[2], Fill = ink, Opacity = 0.22 });
            dots.Children.Add(new Path { Data = groups[1], Fill = Paint("jahr") });
            box.Children.Add(dots);
            var rest = Text((days - seen) + " " + Sprache.T("tage noch"), 11, 0.6, false);
            rest.VerticalAlignment = VerticalAlignment.Bottom;
            box.Children.Add(rest);
        };
        draw();
        refresh["jahr"] = draw;
        return null;
    }

    // ---------- ai-limits und akkus ----------

    static Action AiLimits(Grid content)
    {
        var box = new StackPanel();
        content.Children.Add(box);
        string seen = null;
        Action draw = delegate
        {
            var all = Parts.On("limits") ? Limits.All : new List<Limit>();
            var key = Parts.On("limits") + string.Join(";", all.Select(l => l.Who + l.Span + l.Used));
            if (key == seen) return;
            seen = key;
            box.Children.Clear();
            box.Children.Add(Header("limits", Sprache.T("ai-limits: noch übrig"), 217, 119, 87));
            foreach (var l in all.Take(4)) Level(box, "limits", l.Who + " " + l.Span, 100 - l.Used + " %", (100 - l.Used) / 100.0);
            if (all.Count > 0) return;
            var t = Text(Sprache.T(Parts.On("limits") ? "limits werden geholt, gleich nochmal" : "ai-limits sind in den einstellungen aus"), 13, 0.6, false);
            t.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(t);
        };
        draw();
        refresh["limits"] = draw;
        return () => Limits.Refresh();
    }

    static Action Batteries(Grid content)
    {
        var box = new StackPanel();
        content.Children.Add(box);
        string seen = null;
        Action draw = delegate
        {
            var all = new List<KeyValuePair<string, int>>();
            var power = WF.SystemInformation.PowerStatus;
            if ((power.BatteryChargeStatus & (WF.BatteryChargeStatus.NoSystemBattery)) == 0 && power.BatteryLifePercent <= 1)
                all.Add(new KeyValuePair<string, int>("pc", (int)Math.Round(power.BatteryLifePercent * 100)));
            all.AddRange(Devices.Last.OrderByDescending(d => d.Value));
            var key = string.Join(";", all.Select(d => d.Key + d.Value));
            if (key == seen) return;
            seen = key;
            box.Children.Clear();
            box.Children.Add(Header("akku", Sprache.T("akkus"), 48, 209, 88));
            foreach (var d in all.Take(4)) Level(box, "akku", d.Key, d.Value < 0 ? "✓" : d.Value + " %", d.Value < 0 ? -1 : d.Value / 100.0);
            if (all.Count > 0) return;
            var t = Text(Sprache.T("kein gerät verbunden"), 13, 0.6, false);
            t.TextWrapping = TextWrapping.Wrap;
            box.Children.Add(t);
        };
        draw();
        refresh["akku"] = draw;
        return () => Start("ms-settings:bluetooth");
    }
}
