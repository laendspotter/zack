// wo ein widget beim ziehen einrastet. nur geometrie, keine fenster: test.ps1 prüft das mit
using System;
using System.Collections.Generic;
using System.Windows;

public static class Magnet
{
    public const double Rim = 12; // durchsichtiger rand um jede kachel, gehört mit zum fenster

    // hilfslinie: senkrecht bei x = At oder waagerecht bei y = At
    public class Line { public double At, From, To; }

    class Stop { public double Pos; public Line Guide; }

    static bool Near(double a1, double a2, double b1, double b2, double reach) { return a1 < b2 + reach && a2 > b1 - reach; }

    static Stop Best(List<Stop> all, double pos, double reach)
    {
        Stop best = null;
        foreach (var s in all)
            if (Math.Abs(s.Pos - pos) <= reach && (best == null || Math.Abs(s.Pos - pos) < Math.Abs(best.Pos - pos) - 0.01)) best = s;
        return best;
    }

    // eine achse: bündig mit dem nachbarn, direkt daneben, am rand oder mittig auf dem bildschirm
    static List<Stop> Stops(double size, double side1, double side2, double from, double to, double cross1, double cross2, List<double[]> others, double gap, double reach)
    {
        var all = new List<Stop>();
        foreach (var o in others) // o: anfang, ende, quer-anfang, quer-ende
        {
            double a = Math.Min(side1, o[2]) + Rim, b = Math.Max(side2, o[3]) - Rim;
            if (Near(side1, side2, o[2], o[3], reach))
            {
                all.Add(new Stop { Pos = o[1] + gap, Guide = new Line { At = o[1] + gap / 2, From = a, To = b } });
                all.Add(new Stop { Pos = o[0] - gap - size, Guide = new Line { At = o[0] - gap / 2, From = a, To = b } });
            }
            all.Add(new Stop { Pos = o[0], Guide = new Line { At = o[0] + Rim, From = a, To = b } });
            all.Add(new Stop { Pos = o[1] - size, Guide = new Line { At = o[1] - Rim, From = a, To = b } });
            all.Add(new Stop { Pos = (o[0] + o[1] - size) / 2, Guide = new Line { At = (o[0] + o[1]) / 2, From = a, To = b } });
        }
        all.Add(new Stop { Pos = from, Guide = new Line { At = from + Rim, From = cross1, To = cross2 } });
        all.Add(new Stop { Pos = to - size, Guide = new Line { At = to - Rim, From = cross1, To = cross2 } });
        all.Add(new Stop { Pos = (from + to - size) / 2, Guide = new Line { At = (from + to) / 2, From = cross1, To = cross2 } });
        return all;
    }

    public static Rect Pull(Rect me, List<Rect> others, Rect area, double gap, double reach, out Line upright, out Line flat)
    {
        var h = others.ConvertAll(o => new[] { o.Left, o.Right, o.Top, o.Bottom });
        var v = others.ConvertAll(o => new[] { o.Top, o.Bottom, o.Left, o.Right });
        var x = Best(Stops(me.Width, me.Top, me.Bottom, area.Left, area.Right, area.Top, area.Bottom, h, gap, reach), me.X, reach);
        var y = Best(Stops(me.Height, me.Left, me.Right, area.Top, area.Bottom, area.Left, area.Right, v, gap, reach), me.Y, reach);
        upright = x == null ? null : x.Guide;
        flat = y == null ? null : y.Guide;
        return new Rect(x == null ? me.X : x.Pos, y == null ? me.Y : y.Pos, me.Width, me.Height);
    }

    // festes raster, hängt an der rechten oberen ecke
    public static Rect Grid(Rect me, Rect area, double step)
    {
        double right = area.Right - Math.Round((area.Right - me.Right) / step) * step;
        double top = area.Top + Math.Round((me.Top - area.Top) / step) * step;
        return new Rect(right - me.Width, top, me.Width, me.Height);
    }

    static bool Hits(Rect a, Rect b, double gap)
    {
        return a.Left < b.Right + gap - 1 && a.Right > b.Left - gap + 1 && a.Top < b.Bottom + gap - 1 && a.Bottom > b.Top - gap + 1;
    }

    // liegt es auf einem anderen, rutscht es auf den nächsten freien platz
    public static Rect Free(Rect me, List<Rect> others, Rect area, double gap)
    {
        if (!others.Exists(o => Hits(me, o, gap))) return me;
        var xs = new List<double> { me.X, area.Left, area.Right - me.Width };
        var ys = new List<double> { me.Y, area.Top, area.Bottom - me.Height };
        foreach (var o in others)
        {
            xs.AddRange(new[] { o.Left, o.Right - me.Width, o.Right + gap, o.Left - gap - me.Width });
            ys.AddRange(new[] { o.Top, o.Bottom - me.Height, o.Bottom + gap, o.Top - gap - me.Height });
        }
        var best = me;
        double close = double.MaxValue;
        foreach (var x in xs)
            foreach (var y in ys)
            {
                var r = new Rect(x, y, me.Width, me.Height);
                double far = (x - me.X) * (x - me.X) + (y - me.Y) * (y - me.Y);
                if (far >= close || x < area.Left - 1 || y < area.Top - 1 || r.Right > area.Right + 1 || r.Bottom > area.Bottom + 1) continue;
                if (others.Exists(o => Hits(r, o, gap))) continue;
                best = r;
                close = far;
            }
        return best;
    }
}
