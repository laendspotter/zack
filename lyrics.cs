// liedtexte unter der insel, von lrclib.net (freie datenbank, kein konto)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public class Lyrics
{
    public List<string> Lines = new List<string>();
    public List<double> Times = new List<double>(); // leer = text ohne zeitstempel
    public const string Pause = "● ● ●";
    public string Note;                             // statt text: "kein text gefunden" o.ä.

    // wirft bei netzproblemen, sonst kommt immer was zurück
    public static Lyrics Load(string title, string artist, double duration)
    {
        var hit = Find(title, artist, duration);
        // "(2018 remaster)", "[live]", "feat. x" stören oft die suche
        var plain = Regex.Replace(title, @"\s*[\(\[].*?[\)\]]|\s+-\s+.*remaster.*$|\s+feat\..*$", "", RegexOptions.IgnoreCase).Trim();
        if (hit == null && plain.Length > 0 && plain != title) hit = Find(plain, artist, duration);

        var result = new Lyrics();
        if (hit == null) { result.Note = "kein text gefunden"; return result; }
        if (true.Equals(Value(hit, "instrumental"))) { result.Note = "instrumental"; return result; }
        var synced = Value(hit, "syncedLyrics") as string;
        if (!string.IsNullOrEmpty(synced))
            foreach (Match m in Regex.Matches(synced, @"^\[(\d+):(\d+(?:\.\d+)?)\](.*)$", RegexOptions.Multiline))
            {
                result.Times.Add(int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
                var text = m.Groups[3].Value.Trim();
                result.Lines.Add(text.Length == 0 ? Pause : text);
            }
        else
        {
            var text = Value(hit, "plainLyrics") as string;
            if (!string.IsNullOrEmpty(text))
                foreach (var l in text.Split('\n')) result.Lines.Add(l.Trim());
        }
        if (result.Lines.Count == 0) result.Note = "kein text gefunden";
        return result;
    }

    static object Value(Dictionary<string, object> d, string key) { object v; return d.TryGetValue(key, out v) ? v : null; }

    // die länge muss passen, sonst laufen die zeilen daneben
    static Dictionary<string, object> Find(string title, string artist, double duration)
    {
        var json = Get("https://lrclib.net/api/search?track_name=" + Uri.EscapeDataString(title) + "&artist_name=" + Uri.EscapeDataString(artist));
        var list = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(json) as IEnumerable;
        Dictionary<string, object> best = null;
        double bestScore = double.MaxValue;
        if (list != null)
            foreach (Dictionary<string, object> item in list)
            {
                double off = duration > 0 ? Math.Abs(Convert.ToDouble(Value(item, "duration") ?? 0, CultureInfo.InvariantCulture) - duration) : 0;
                if (off > 4) continue;
                double score = off + (string.IsNullOrEmpty(Value(item, "syncedLyrics") as string) ? 100 : 0);
                if (score < bestScore) { best = item; bestScore = score; }
            }
        return best;
    }

    static string Get(string url)
    {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // tls 1.2
        var request = (HttpWebRequest)WebRequest.Create(url);
        request.UserAgent = "zack-launcher";
        request.Timeout = 10000;
        using (var response = request.GetResponse())
        using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            return reader.ReadToEnd();
    }
}

public partial class Island
{
    const double LyricsH = 196, LyricsLineH = 52;
    double lyricsHeight = LyricsH; // nur eine zeile (instrumental, kein text) = kleiner block
    static readonly string LyricsOff = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lyrics-aus");

    readonly Grid lyricsBox = new Grid { Visibility = Visibility.Collapsed, ClipToBounds = true, Background = Brushes.Transparent };
    readonly StackPanel lyricsList = new StackPanel();
    readonly TranslateTransform lyricsScroll = new TranslateTransform();
    readonly DispatcherTimer lyricsTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
    readonly Dictionary<string, Lyrics> lyricsCache = new Dictionary<string, Lyrics>();
    readonly List<Border> lyricsButtons = new List<Border>();
    // sekunden, die der text früher kommt. jede musik-app meldet anders genau, also jede mit eigenem wert
    string leadFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "lyrics-takt.txt");
    double lead = 1.6;
    bool? leadSpotify;
    bool lyricsOn = !File.Exists(LyricsOff), lyricsOpen;
    string songKey, songTitle, songArtist, shownKey;
    double songDur, songPos;
    DateTime songAt;
    Lyrics lyrics;
    int line = -1;

    void LeadFor(bool spotify)
    {
        if (leadSpotify == spotify) return;
        leadSpotify = spotify;
        leadFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, spotify ? "lyrics-takt-spotify.txt" : "lyrics-takt.txt");
        lead = spotify ? 0.3 : 1.6;
        double v;
        try { if (File.Exists(leadFile) && double.TryParse(File.ReadAllText(leadFile).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) lead = v; }
        catch { }
    }

    readonly TextBlock leadLabel = new TextBlock
    {
        FontSize = 11.5, Foreground = Brushes.White, Background = new SolidColorBrush(Color.FromArgb(230, 60, 60, 66)), Padding = new Thickness(8, 3, 8, 3),
        HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 24, 12, 0), Visibility = Visibility.Collapsed,
    };
    readonly DispatcherTimer leadHide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };

    void ShowLead()
    {
        leadLabel.Text = "text " + lead.ToString("+0.0;-0.0;0.0", CultureInfo.GetCultureInfo("de-DE")) + " s";
        leadLabel.Visibility = Visibility.Visible;
        leadHide.Stop();
        leadHide.Start();
    }

    Brush lyricsFade;

    void BuildLyrics(Grid layers)
    {
        lyricsBox.Width = BigW - 2;
        lyricsBox.Height = LyricsH - 12;
        lyricsBox.HorizontalAlignment = HorizontalAlignment.Center;
        lyricsBox.VerticalAlignment = VerticalAlignment.Top;
        // canvas, damit die liste höher sein darf als das fenster drumrum
        var canvas = new Canvas();
        lyricsList.Width = BigW - 48;
        lyricsList.RenderTransform = lyricsScroll;
        Canvas.SetLeft(lyricsList, 23);
        canvas.Children.Add(lyricsList);
        lyricsBox.Children.Add(canvas);
        leadHide.Tick += delegate { leadHide.Stop(); leadLabel.Visibility = Visibility.Collapsed; };
        lyricsBox.Children.Add(leadLabel);
        // oben und unten weich ausblenden
        lyricsBox.OpacityMask = lyricsFade = new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Black, 0.14),
            new GradientStop(Colors.Black, 0.88), new GradientStop(Colors.Transparent, 1),
        }, 90);
        // mausrad: mit zeitstempeln den takt schieben, ohne den text scrollen
        lyricsBox.MouseWheel += (s, e) =>
        {
            if (lyrics == null) return;
            if (lyrics.Times.Count > 0)
            {
                lead = Math.Max(-3, Math.Min(3, lead + Math.Sign(e.Delta) * 0.2));
                ShowLead();
                try { File.WriteAllText(leadFile, lead.ToString(CultureInfo.InvariantCulture)); }
                catch { }
                Highlight(SongNow());
                return;
            }
            double min = Math.Min(0, lyricsBox.Height - lyricsList.ActualHeight - 24);
            ScrollLyrics(Math.Max(min, Math.Min(14, lyricsScroll.Y + e.Delta / 3.0)), 120);
        };
        layers.Children.Add(lyricsBox);

        lyricsButtons.Add(LyricsButton(big, 310, 112, 46, 36));
        lyricsButtons.Add(LyricsButton(callMusic, 222, 10, 44, 44));
        MarkLyricsButtons();
        lyricsTick.Tick += delegate { Highlight(SongNow()); };
    }

    Border LyricsButton(Grid parent, double left, double top, double w, double h)
    {
        var glyph = Mac.Glyph("\uE8BD", 16, Brushes.White);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        glyph.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(h / 2), Child = glyph, Cursor = System.Windows.Input.Cursors.Hand };
        b.MouseLeftButtonUp += delegate
        {
            lyricsOn = !lyricsOn;
            try { if (lyricsOn) File.Delete(LyricsOff); else File.WriteAllText(LyricsOff, ""); }
            catch { }
            MarkLyricsButtons();
            UpdateLyrics();
        };
        Put(parent, b, left, top);
        return b;
    }

    void MarkLyricsButtons()
    {
        foreach (var b in lyricsButtons)
        {
            b.Background = lyricsOn ? Gray(55) : Brushes.Transparent;
            b.Opacity = lyricsOn ? 1 : 0.55;
        }
    }

    // was grad läuft; null = kein musikprogramm, dann kein text (und nix geht ins netz)
    void LyricsSong(string title, string artist, double duration, double pos, bool isPlaying)
    {
        songKey = title == null ? null : title + "|" + artist + "|" + (int)duration;
        songTitle = title;
        songArtist = artist;
        songDur = duration;
        songPos = pos;
        songAt = isPlaying ? DateTime.Now : DateTime.MinValue;
        foreach (var b in lyricsButtons) b.Visibility = title == null ? Visibility.Hidden : Visibility.Visible;
        UpdateLyrics();
    }

    double SongNow() { return songPos + (songAt == DateTime.MinValue ? 0 : (DateTime.Now - songAt).TotalSeconds); }

    // nur beim drüberfahren, nicht beim kurzen aufploppen
    void UpdateLyrics()
    {
        bool want = (lyricsOn || Demo.Running) && !idle && expanded && (pill.IsMouseOver || Demo.Running) && songKey != null && (call != null ? withMusic : hasMusic);
        if (want != lyricsOpen)
        {
            lyricsOpen = want;
            lyricsBox.Visibility = want ? Visibility.Visible : Visibility.Collapsed;
            if (want) { lyricsTick.Start(); Feder.FadeIn(lyricsBox, 0.4); }
            else
            {
                lyricsTick.Stop();
                if (lyrics == null) shownKey = null; // hat nicht geklappt, nächstes mal neu probieren
            }
            Resize();
        }
        if (want && shownKey != songKey) LoadLyrics();
    }

    readonly Dictionary<string, Task<Lyrics>> loadingLyrics = new Dictionary<string, Task<Lyrics>>();

    async void LoadLyrics()
    {
        var key = shownKey = songKey;
        Lyrics found;
        if (!lyricsCache.TryGetValue(key, out found))
        {
            ShowLyrics(null, Sprache.T("text wird geladen …"));
            // Bei erneutem Öffnen übernimmt der laufende Abruf die Anzeige.
            if (loadingLyrics.ContainsKey(key)) return;
            string title = songTitle, artist = songArtist;
            double duration = songDur;
            try
            {
                var request = Task.Run(() => Lyrics.Load(title, artist, duration));
                loadingLyrics.Add(key, request);
                found = await request;
            }
            catch
            {
                if (shownKey == key) ShowLyrics(null, Sprache.T("text grad nicht erreichbar"));
                return;
            }
            finally { loadingLyrics.Remove(key); }
            if (lyricsCache.Count >= 64) lyricsCache.Remove(lyricsCache.Keys.First());
            lyricsCache[key] = found;
        }
        if (shownKey == key) ShowLyrics(found, found.Note);
    }

    void ShowLyrics(Lyrics found, string note)
    {
        lyrics = found; // bleibt null, solange nix geladen ist
        line = -1;
        lyricsList.Children.Clear();
        // eine einzelne zeile braucht kein großes feld
        bool one = note != null || found.Lines.Count <= 1;
        lyricsHeight = one ? LyricsLineH : LyricsH;
        lyricsBox.Height = lyricsHeight - 12;
        lyricsBox.OpacityMask = one ? null : lyricsFade;
        ScrollLyrics(one ? 7 : 14, 0);
        Resize();
        if (note != null) { lyricsList.Children.Add(LyricLine(note, 0.5)); return; }
        bool synced = found.Times.Count > 0;
        foreach (var text in found.Lines)
        {
            var l = LyricLine(text, synced ? 0.35 : 0.9);
            if (synced) l.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 3.2 };
            if (synced && canSeek)
            {
                double at = found.Times[lyricsList.Children.Count];
                l.Cursor = System.Windows.Input.Cursors.Hand;
                l.MouseLeftButtonUp += delegate { Seek(at); };
            }
            lyricsList.Children.Add(l);
        }
        Highlight(SongNow());
    }

    static void Focus(TextBlock t, bool on)
    {
        Animate(t, OpacityProperty, on ? 1 : 0.35, 220);
        // die aktuelle zeile ganz ohne effekt, sonst bleibt sie matschig
        if (on)
        {
            var old = t.Effect as System.Windows.Media.Effects.BlurEffect;
            if (old != null) Feder.To(old, System.Windows.Media.Effects.BlurEffect.RadiusProperty, 0, 0.3, 1, delegate { if (t.Effect == old) t.Effect = null; });
            return;
        }
        var blur = new System.Windows.Media.Effects.BlurEffect { Radius = 0 };
        t.Effect = blur;
        Animate(blur, System.Windows.Media.Effects.BlurEffect.RadiusProperty, 3.2, 220);
    }

    static TextBlock LyricLine(string text, double opacity)
    {
        return new TextBlock
        {
            Text = text, FontSize = 20, FontWeight = FontWeights.Bold, Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10), Opacity = opacity,
        };
    }

    void Highlight(double pos)
    {
        if (lyrics == null || lyrics.Times.Count == 0) return;
        int at = -1;
        while (at + 1 < lyrics.Times.Count && lyrics.Times[at + 1] <= pos + lead) at++;
        if (at == line) { Breathe(pos); return; }
        if (line >= 0) Focus((TextBlock)lyricsList.Children[line], false);
        line = at;
        if (at < 0) return;
        var current = (TextBlock)lyricsList.Children[at];
        Focus(current, true);
        Breathe(pos);
        lyricsList.UpdateLayout();
        // aktuelle zeile ins obere drittel
        ScrollLyrics(Math.Min(14, 44 - current.TranslatePoint(new Point(0, 0), lyricsList).Y), 320);
    }

    // während einer pause leuchtet ein punkt nach dem anderen auf, so sieht man wie lang noch
    void Breathe(double pos)
    {
        if (line < 0 || lyrics.Lines[line] != Lyrics.Pause) return;
        var t = (TextBlock)lyricsList.Children[line];
        double from = lyrics.Times[line], to = line + 1 < lyrics.Times.Count ? lyrics.Times[line + 1] : from + 10;
        double done = Math.Max(0, Math.Min(1, (pos + lead - from) / Math.Max(1, to - from)));
        int lit = 1 + Math.Min(2, (int)(done * 3));
        if (t.Inlines.Count == 3 && lit.Equals(t.Tag)) return;
        t.Tag = lit;
        t.Inlines.Clear();
        for (int i = 0; i < 3; i++)
            t.Inlines.Add(new System.Windows.Documents.Run(i < 2 ? "● " : "●") { Foreground = i < lit ? Brushes.White : Gray(90) });
    }

    void ScrollLyrics(double y, int ms)
    {
        Feder.To(lyricsScroll, TranslateTransform.YProperty, y, ms / 1000.0, 1);
    }
}

