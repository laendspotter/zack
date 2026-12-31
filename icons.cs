// jedes icon als echte squircle: system-apps selbst gezeichnet, der rest aus dem windows-icon gebaut
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public static class Icons
{
    static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
    static readonly Geometry Shape = Squircle(128, 11);

    // superellipse: die ecken laufen weich aus, nicht wie ein normales abgerundetes rechteck
    static Geometry Squircle(double size, double inset)
    {
        var g = new StreamGeometry();
        double c = size / 2, r = size / 2 - inset;
        using (var ctx = g.Open())
        {
            for (int i = 0; i <= 240; i++)
            {
                double t = i * Math.PI * 2 / 240, cos = Math.Cos(t), sin = Math.Sin(t);
                var p = new Point(c + r * Math.Sign(cos) * Math.Pow(Math.Abs(cos), 0.4), c + r * Math.Sign(sin) * Math.Pow(Math.Abs(sin), 0.4));
                if (i == 0) ctx.BeginFigure(p, true, true);
                else ctx.LineTo(p, true, false);
            }
        }
        g.Freeze();
        return g;
    }

    static Color Hex(int rgb) { return Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); }
    static SolidColorBrush Solid(int rgb) { return new SolidColorBrush(Hex(rgb)); }
    static Brush Fade(int top, int bottom) { return new LinearGradientBrush(Hex(top), Hex(bottom), 90); }

    // schatten + hintergrund + inhalt + lichtkante
    static ImageSource Tile(Brush back, Action<DrawingContext> content)
    {
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var dc = v.RenderOpen())
        {
            for (int i = 4; i >= 1; i--)
            {
                dc.PushTransform(new TranslateTransform(0, i * 1.3));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(14, 0, 0, 0)), null, Shape);
                dc.Pop();
            }
            dc.PushClip(Shape);
            dc.DrawRectangle(back, null, new Rect(0, 0, 128, 128));
            content(dc);
            dc.Pop();
            var light = new LinearGradientBrush(Color.FromArgb(130, 255, 255, 255), Color.FromArgb(15, 255, 255, 255), 90);
            dc.DrawGeometry(null, new Pen(light, 1.2), Shape);
        }
        var bmp = new RenderTargetBitmap(128, 128, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(v);
        bmp.Freeze();
        return bmp;
    }

    static void Glyph(DrawingContext dc, string glyph, double size, Brush color)
    {
        var t = new FormattedText(glyph, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, color, 1.0);
        dc.DrawText(t, new Point(64 - t.Width / 2, 64 - t.Height / 2));
    }

    static void Path(DrawingContext dc, Brush fill, Pen pen, string data) { dc.DrawGeometry(fill, pen, Geometry.Parse(data)); }

    static Pen Round(Brush b, double width) { return new Pen(b, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; }

    static void Folder(DrawingContext dc, int back, int front)
    {
        Path(dc, Solid(back), null, "M26,40 Q26,34 32,34 L50,34 Q54,34 57,37 L62,42 L96,42 Q102,42 102,48 L102,90 L26,90 Z");
        dc.DrawRoundedRectangle(Solid(front), null, new Rect(26, 50, 76, 45), 7, 7);
    }

    // eigene zeichnungen für die windows-bordmittel, die sehen sonst am meisten nach windows aus
    static ImageSource Drawn(string key)
    {
        switch (key)
        {
            case "explorer": return Tile(Fade(0x6FD0FF, 0x1673E6), dc => Folder(dc, 0xCDEBFF, 0xFFFFFF));
            case "downloads": return Tile(Fade(0x6FD0FF, 0x1673E6), dc =>
                {
                    Folder(dc, 0xCDEBFF, 0xFFFFFF);
                    Path(dc, null, Round(Solid(0x1673E6), 6), "M64,58 L64,82 M53,72 L64,83 L75,72");
                });
            case "settings": return Tile(Fade(0xC9CCD3, 0x6E727C), dc => Glyph(dc, "\uE713", 82, Solid(0x2B2D33)));
            case "terminal": return Tile(Fade(0x45474F, 0x111216), dc => Path(dc, null, Round(Brushes.White, 7), "M32,46 L52,62 L32,78 M62,82 L94,82"));
            case "calculator": return Tile(Fade(0x3A3B40, 0x141416), dc =>
                {
                    dc.DrawRoundedRectangle(Solid(0x8E8F96), null, new Rect(28, 26, 72, 20), 6, 6);
                    for (int y = 0; y < 3; y++)
                        for (int x = 0; x < 3; x++)
                            dc.DrawEllipse(Solid(x == 2 ? 0xFF9F0A : 0xD8D9DE), null, new Point(39 + x * 25, 62 + y * 20), 8, 8);
                });
            case "notes": return Tile(Solid(0xFFFFFF), dc =>
                {
                    dc.DrawRectangle(Fade(0xFFE05C, 0xFFC400), null, new Rect(0, 0, 128, 42));
                    for (int y = 58; y <= 98; y += 13) dc.DrawLine(Round(Solid(0xC9C9CF), 3), new Point(28, y), new Point(100, y));
                });
            case "store": return Tile(Fade(0x3FD0FF, 0x0A5BEA), dc => Glyph(dc, "\uE719", 72, Brushes.White));
            case "camera": return Tile(Fade(0xE4E6EA, 0x9A9DA6), dc => Glyph(dc, "\uE722", 74, Solid(0x24252A)));
            case "clock": return Tile(Solid(0x111216), dc =>
                {
                    dc.DrawEllipse(Brushes.White, null, new Point(64, 64), 46, 46);
                    dc.DrawLine(Round(Solid(0x111216), 5), new Point(64, 64), new Point(64, 36));
                    dc.DrawLine(Round(Solid(0x111216), 5), new Point(64, 64), new Point(84, 74));
                    dc.DrawEllipse(Solid(0xFF9F0A), null, new Point(64, 64), 4, 4);
                });
            case "weather": return Tile(Fade(0x2F7FE8, 0x86C8FF), dc =>
                {
                    dc.DrawEllipse(Solid(0xFFD60A), null, new Point(52, 52), 22, 22);
                    Path(dc, Brushes.White, null, "M46,94 C28,94 28,70 46,70 C50,52 82,52 84,72 C104,70 104,94 86,94 Z");
                });
            case "trash": return Tile(Fade(0xF4F5F8, 0xB9BCC6), dc =>
                {
                    var p = Round(Solid(0x5E616B), 5);
                    Path(dc, null, p, "M36,44 L92,44 M54,44 L56,34 L72,34 L74,44 M43,44 L48,96 L80,96 L85,44 M57,56 L58,84 M71,56 L70,84");
                });
            case "launchpad": return Tile(Fade(0xE9EAEF, 0xB5B8C3), dc =>
                {
                    int[] colors = { 0xFF453A, 0xFF9F0A, 0xFFD60A, 0x30D158, 0x64D2FF, 0x0A84FF, 0x5E5CE6, 0xBF5AF2, 0x8E8E93 };
                    for (int i = 0; i < 9; i++) dc.DrawRoundedRectangle(Solid(colors[i]), null, new Rect(28 + i % 3 * 26, 28 + i / 3 * 26, 20, 20), 6, 6);
                });
            case "search": return Tile(Fade(0x3FA2FF, 0x0660D8), dc =>
                {
                    dc.DrawEllipse(null, Round(Brushes.White, 8), new Point(57, 57), 23, 23);
                    dc.DrawLine(Round(Brushes.White, 10), new Point(75, 75), new Point(94, 94));
                });
        }
        return null;
    }

    static string SystemKey(string name, string id)
    {
        if (Regex.IsMatch(id, @"(^|\\)explorer\.exe$|^Microsoft\.Windows\.Explorer$", RegexOptions.IgnoreCase)) return "explorer";
        switch (name.ToLowerInvariant())
        {
            case "explorer": return "explorer";
            case "einstellungen": case "systemsteuerung": return "settings";
            case "terminal": case "eingabeaufforderung": case "windows powershell": return "terminal";
            case "rechner": return "calculator";
            case "editor": return id.StartsWith("Microsoft.WindowsNotepad") ? "notes" : null;
            case "microsoft store": return "store";
            case "kamera": return "camera";
            case "uhr": return "clock";
            case "wetter": return "weather";
        }
        return null;
    }

    public static void Forget() { cache.Clear(); }

    public static ImageSource Named(string key)
    {
        ImageSource img;
        if (!cache.TryGetValue("zack:" + key, out img)) cache["zack:" + key] = img = Drawn(key);
        return img;
    }

    public static ImageSource For(string name, string id, Func<ImageSource> load)
    {
        ImageSource img;
        if (cache.TryGetValue(id, out img)) return img;
        var key = SystemKey(name, id);
        if (key != null) img = Named(key);
        else
        {
            var raw = load();
            img = raw == null ? Tile(Fade(0xB9BCC6, 0x767985), dc => Glyph(dc, "\uE737", 60, Brushes.White)) : Wrap(raw);
        }
        cache[id] = img;
        return img;
    }

    // windows-icon in eine squircle bauen: volle quadratische icons füllen sie ganz, freie formen kriegen einen passenden grund
    static ImageSource Wrap(ImageSource raw)
    {
        var src = new FormatConvertedBitmap((BitmapSource)raw, PixelFormats.Bgra32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        Func<int, int, int> alpha = (x, y) => px[(y * w + x) * 4 + 3];

        // kleine icons bekommen von windows einen dünnen rahmen: erkennen und abschneiden
        int cut = 0, outer = 0, inner = 0;
        for (int i = 0; i < w; i++) { if (alpha(i, 0) > 40 || alpha(i, 1) > 40) outer++; if (alpha(i, Math.Min(5, h - 1)) > 40) inner++; }
        if (outer > w * 0.9 && inner < w * 0.3) cut = 4;

        int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = cut; y < h - cut; y++)
            for (int x = cut; x < w - cut; x++)
                if (alpha(x, y) > 40) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
        if (x1 < 0) return raw;
        var box = new Int32Rect(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
        var crop = new CroppedBitmap(src, box);

        int solid = 0;
        double light = 0, count = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                if (alpha(x, y) <= 200) continue;
                solid++;
                int i = (y * w + x) * 4;
                light += 0.11 * px[i] + 0.59 * px[i + 1] + 0.3 * px[i + 2];
                count++;
            }
        bool full = solid > box.Width * box.Height * 0.86 && box.Width > w * 0.5 && Math.Abs(box.Width - box.Height) < box.Width * 0.1;
        if (full) return Tile(Brushes.White, dc => dc.DrawImage(crop, new Rect(10, 10, 108, 108)));

        // helles logo auf dunklem grund, sonst auf weiß
        bool pale = count > 0 && light / count > 205;
        double scale = 76.0 / Math.Max(box.Width, box.Height);
        var at = new Rect(64 - box.Width * scale / 2, 64 - box.Height * scale / 2, box.Width * scale, box.Height * scale);
        return Tile(pale ? Fade(0x3C3D44, 0x17181C) : Fade(0xFFFFFF, 0xE4E6EC), dc => dc.DrawImage(crop, at));
    }
}
