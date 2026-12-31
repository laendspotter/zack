// die insel oben: zeigt was grad läuft (spotify, browser, vlc ... alles was windows kennt)
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.Foundation;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

public partial class Island : Window
{
    const double SmallW = 250, SmallH = 34, BigW = 390, BigH = 158, TopGap = 6;
    // höchste insel: anruf mit musik + liedtext + drei ai-zeilen. plus luft fürs überschwingen
    const double WindowH = CallH + 64 + LyricsH + 14 + 3 * (AiRowH + DetailH + ChoiceH) + TopGap + 24;

    readonly Border pill = new Border();
    readonly Grid small = new Grid(), big = new Grid();
    // ein einziges cover, das zwischen klein und groß mitwächst
    readonly Border cover = new Border(), picture = new Border();
    readonly ImageBrush art = new ImageBrush { Stretch = Stretch.UniformToFill };
    readonly TranslateTransform slide = new TranslateTransform(0, -20);
    bool leaving;
    readonly TextBlock title = new TextBlock(), artist = new TextBlock();
    readonly TextBlock now = new TextBlock(), total = new TextBlock();
    readonly Rectangle fill = new Rectangle();
    readonly Rectangle[] bars = new Rectangle[4];
    readonly Path playIcon = new Path();
    readonly DispatcherTimer poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
    readonly DispatcherTimer collapse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
    readonly DispatcherTimer peek = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };

    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    string track = "";
    int artTries;
    bool playing, expanded, busy, hasMusic, enabled = true;
    DateTime lastPlaying = DateTime.MinValue;

    public bool Enabled
    {
        get { return enabled; }
        set { enabled = value; if (!value) Vanish(); }
    }

    double rest;  // höhe, auf der die insel sitzt
    public double Rest { set { rest = Top = value; } }

    bool? tucked; // vom skin gesteuert, sonst null

    // die ai-anzeige bleibt auch bei maximiertem fenster (dann mini), nur echtes vollbild blendet sie aus
    static bool Always { get { return Parts.On("immer"); } } // auch bei maximiert und vollbild da
    bool Tucked { get { return tucked == true && !Always; } }
    bool Covered() { return !Always && Fullscreen(); }

    bool Gone() { return Demo.Running || Always ? false : aiShown ? Fullscreen() : tucked ?? Fullscreen(); }

    public void Tuck(bool? away)
    {
        if (away == tucked) return;
        tucked = away;
        if (Demo.Running) return;
        if (aiShown) { Expand(false); aiDrawn = null; if (enabled && !Covered()) { Appear(); LayoutAi(); Raise(); } return; }
        if (away == true && !Always) Vanish();
        else if (away != null && enabled) { Appear(); Raise(); }
    }


    public bool Hovered { get { return IsVisible && pill.IsMouseOver; } }

    static SolidColorBrush Gray(byte v) { return new SolidColorBrush(Color.FromRgb(v, v, v)); }

    public Island()
    {
        Title = Sprache.T("zack insel");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent; // durchsichtige pixel lassen klicks durch
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = BigW + 20;
        Height = WindowH;
        Top = 0;
        FontFamily = Mac.Ui;
        Guard.Keep(this, () => new Rect((SystemParameters.PrimaryScreenWidth - (BigW + 20)) / 2, rest, BigW + 20, WindowH));

        pill.Background = Gray(8);
        pill.BorderBrush = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        pill.BorderThickness = new Thickness(1);
        pill.Width = TinyW;
        pill.Height = TinyH;
        pill.CornerRadius = new CornerRadius(TinyH / 2);
        pill.VerticalAlignment = VerticalAlignment.Top;
        pill.Margin = new Thickness(0, TopGap, 0, 0);

        BuildSmall();
        BuildBig();
        BuildCover();
        BuildCall();
        var layers = new Grid();
        layers.Children.Add(small);
        layers.Children.Add(big);
        layers.Children.Add(cover);
        layers.Children.Add(callBig);
        BuildLyrics(layers);
        BuildExtras(layers);
        BuildAi(layers);
        BuildDots(layers); // zuletzt, liegt über allem
        pill.Child = layers;
        pill.SizeChanged += delegate
        {
            double r = Math.Min(28, pill.ActualHeight / 2);
            pill.CornerRadius = new CornerRadius(r);
            layers.Clip = new RectangleGeometry(new Rect(0, 0, layers.ActualWidth, layers.ActualHeight), r, r);
        };
        pill.RenderTransform = slide;
        Content = pill;
        Opacity = 0;

        pill.MouseEnter += delegate { collapse.Stop(); peek.Stop(); Expand(true); UpdateLyrics(); };
        pill.MouseLeave += delegate { collapse.Start(); };
        collapse.Tick += delegate { collapse.Stop(); Expand(false); };
        peek.Tick += delegate { peek.Stop(); peek.Interval = TimeSpan.FromSeconds(3); if (!pill.IsMouseOver) Expand(false); };
        poll.Tick += async delegate { if (!Moving) await Refresh(); };
        IsVisibleChanged += delegate { Equalizer(); };
    }

    // ---------- aufbau ----------

    void BuildCover()
    {
        picture.Background = art;
        cover.Background = Gray(40);
        cover.Child = picture;
        cover.Width = cover.Height = 22;
        cover.HorizontalAlignment = HorizontalAlignment.Left;
        cover.VerticalAlignment = VerticalAlignment.Top;
        cover.RenderTransform = coverMove;
        cover.Cursor = Cursors.Hand;
        cover.MouseLeftButtonUp += delegate { if (expanded) OpenPlayer(); };
        cover.CornerRadius = picture.CornerRadius = new CornerRadius(7);
        cover.SizeChanged += delegate
        {
            // radius wächst mit: 7 bei klein, 14 bei groß
            cover.CornerRadius = picture.CornerRadius = new CornerRadius(7 + 7 * Math.Max(0, cover.ActualWidth - 22) / 38);
        };
    }

    static void Put(Grid g, FrameworkElement e, double left, double top)
    {
        e.HorizontalAlignment = HorizontalAlignment.Left;
        e.VerticalAlignment = VerticalAlignment.Top;
        e.Margin = new Thickness(left, top, 0, 0);
        g.Children.Add(e);
    }

    static void Text(TextBlock t, double size, byte color, double width)
    {
        t.FontSize = size;
        t.Foreground = Gray(color);
        t.Width = width;
        t.TextTrimming = TextTrimming.CharacterEllipsis;
    }

    Border Button(Path icon, string data, double left, Action click)
    {
        icon.Data = Geometry.Parse(data);
        icon.Fill = Brushes.White;
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var b = new Border { Width = 46, Height = 36, CornerRadius = new CornerRadius(18), Background = Brushes.Transparent, Child = icon, Cursor = Cursors.Hand };
        b.MouseEnter += delegate { b.Background = Gray(38); };
        b.MouseLeave += delegate { b.Background = Brushes.Transparent; };
        b.MouseLeftButtonUp += delegate { click(); };
        Feder.Press(b);
        Put(big, b, left, 112);
        return b;
    }

    void BuildBig()
    {
        big.Width = BigW - 2;
        big.Height = BigH - 2;
        big.HorizontalAlignment = HorizontalAlignment.Center;
        big.VerticalAlignment = VerticalAlignment.Top;
        big.Opacity = 0;
        big.IsHitTestVisible = false;
        Text(title, 15, 255, 275);
        title.FontWeight = FontWeights.SemiBold;
        Put(big, title, 92, 25);
        Text(artist, 13, 150, 275);
        Put(big, artist, 92, 47);

        Text(now, 11, 140, 40);
        Put(big, now, 18, 88);
        Text(total, 11, 140, 40);
        total.TextAlignment = TextAlignment.Right;
        Put(big, total, BigW - 60, 88);
        Put(big, new Rectangle { Width = 262, Height = 5, RadiusX = 2.5, RadiusY = 2.5, Fill = Gray(55) }, 63, 93);
        // breiter unsichtbarer streifen, damit man den balken trifft
        seekBar.MouseLeftButtonUp += (o, e) => { if (songLength > 0) Seek(e.GetPosition(seekBar).X / 262 * songLength); };
        fill.IsHitTestVisible = false;
        fill.Height = 5;
        fill.RadiusX = fill.RadiusY = 2.5;
        fill.Fill = Gray(230);
        Put(big, fill, 63, 93);
        Put(big, seekBar, 63, 87);

        Button(new Path(), "M9,0 L0,7 9,14 Z M18,0 L9,7 18,14 Z", 108, () => Command("prev"));
        Button(playIcon, "M0,0 L15,9 0,18 Z", 171, () => Command("toggle"));
        Button(new Path(), "M0,0 L9,7 0,14 Z M9,0 L18,7 9,14 Z", 234, () => Command("next"));
    }

    // ---------- anzeige ----------

    // solange die pille wächst oder schrumpft, warten alle regelmäßigen checks: sonst fehlen genau da bilder
    static readonly System.Diagnostics.Stopwatch sinceMove = new System.Diagnostics.Stopwatch();
    static bool Moving { get { return sinceMove.IsRunning && sinceMove.ElapsedMilliseconds < 380; } }
    static double widthTarget = double.NaN;

    static void Animate(IAnimatable target, DependencyProperty prop, double to, int ms)
    {
        if (!SystemParameters.ClientAreaAnimation) ms = 0;
        // die kleine pille macht platz für den statuspunkt
        if (target == thePill && prop == WidthProperty)
        {
            wanted = to;
            if (to < BigW - 1 && to != MiniW) to += 2 * dotSide; // der schmale balken macht innen platz
            if (to == widthTarget) return; // läuft schon dahin, nicht neu anfedern
            widthTarget = to;
        }
        if (target == thePill) sinceMove.Restart();
        double seconds = ms / 1000.0;
        // wie bei der echten insel: aufgehen federt, zugehen setzt sich ruhig
        if (prop == WidthProperty || prop == HeightProperty)
        {
            bool grows = !(to < (double)((DependencyObject)target).GetValue(prop));
            Feder.To(target, prop, to, grows ? 0.42 : 0.34, grows ? 0.74 : 0.92);
        }
        else Feder.To(target, prop, to, seconds * 1.4);
    }

    bool idle;

    // nix läuft: nur die schwarze pille
    void Idle()
    {
        LeaveAi();
        if (!enabled || Gone()) { Vanish(); return; }
        if (!idle)
        {
            EndCall();
            Expand(false);
            idle = true;
            hasMusic = false;
            if (Parts.On("musik")) track = "";
            Modules();
            RefreshExtras();
        }
        if (!IsVisible || leaving) Appear();
        Raise();
    }

    void Wake()
    {
        if (!idle) { Raise(); return; }
        Expand(false); // falls grad die uhr aufgeklappt ist
        idle = false;
        Modules();
        RefreshExtras();
        Raise();
        if (pill.IsMouseOver) Expand(true);
    }

    // über der leiste bleiben
    public void Raise()
    {
        if (IsVisible) Native.SetWindowPos(new WindowInteropHelper(this).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
    }

    // reinrutschen und einblenden
    void Appear()
    {
        if (Intro.Running || Demo.Hold) return;
        leaving = false;
        if (!IsVisible)
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Show();
        }
        Animate(this, OpacityProperty, 1, 220);
        Animate(slide, TranslateTransform.YProperty, 0, 260);
    }

    // hochrutschen, ausblenden, erst danach wirklich verstecken
    void Vanish()
    {
        if (!IsVisible || leaving) return;
        leaving = true;
        Animate(slide, TranslateTransform.YProperty, -20, 220);
        Feder.To(this, OpacityProperty, 0, 0.28, 1, delegate
        {
            if (!leaving) return; // inzwischen wieder aufgetaucht
            leaving = false;
            Hide();
            Expand(false);
        });
    }

    public void Expand(bool on)
    {
        if (idle && on && !HasPanel) return; // leer gibts nix aufzuklappen
        if (on == expanded) return;
        expanded = on;
        if (on) HideHud();
        Modules();
        foreach (var part in new FrameworkElement[] { big, callBig, aiBig, idlePanel }) Zoom(part, on);
        Animate(pill, WidthProperty, on ? BigW : PillWidth(), 320);
        Animate(idlePanel, OpacityProperty, on && idle ? 1 : 0, 220);
        idlePanel.IsHitTestVisible = on && idle;
        Grow(on ? BaseHeight : PillHeight());
        Animate(aiBig, OpacityProperty, on ? 1 : 0, 220);
        aiBig.IsHitTestVisible = on;
        Animate(callBig, OpacityProperty, on ? 1 : 0, 220);
        callBig.IsHitTestVisible = on;
        Animate(small, OpacityProperty, on ? 0 : 1, 140);
        Animate(big, OpacityProperty, on ? 1 : 0, 220);
        big.IsHitTestVisible = on;

        Animate(cover, WidthProperty, on ? 60 : 22, 320);
        Animate(cover, HeightProperty, on ? 60 : 22, 320);
        MoveCover(on);
        RefreshExtras();
        UpdateLyrics();
        if (HasAi) { aiDrawn = null; DrawAi(); } // wartebalken an oder aus
    }

    bool barsRun;

    // die balken hüpfen nur, solange man sie auch sieht
    static void Zoom(FrameworkElement part, bool on)
    {
        var scale = part.RenderTransform as ScaleTransform;
        if (scale == null)
        {
            part.RenderTransform = scale = new ScaleTransform(0.9, 0.9);
            part.RenderTransformOrigin = new Point(0.5, 0);
        }
        Feder.Scale(scale, on ? 1 : 0.9, on ? 0.42 : 0.26, on ? 0.78 : 1);
    }

    void Equalizer()
    {
        bool on = playing && IsVisible && !expanded && barsBox.Visibility == Visibility.Visible;
        if (on == barsRun) return;
        barsRun = on;
        for (int i = 0; i < bars.Length; i++)
        {
            var scale = (ScaleTransform)bars[i].RenderTransform;
            if (!on || !SystemParameters.ClientAreaAnimation) { Feder.To(scale, ScaleTransform.ScaleYProperty, 0.3, 0.35); continue; }
            Feder.Set(scale, ScaleTransform.ScaleYProperty, scale.ScaleY);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Dance(i));
        }
    }

    // jeder balken hat seinen eigenen unregelmäßigen rhythmus, sonst sieht es nach metronom aus
    static DoubleAnimationUsingKeyFrames Dance(int bar)
    {
        var random = new Random(bar * 31 + 5);
        var a = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        double t = 0;
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, TimeSpan.Zero));
        for (int k = 0; k < 7; k++)
        {
            t += 0.16 + random.NextDouble() * 0.16;
            double to = k % 2 == 0 ? 0.6 + random.NextDouble() * 0.4 : 0.2 + random.NextDouble() * 0.3;
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromSeconds(t), ease));
        }
        a.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, TimeSpan.FromSeconds(t + 0.22), ease));
        Timeline.SetDesiredFrameRate(a, 24); // spart cpu
        return a;
    }

    static string Time(double s) { var t = TimeSpan.FromSeconds(Math.Max(0, s)); return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"); }

    public void SetTrack(string name, string by, bool isPlaying, double pos, double dur)
    {
        if (isPlaying != playing)
        {
            playing = isPlaying;
            Equalizer();
            playIcon.Data = Geometry.Parse(playing ? "M0,0 H5 V18 H0 Z M10,0 H15 V18 H10 Z" : "M0,0 L15,9 0,18 Z");
        }
        title.Text = name;
        artist.Text = by;
        bool timed = dur > 0;
        songLength = dur;
        barPos = Math.Max(0, Math.Min(pos, dur));
        now.Text = timed ? Time(Math.Min(pos, dur)) : "";
        total.Text = timed ? Time(dur) : "live";
        double done = timed ? 262 * Math.Max(0, Math.Min(1, pos / dur)) : 0;
        if (expanded) Feder.To(fill, WidthProperty, done, 0.4);
        else Feder.Set(fill, WidthProperty, done);
    }

    // ---------- windows media ----------

    // der alte compiler kann windows-operationen nicht direkt awaiten, also selber einpacken
    // mit timeout: hängt eine app, darf die insel nicht mit einfrieren
    static async Task<T> Wait<T>(IAsyncOperation<T> op, int ms = 1500)
    {
        var done = new TaskCompletionSource<T>();
        op.Completed = (o, status) =>
        {
            try
            {
                if (status == AsyncStatus.Completed) done.TrySetResult(o.GetResults());
                else done.TrySetException(new InvalidOperationException("media-api: " + status));
            }
            catch (Exception ex) { done.TrySetException(ex); }
        };
        if (await Task.WhenAny(done.Task, Task.Delay(ms)) != done.Task) throw new TimeoutException("media-api antwortet nicht");
        return await done.Task;
    }

    public async void Start()
    {
        poll.Start();
        BuildMore();
        try { manager = await Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync(), 15000); }
        catch { } // älteres windows ohne media-api: dann halt nur anrufe
    }

    static bool IsPlaying(GlobalSystemMediaTransportControlsSession s)
    {
        return s != null && s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
    }

    class Now { public string Title, Artist; public bool Playing, Changed, Recent; }

    async Task Refresh()
    {
        if (busy) return;
        busy = true;
        try
        {
            if (Intro.Running || Demo.Hold) { if (IsVisible) Hide(); return; }
            if (Demo.Running) { DemoRefresh(); return; }
            UpdateDot();
            Sense.WantCall = Parts.On("anrufe");
            var current_call = Sense.WantCall ? Sense.Call : null;
            bool fresh = current_call != null && call == null;
            if (current_call == null) EndCall();
            // ai-meldungen gehen vor musik, anrufe gehen vor ai
            tasks.RemoveAll(t => t.Old);
            DropDeadButtons(); // auch im anruf
            var music = await ReadMedia();
            if (!Parts.On("musik")) music = null;
            hasMusic = music != null && music.Recent;
            bool ai = AiOwns(current_call != null) && HasAi;
            if (!ai) LeaveAi();

            if (current_call != null && !ai)
            {
                Wake();
                ShowCall(current_call);
                AlongCall();
                if (music != null && music.Recent) ShowCallMusic(true, music.Title, music.Artist, music.Playing);
                else ShowCallMusic(false, "", "", false);
                if (!enabled || Gone()) { Vanish(); return; }
                if (!IsVisible || leaving) Appear();
                if (fresh && !pill.IsMouseOver) { Expand(true); peek.Stop(); peek.Start(); }
                return;
            }

            // die ai hat die kleine pille, musik und anruf bleiben als module darüber
            if (ai)
            {
                if (current_call != null)
                {
                    ShowCall(current_call);
                    if (hasMusic) ShowCallMusic(true, music.Title, music.Artist, music.Playing);
                    else ShowCallMusic(false, "", "", false);
                }
                ShowAi();
                if (hasMusic && music.Changed && music.Playing && !pill.IsMouseOver && enabled && !Gone()) { Expand(true); peek.Stop(); peek.Start(); }
                return;
            }
            // pausiert bleibt sie noch ne minute da, bei vollbild (games, filme) ist sie weg
            if (music == null || !music.Recent) { Idle(); return; }
            Wake();
            Modules();
            Resize();
            if (!enabled || Gone()) { Vanish(); return; }
            if (!IsVisible || leaving) Appear();
            if (music.Changed && music.Playing && !pill.IsMouseOver) { Expand(true); peek.Stop(); peek.Start(); }
        }
        catch { Idle(); }
        finally { busy = false; }
    }

    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    string clockKey;
    double clockStart;

    // apple music meldet nur ganze sekunden (abgeschnitten). über mehrere meldungen ist die größte die genaueste
    double Exact(string key, double pos, bool isPlaying)
    {
        if (!isPlaying) { clockKey = null; return pos; }
        double start = pos - clock.Elapsed.TotalSeconds;
        if (key != clockKey || Math.Abs(start - clockStart) > 1.6) clockStart = start; // neuer song oder gespult
        else clockStart = Math.Max(clockStart, start);
        clockKey = key;
        return clock.Elapsed.TotalSeconds + clockStart;
    }

    // was windows grad abspielt, oder null
    async Task<Now> ReadMedia()
    {
        try
        {
            if (manager == null) return null;
            var current = manager.GetCurrentSession();
            session = IsPlaying(current) ? current : manager.GetSessions().FirstOrDefault(IsPlaying) ?? current;
            if (session == null) return null;

            var info = await Wait(session.TryGetMediaPropertiesAsync());
            if (info == null || string.IsNullOrEmpty(info.Title)) return null;
            bool isPlaying = IsPlaying(session);
            if (isPlaying) lastPlaying = DateTime.Now;

            var t = session.GetTimelineProperties();
            double pos = t.Position.TotalSeconds, dur = (t.EndTime - t.StartTime).TotalSeconds;
            if (isPlaying && t.LastUpdatedTime.Year > 2000) pos += (DateTimeOffset.Now - t.LastUpdatedTime).TotalSeconds;

            // apple music schreibt "künstler — album" in ein feld
            string by = info.Artist ?? "";
            int dash = by.IndexOf(" \u2014 ");
            if (dash > 0) by = by.Substring(0, dash);

            string key = info.Title + "|" + by;
            if ((session.SourceAppUserModelId ?? "").IndexOf("AppleMusic", StringComparison.OrdinalIgnoreCase) >= 0) pos = Exact(key, pos, isPlaying);
            bool changed = key != track;
            if (changed) { track = key; artTries = 0; art.ImageSource = null; Tint(null); }
            // browser liefern das cover oft erst etwas später
            if (art.ImageSource == null && info.Thumbnail != null && artTries++ < 8)
            {
                try
                {
                    using (var stream = await Wait(info.Thumbnail.OpenReadAsync()))
                    {
                        var reader = new DataReader(stream.GetInputStreamAt(0));
                        await Wait(reader.LoadAsync((uint)stream.Size));
                        var bytes = new byte[stream.Size];
                        reader.ReadBytes(bytes);
                        var mem = new MemoryStream(bytes);
                        var img = new BitmapImage();
                        img.BeginInit();
                        img.CacheOption = BitmapCacheOption.OnLoad;
                        img.DecodePixelHeight = 180;
                        img.StreamSource = mem;
                        img.EndInit();
                        art.ImageSource = img;
                        Feder.FadeIn(picture, 0.45);
                        Tint(Accent(img));
                    }
                }
                catch { }
            }
            SetTrack(info.Title, by, isPlaying, pos, dur);
            if (changed) { Feder.FadeIn(title, 0.4); Feder.FadeIn(artist, 0.55); }
            // texte nur für musikprogramme, videotitel aus dem browser gehen nicht ins netz
            var source = session.SourceAppUserModelId ?? "";
            bool music = source.IndexOf("AppleMusic", StringComparison.OrdinalIgnoreCase) >= 0 || source.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0;
            fromMusicApp = music;
            canSeek = session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled;
            seekBar.Cursor = canSeek ? Cursors.Hand : Cursors.Arrow;
            LeadFor(source.IndexOf("Spotify", StringComparison.OrdinalIgnoreCase) >= 0);
            LyricsSong(music ? info.Title : null, by, dur, pos, isPlaying);
            bool recent = (DateTime.Now - lastPlaying).TotalSeconds < 60 || pill.IsMouseOver;
            return new Now { Title = info.Title, Artist = by, Playing = isPlaying, Changed = changed, Recent = recent };
        }
        catch { return null; } // app wurde grad geschlossen o.ä.
    }

    // durchschnittsfarbe, hell gezogen damit sie auf schwarz leuchtet
    static Color Accent(BitmapSource img)
    {
        var small = new TransformedBitmap(img, new ScaleTransform(12.0 / img.PixelWidth, 12.0 / img.PixelHeight));
        var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight;
        var px = new byte[w * h * 4];
        bgra.CopyPixels(px, w * 4, 0);
        double r = 0, g = 0, b = 0, sum = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            // bunte pixel zählen mehr als graue
            double weight = 1 + Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2]));
            b += px[i] * weight; g += px[i + 1] * weight; r += px[i + 2] * weight; sum += weight;
        }
        r /= sum; g /= sum; b /= sum;
        double up = 255 / Math.Max(60, Math.Max(r, Math.Max(g, b)));
        Func<double, byte> mix = v => (byte)(Math.Min(255, v * up) * 0.75 + 255 * 0.25);
        return Color.FromRgb(mix(r), mix(g), mix(b));
    }

    void Tint(Color? color)
    {
        foreach (var bar in bars) bar.Fill = new SolidColorBrush(color ?? Color.FromRgb(48, 209, 88));
        fill.Fill = color == null ? Gray(230) : new SolidColorBrush(color.Value);
        if (color == null) { pill.Background = Gray(8); return; }
        var c = color.Value;
        // oben schwarz wie die insel, nach unten leuchtet das cover durch
        pill.Background = new LinearGradientBrush(Color.FromRgb(8, 8, 8), Color.FromRgb((byte)(c.R * 0.3), (byte)(c.G * 0.3), (byte)(c.B * 0.3)), 90);
    }

    // klick aufs cover holt die musik-app nach vorn
    void OpenPlayer()
    {
        if (session == null) return;
        var id = session.SourceAppUserModelId ?? "";
        if (id.Contains("!")) { Mac.Open("explorer.exe", "shell:AppsFolder\\" + id); return; }
        var name = System.IO.Path.GetFileNameWithoutExtension(id);
        var p = System.Diagnostics.Process.GetProcessesByName(name).FirstOrDefault(x => x.MainWindowHandle != IntPtr.Zero);
        if (p == null) return;
        if (Native.IsIconic(p.MainWindowHandle)) Native.ShowWindow(p.MainWindowHandle, 9);
        Native.SetForegroundWindow(p.MainWindowHandle);
    }

    // für das kontrollzentrum
    public string NowTitle { get { return track == "" ? null : title.Text; } }
    public string NowArtist { get { return artist.Text; } }
    public ImageSource NowCover { get { return art.ImageSource; } }
    public bool NowPlaying { get { return playing; } }
    public double NowPos { get { return barPos; } }
    public double NowLength { get { return songLength; } }
    public bool NowCanSeek { get { return canSeek; } }
    public void SeekTo(double seconds) { Seek(seconds); }
    bool fromMusicApp;
    public bool NowIsMusic { get { return fromMusicApp; } } // spotify oder apple music, nicht irgendein video

    readonly Rectangle seekBar = new Rectangle { Width = 262, Height = 17, Fill = Brushes.Transparent };
    bool canSeek;          // spotify ja, apple music erlaubt es nicht
    double songLength, barPos;

    async void Seek(double seconds)
    {
        if (!canSeek || session == null) return;
        try
        {
            var start = session.GetTimelineProperties().StartTime.TotalSeconds;
            await Wait(session.TryChangePlaybackPositionAsync((long)((start + Math.Max(0, seconds)) * TimeSpan.TicksPerSecond)));
        }
        catch { }
    }

    public async void Command(string what)
    {
        try
        {
            var s = session ?? (manager == null ? null : manager.GetCurrentSession());
            if (s == null) return;
            if (what == "toggle") await Wait(s.TryTogglePlayPauseAsync());
            else if (what == "next") await Wait(s.TrySkipNextAsync());
            else await Wait(s.TrySkipPreviousAsync());
            lastPlaying = DateTime.Now;
        }
        catch { }
    }

    // ---------- fenster-kram ----------

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int l, t, r, b; }
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    public static bool Fullscreen(System.Windows.Forms.Screen on = null)
    {
        var screen = on ?? System.Windows.Forms.Screen.PrimaryScreen;
        int state;
        if (screen.Primary && SHQueryUserNotificationState(out state) == 0 && state == 3) return true;
        var h = GetForegroundWindow();
        var cls = new StringBuilder(64);
        GetClassName(h, cls, 64);
        if (cls.ToString() == "Progman" || cls.ToString() == "WorkerW") return false; // desktop
        if (IsZoomed(h) && (GetWindowLong(h, -16) & 0x40000) != 0) return false;
        RECT r;
        if (!GetWindowRect(h, out r)) return false;
        var b = screen.Bounds;
        return r.l <= b.Left && r.t <= b.Top && r.r >= b.Right && r.b >= b.Bottom;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        // nicht in alt+tab, klaut nie den fokus
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000);
    }
}
