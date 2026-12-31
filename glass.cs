// dickes liquid glass: fase, zweite innenkante, seitenfläche und brechung am rand
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

public static class Glas
{
    public static bool On { get; private set; }
    static readonly System.Collections.Generic.List<UIElement> parts = new System.Collections.Generic.List<UIElement>();
    static Glas() { On = Config.Get("glas", "an") == "an"; }

    public static void Set(bool on)
    {
        On = on;
        Config.Set("glas", on ? "an" : "aus");
        foreach (var p in parts) p.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    // alles, was nur zum 3d-glas gehört, verschwindet mit dem schalter
    public static T Part<T>(T e) where T : UIElement
    {
        parts.Add(e);
        e.Visibility = On ? Visibility.Visible : Visibility.Collapsed;
        return e;
    }

    // ecken nachziehen, wenn sich die form ändert (insel)
    public static void Radius(Grid edge, double radius)
    {
        foreach (Border b in edge.Children) b.CornerRadius = new CornerRadius(Math.Max(0, radius - b.Margin.Left));
        edge.Tag = radius;
        Clip(edge);
    }

    static void Clip(Grid g)
    {
        double r = Math.Min((double)g.Tag, Math.Min(g.ActualWidth, g.ActualHeight) / 2);
        g.Clip = new RectangleGeometry(new Rect(0, 0, g.ActualWidth, g.ActualHeight), r, r);
    }
    static Brush Light(byte top, byte mid, byte bottom)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.25, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(top, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(mid, 255, 255, 255), 0.35));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.65));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(bottom, 255, 255, 255), 1));
        g.Freeze();
        return g;
    }

    // nur das licht: liegt über allem und lässt klicks durch
    public static Grid Edge(double radius, double depth)
    {
        var g = new Grid { IsHitTestVisible = false };
        // eine weiche fase und eine saubere lichtkante, mehr nicht
        double soft = depth * 0.6;
        g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(soft), BorderBrush = Light(60, 15, 35), Effect = new BlurEffect { Radius = soft * 1.5 } });
        g.Children.Add(new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(1), BorderBrush = Light(130, 35, 70) });
        g.Tag = radius;
        g.SizeChanged += delegate { Clip(g); };
        return Part(g);
    }

    // ganzes glasstück: back zeigt den hintergrund, rim denselben vergrößert (brechung)
    public static Grid Piece(double radius, double depth, Brush back, Brush rim, Color tint, UIElement content)
    {
        var piece = new Grid();
        // seitenfläche: dieselbe form ein stück tiefer
        piece.Children.Add(Part(new Border
        {
            CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(Color.FromArgb(45, 210, 220, 235)),
            RenderTransform = new TranslateTransform(0, depth * 0.45),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 6, Direction = 270, Opacity = 0.4 }
        }));
        piece.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = back });
        piece.Children.Add(Part(new Border { CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(depth), BorderBrush = rim }));
        piece.Children.Add(new Border { CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(tint) });
        piece.Children.Add(new Border { Child = content });
        piece.Children.Add(Edge(radius, depth));
        return piece;
    }
}
