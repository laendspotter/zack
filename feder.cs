// echte federn statt fester kurven: wird mitten in der bewegung das ziel geändert, bleibt das tempo erhalten.
// läuft bild für bild, aber nur solange sich wirklich was bewegt
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

public static class Feder
{
    class Spring
    {
        public double X, V, To, Omega, Damping;
        public Action Done;
    }

    static readonly Dictionary<Tuple<IAnimatable, DependencyProperty>, Spring> active = new Dictionary<Tuple<IAnimatable, DependencyProperty>, Spring>();
    static TimeSpan last;
    static bool running;

    // response = ungefähre dauer in sekunden, damping 1 = ohne nachschwingen, darunter federt es
    public static void To(IAnimatable target, DependencyProperty prop, double to, double response, double damping = 1, Action done = null)
    {
        // tempo und federn aus den einstellungen
        var pace = Config.Get("anim-tempo", "normal");
        response *= pace == "ruhig" ? 1.6 : pace == "flott" ? 0.6 : pace == "aus" ? 0 : 1;
        var spring = Config.Get("anim-federn", "normal");
        if (spring == "keins") damping = 1;
        else if (spring == "viel") damping = Math.Min(damping, 1) * 0.65;
        if (!SystemParameters.ClientAreaAnimation || response <= 0) // animationen in windows aus = aus
        {
            Set(target, prop, to);
            if (done != null) done();
            return;
        }
        var key = Tuple.Create(target, prop);
        Spring s;
        if (!active.TryGetValue(key, out s))
        {
            double from = (double)((DependencyObject)target).GetValue(prop);
            if (double.IsNaN(from)) from = to;
            Set(target, prop, from); // alte wpf-animation weg, wert behalten
            active[key] = s = new Spring { X = from };
        }
        s.To = to;
        s.Omega = 2 * Math.PI / response;
        s.Damping = damping;
        s.Done = done;
        if (running) return;
        running = true;
        last = TimeSpan.Zero;
        CompositionTarget.Rendering += Step;
    }

    // sofort hinsetzen und jede bewegung darauf beenden
    public static void Set(IAnimatable target, DependencyProperty prop, double value)
    {
        active.Remove(Tuple.Create(target, prop));
        target.BeginAnimation(prop, null);
        Write(target, prop, value);
    }

    static void Write(IAnimatable target, DependencyProperty prop, double value)
    {
        // breite, höhe und unschärfe dürfen beim überschwingen nie negativ werden
        if (prop == FrameworkElement.WidthProperty || prop == FrameworkElement.HeightProperty || prop == System.Windows.Media.Effects.BlurEffect.RadiusProperty) value = Math.Max(0, value);
        else if (prop == UIElement.OpacityProperty) value = Math.Max(0, Math.Min(1, value));
        ((DependencyObject)target).SetValue(prop, value);
    }

    static void Step(object sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == last) return; // wpf meldet manche bilder doppelt
        double dt = last == TimeSpan.Zero ? 1.0 / 60 : Math.Min(0.064, (now - last).TotalSeconds);
        last = now;

        var finished = new List<Action>();
        foreach (var pair in active.ToArray())
        {
            var s = pair.Value;
            var prop = pair.Key.Item2;
            double x = s.X - s.To, w = s.Omega, z = s.Damping, decay;
            if (z < 1)
            {
                double wd = w * Math.Sqrt(1 - z * z), b = (s.V + z * w * x) / wd, cos = Math.Cos(wd * dt), sin = Math.Sin(wd * dt);
                decay = Math.Exp(-z * w * dt);
                s.V = decay * ((b * wd - x * z * w) * cos - (x * wd + b * z * w) * sin);
                x = decay * (x * cos + b * sin);
            }
            else
            {
                double b = s.V + w * x;
                decay = Math.Exp(-w * dt);
                s.V = decay * (s.V - w * b * dt);
                x = decay * (x + b * dt);
            }
            s.X = s.To + x;
            // deckkraft und skalierung laufen von 0 bis 1, alles andere in pixeln
            double near = prop == UIElement.OpacityProperty || prop == ScaleTransform.ScaleXProperty || prop == ScaleTransform.ScaleYProperty ? 0.002 : 0.25;
            bool rest = Math.Abs(x) < near && Math.Abs(s.V) < near * 20;
            Write(pair.Key.Item1, prop, rest ? s.To : s.X);
            if (!rest) continue;
            active.Remove(pair.Key);
            if (s.Done != null) finished.Add(s.Done);
        }
        foreach (var done in finished) done(); // darf selber wieder was anstoßen
        if (active.Count > 0) return;
        running = false;
        CompositionTarget.Rendering -= Step;
    }

    // von unsichtbar einblenden
    public static void FadeIn(UIElement e, double response = 0.3)
    {
        Set(e, UIElement.OpacityProperty, 0);
        To(e, UIElement.OpacityProperty, 1, response);
    }

    public static void Scale(ScaleTransform t, double to, double response, double damping = 1)
    {
        To(t, ScaleTransform.ScaleXProperty, to, response, damping);
        To(t, ScaleTransform.ScaleYProperty, to, response, damping);
    }

    // knopf gibt beim drücken sofort nach, nicht erst beim loslassen
    public static void Press(FrameworkElement e)
    {
        var scale = new ScaleTransform(1, 1);
        e.RenderTransform = scale;
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        e.MouseLeftButtonDown += delegate { Scale(scale, 0.9, 0.15); };
        MouseButtonEventHandler up = delegate { Scale(scale, 1, 0.3, 0.6); };
        e.MouseLeftButtonUp += up;
        e.MouseLeave += delegate { if (scale.ScaleX < 1) Scale(scale, 1, 0.3); };
    }
}
