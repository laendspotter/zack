// die kleine insel: so schmal wie möglich, jedes ding (anruf, musik, ai, timer) macht sie ein stück breiter
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path = System.Windows.Shapes.Path;

public partial class Island
{
    const double TinyW = 76, TinyH = 22, Item = 22, ItemGap = 8;

    // links die logos, rechts was sich bewegt (timer, prozent, hüpfende balken)
    readonly StackPanel left = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    readonly StackPanel right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
    readonly Grid callLogo = new Grid { Width = Item, Height = Item };
    readonly Border coverSlot = new Border { Width = Item, Height = Item }; // platzhalter, das echte cover liegt drüber und wächst mit
    readonly StackPanel aiLogos = new StackPanel { Orientation = Orientation.Horizontal, Height = Item };
    readonly TextBlock smallTimer = new TextBlock(), aiPercent = new TextBlock();
    readonly StackPanel barsBox = new StackPanel { Orientation = Orientation.Horizontal, Height = Item };
    double compactW = TinyW;
    Thickness coverSmall = new Thickness(6, 5, 0, 0);
    string logosDrawn = "", callDrawn;

    public Func<string, int, ImageSource> AppLogo; // (name, prozess): zack kennt die apps

    void BuildSmall()
    {
        for (int i = 0; i < bars.Length; i++)
        {
            bars[i] = new System.Windows.Shapes.Rectangle
            {
                Width = 2.5, Height = 14, RadiusX = 1.2, RadiusY = 1.2, Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0),
                Fill = new SolidColorBrush(Color.FromRgb(48, 209, 88)), VerticalAlignment = VerticalAlignment.Center,
                RenderTransform = new ScaleTransform(1, 0.3), RenderTransformOrigin = new Point(0.5, 0.5)
            };
            barsBox.Children.Add(bars[i]);
        }
        foreach (var t in new[] { smallTimer, aiPercent })
        {
            t.FontSize = 12;
            t.VerticalAlignment = VerticalAlignment.Center;
            t.TextAlignment = TextAlignment.Right;
            t.MinWidth = 34; // sonst zappelt die breite bei jeder ziffer
        }
        smallTimer.Foreground = Orange;
        foreach (FrameworkElement e in new FrameworkElement[] { callLogo, coverSlot, aiLogos }) { e.Margin = new Thickness(0, 0, ItemGap, 0); left.Children.Add(e); }
        foreach (FrameworkElement e in new FrameworkElement[] { aiPercent, smallTimer, barsBox }) { e.Margin = new Thickness(ItemGap + 2, 0, 0, 0); right.Children.Add(e); }
        small.VerticalAlignment = VerticalAlignment.Top;
        small.Height = SmallH - 2;
        left.Height = right.Height = Item; // sonst klebt einzelner text oben
        small.Children.Add(left);
        small.Children.Add(right);
    }

    bool HasItems { get { return call != null || HasAi || timerEnd != null || (hasMusic && !idle); } }

    void DrawCallLogo()
    {
        if (call == null) { callDrawn = null; return; }
        if (callDrawn == call.Match) return;
        var img = AppLogo == null ? null : AppLogo(call.Name, call.Pid);
        callLogo.Children.Clear();
        if (img != null)
        {
            callDrawn = call.Match;
            var view = new Image { Source = img, Width = Item, Height = Item };
            RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
            callLogo.Children.Add(view);
        }
        else // apps noch nicht eingelesen oder keins gefunden: hörer, nächstes mal nochmal schauen
        {
            var glyph = Mac.Glyph("\uE717", 15, Green);
            glyph.HorizontalAlignment = HorizontalAlignment.Center;
            glyph.VerticalAlignment = VerticalAlignment.Center;
            callLogo.Children.Add(glyph);
        }
    }

    // pro ai-sorte eine kachel: logo, fortschritt als ring drumrum, bei mehreren gleichen eine hochzahl
    void DrawAiLogos(bool alone)
    {
        // feste reihenfolge, damit nix hin und her springt
        var kinds = HasAi ? tasks.OrderBy(t => t.Since).GroupBy(t => t.Who.ToLowerInvariant()).Take(3).ToList() : new List<IGrouping<string, AiTask>>();
        // was der ring zeigt: wartet auf dich > arbeitet > fertig
        var shown = kinds.Select(k => k.OrderBy(t => t.State == "frage" ? 0 : t.State == "status" ? 1 : 2).First()).ToList();
        var key = string.Join("|", kinds.Select((k, n) => k.Key + k.Count() + shown[n].State + shown[n].Progress).ToArray());
        if (key != logosDrawn)
        {
            logosDrawn = key;
            aiLogos.Children.Clear();
            for (int n = 0; n < kinds.Count; n++)
            {
                var tile = Tile(shown[n], kinds[n].Count());
                tile.Margin = new Thickness(n == 0 ? 0 : ItemGap, 0, 0, 0);
                aiLogos.Children.Add(tile);
            }
        }
        // text nur, wenn sonst nix da ist. bei mehreren sachen reicht der ring
        var top = alone && shown.Count == 1 ? shown[0] : null;
        aiPercent.Text = top == null ? "" : top.State == "fertig" ? Sprache.T("fertig") : top.State == "frage" ? Sprache.T("frage") : top.Progress >= 0 ? (int)Math.Round(top.Progress * 100) + " %" : "";
        aiPercent.Foreground = top == null || top.State == "status" ? Gray(170) : AiColor(top);
    }

    static readonly System.Diagnostics.Stopwatch spinClock = System.Diagnostics.Stopwatch.StartNew();

    static FrameworkElement Tile(AiTask t, int count)
    {
        var round = new Grid { Width = Item, Height = Item };
        round.Children.Add(new Ellipse { Stroke = Gray(50), StrokeThickness = 2 });
        double part = t.State != "status" ? 1 : t.Progress < 0 ? 0.25 : t.Progress;
        if (part >= 0.995) round.Children.Add(new Ellipse { Stroke = AiColor(t), StrokeThickness = 2 });
        else if (part > 0)
        {
            const double c = Item / 2, r = c - 1;
            double a = part * 2 * Math.PI;
            var line = new PathFigure { StartPoint = new Point(c, c - r) };
            line.Segments.Add(new ArcSegment(new Point(c + r * Math.Sin(a), c - r * Math.Cos(a)), new Size(r, r), 0, part > 0.5, SweepDirection.Clockwise, true));
            var turn = new RotateTransform(0, c, c);
            round.Children.Add(new Path
            {
                Data = new PathGeometry(new[] { line }), Stroke = AiColor(t), StrokeThickness = 2, RenderTransform = turn,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            });
            // ohne prozentzahl dreht sich das stück
            if (t.Progress < 0 && SystemParameters.ClientAreaAnimation)
            {
                var spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.4)) { RepeatBehavior = RepeatBehavior.Forever };
                Timeline.SetDesiredFrameRate(spin, 30);
                spin.BeginTime = TimeSpan.FromSeconds(-(spinClock.Elapsed.TotalSeconds % 1.4));
                turn.BeginAnimation(RotateTransform.AngleProperty, spin);
            }
        }
        var logo = Logo(t.Who, 12);
        logo.HorizontalAlignment = HorizontalAlignment.Center;
        logo.VerticalAlignment = VerticalAlignment.Center;
        round.Children.Add(logo);
        if (count < 2) return round;
        var both = new StackPanel { Orientation = Orientation.Horizontal, Height = Item };
        both.Children.Add(round);
        both.Children.Add(new TextBlock { Text = count.ToString(), FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = Gray(235), Margin = new Thickness(2, -2, 0, 0), VerticalAlignment = VerticalAlignment.Top });
        return both;
    }

    // inhalt nachziehen, breite ausrechnen und nur bei änderung animieren
    void Fit()
    {
        bool music = hasMusic && !idle;
        DrawCallLogo();
        bool alone = call == null && !music && timerEnd == null;
        DrawAiLogos(alone);
        smallTimer.Text = TimerText();
        callLogo.Visibility = Seen(call != null);
        coverSlot.Visibility = Seen(music);
        barsBox.Visibility = Seen(music && call == null && !HasAi && timerEnd == null); // die balken nur, wenn die musik allein ist
        Equalizer();
        aiLogos.Visibility = Seen(HasAi);
        aiPercent.Visibility = Seen(aiPercent.Text != "");
        smallTimer.Visibility = Seen(smallTimer.Text != "");

        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        left.Margin = right.Margin = new Thickness(0);
        left.Measure(free);
        right.Measure(free);
        double l = Math.Max(0, left.DesiredSize.Width - ItemGap), r = Math.Max(0, right.DesiredSize.Width - ItemGap - 2);
        bool any = HasItems;
        double width = !any ? TinyW : Math.Max(TinyW, Math.Ceiling(l == 0 || r == 0 ? l + r + 28 : l + r + 38));
        if (width == MiniW) width++; // diese breite bedeutet "schmaler balken"
        // nur eine seite belegt: mittig, sonst außen
        double inside = width - 2;
        left.Margin = new Thickness((r == 0 ? (inside - l) / 2 : 6) + dotSide / 4, 5, 0, 0);
        right.Margin = new Thickness(0, 5, (l == 0 ? (inside - r) / 2 : 11) + dotSide, 0);

        var spot = new Thickness(left.Margin.Left + (call != null ? Item + ItemGap : 0), 5, 0, 0);
        if (spot != coverSmall)
        {
            coverSmall = spot;
            if (!expanded) MoveCover(false);
        }
        bool changed = width != compactW;
        compactW = width;
        if (expanded || hud.Visibility == Visibility.Visible) return;
        if (changed) { aiDrawn = null; Animate(pill, WidthProperty, PillWidth(), 320); }
        Grow(PillHeight());
    }

    readonly TranslateTransform coverMove = new TranslateTransform(6, 5);

    void MoveCover(bool big)
    {
        Feder.To(coverMove, TranslateTransform.XProperty, big ? 18 : coverSmall.Left, big ? 0.42 : 0.34, big ? 0.74 : 0.92);
        Feder.To(coverMove, TranslateTransform.YProperty, big ? 16 : coverSmall.Top, big ? 0.42 : 0.34, big ? 0.74 : 0.92);
    }
}
