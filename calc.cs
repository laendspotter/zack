// rechner in der suche: + - * / ^ ( ), prozent ("20% von 80", "80+20%"), wurzel, pi und einheiten ("5 ft in m")
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

public static class Calc
{
    // einheit -> { gruppe, faktor zur basis }
    static readonly Dictionary<string, KeyValuePair<string, double>> Units = Build(
        "länge:mm=0.001,cm=0.01,m=1,km=1000,in=0.0254,zoll=0.0254,ft=0.3048,fuß=0.3048,yd=0.9144,mi=1609.344,meilen=1609.344,nm=1852",
        "gewicht:mg=0.000001,g=0.001,kg=1,t=1000,oz=0.028349523125,lb=0.45359237,lbs=0.45359237,pfund=0.5",
        "tempo:km/h=0.277777777777778,kmh=0.277777777777778,mph=0.44704,kt=0.514444444444444,knoten=0.514444444444444,m/s=1",
        "daten:b=1,kb=1024,mb=1048576,gb=1073741824,tb=1099511627776",
        "volumen:ml=0.001,l=1,gal=3.785411784",
        "zeit:s=1,sek=1,min=60,h=3600,std=3600,tage=86400,wochen=604800",
        "fläche:cm2=0.0001,m2=1,ha=10000,km2=1000000",
        "leistung:w=1,kw=1000,ps=735.49875",
        "temperatur:c=1,°c=1,f=1,°f=1,k=1");

    static Dictionary<string, KeyValuePair<string, double>> Build(params string[] groups)
    {
        var all = new Dictionary<string, KeyValuePair<string, double>>();
        foreach (var g in groups)
        {
            var parts = g.Split(':');
            foreach (var u in parts[1].Split(','))
            {
                var p = u.Split('=');
                all[p[0]] = new KeyValuePair<string, double>(parts[0], double.Parse(p[1], CultureInfo.InvariantCulture));
            }
        }
        return all;
    }

    // show = was in der zeile steht, copy = was enter kopiert. false = keine rechnung
    public static bool Try(string input, out string show, out string copy)
    {
        show = copy = null;
        if (input.Length > 200) return false;
        var q = input.Trim().ToLowerInvariant().Replace(',', '.');
        if (Dates(q, DateTime.Today, out show)) { copy = show; return true; }

        var conv = Regex.Match(q, @"^(.*?[\d)])\s*([^\d\s()+*^]+[23]?)\s+(?:in|to|nach|zu)\s+([^\d\s()+*^]+[23]?)$");
        if (conv.Success)
        {
            KeyValuePair<string, double> from, to;
            double value;
            if (!Units.TryGetValue(conv.Groups[2].Value, out from) || !Units.TryGetValue(conv.Groups[3].Value, out to) || from.Key != to.Key) return false;
            if (!Eval(conv.Groups[1].Value, out value)) return false;
            double r = from.Key == "temperatur"
                ? Temperature(value, conv.Groups[2].Value.TrimStart('°'), conv.Groups[3].Value.TrimStart('°'))
                : value * from.Value / to.Value;
            copy = Format(Math.Round(r, 6));
            show = copy + " " + conv.Groups[3].Value;
            return true;
        }

        // ohne rechenzeichen ist es wohl ein app-name oder eine zahl
        if (!Regex.IsMatch(q, @"[\d)i]\s*[+\-*/^%]|wurzel|sqrt|√")) return false;
        double result;
        if (!Eval(q, out result)) return false;
        show = copy = Format(result);
        return true;
    }

    // "tage bis 24.12", "days until 1.3.2027", "kw"
    public static bool Dates(string q, DateTime today, out string show)
    {
        show = null;
        if (q == "kw" || q == "kalenderwoche" || q == "week number")
        {
            var week = CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(today.AddDays(today.DayOfWeek >= DayOfWeek.Monday && today.DayOfWeek <= DayOfWeek.Wednesday ? 3 : 0), CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            show = "kw " + week;
            return true;
        }
        var until = Regex.Match(q, @"^(?:tage bis|wie lange bis|days until)\s+(\d{1,2})\.(\d{1,2})\.?(\d{4})?$");
        if (!until.Success) return false;
        int day = int.Parse(until.Groups[1].Value), month = int.Parse(until.Groups[2].Value);
        int year = until.Groups[3].Success ? int.Parse(until.Groups[3].Value) : today.Year;
        if (month < 1 || month > 12 || year < 1 || year > 9999 || day < 1) return false;
        // ohne jahr das nächste mal; 29.2. gibts nur in schaltjahren
        for (int tries = 0; tries < 9; tries++, year++)
        {
            if (day > DateTime.DaysInMonth(year, month)) { if (until.Groups[3].Success) return false; continue; }
            var target = new DateTime(year, month, day);
            if (target < today && !until.Groups[3].Success) continue;
            show = (int)(target - today).TotalDays + " " + Sprache.T((target - today).TotalDays == 1 ? "tag" : "tage");
            return true;
        }
        return false;
    }

    static double Temperature(double v, string from, string to)
    {
        double c = from == "f" ? (v - 32) * 5 / 9 : from == "k" ? v - 273.15 : v;
        return to == "f" ? c * 9 / 5 + 32 : to == "k" ? c + 273.15 : c;
    }

    static string Format(double r) { return r.ToString("0.##########", CultureInfo.CurrentCulture); }

    static bool Eval(string text, out double result)
    {
        var p = new Parser { s = Regex.Replace(text, @"\s+(von|of)\s+", "*").Replace(" ", "") };
        bool percent;
        result = p.Sum(out percent);
        return !p.failed && p.i == p.s.Length && !double.IsNaN(result) && !double.IsInfinity(result);
    }

    class Parser
    {
        public string s;
        public int i;
        public bool failed;

        bool Eat(string what)
        {
            if (string.CompareOrdinal(s, i, what, 0, what.Length) != 0) return false;
            i += what.Length;
            return true;
        }

        public double Sum(out bool percent)
        {
            double v = Product(out percent);
            while (!failed)
            {
                int sign = Eat("+") ? 1 : Eat("-") ? -1 : 0;
                if (sign == 0) break;
                bool right;
                double r = Product(out right);
                v += sign * (right ? v * r : r); // 80+20% = 96
                percent = false;
            }
            return v;
        }

        double Product(out bool percent)
        {
            double v = Unary(out percent);
            while (!failed)
            {
                bool times = Eat("*");
                if (!times && !Eat("/")) break;
                bool right;
                double r = Unary(out right);
                v = times ? v * r : v / r;
                percent = false;
            }
            return v;
        }

        double Unary(out bool percent)
        {
            if (Eat("-")) return -Unary(out percent);
            if (Eat("+")) return Unary(out percent);
            return Power(out percent);
        }

        double Power(out bool percent)
        {
            double v = Atom();
            percent = Eat("%");
            if (percent) v /= 100;
            if (!failed && Eat("^"))
            {
                bool inner;
                v = Math.Pow(v, Unary(out inner));
                percent = false;
            }
            return v;
        }

        double Atom()
        {
            if (Eat("wurzel") || Eat("sqrt") || Eat("√")) return Math.Sqrt(Atom());
            if (Eat("pi")) return Math.PI;
            if (Eat("("))
            {
                bool percent;
                double v = Sum(out percent);
                if (!Eat(")")) failed = true;
                return v;
            }
            int start = i;
            while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
            double n;
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n)) failed = true;
            return n;
        }
    }
}
