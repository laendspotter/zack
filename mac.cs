// mac-bausteine: dropdown-menüs, kontrollzentrum, launchpad, lautstärke
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using D = System.Drawing;
using WF = System.Windows.Forms;

// lautstärke und stummschalten (core audio)
public static class Audio
{
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator
    {
        int EnumAudioEndpoints();
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        int Register(); int Unregister(); int ChannelCount(); int SetDb();
        [PreserveSig] int SetScalar(float level, IntPtr ctx);
        int GetDb();
        [PreserveSig] int GetScalar(out float level);
        int SetChannelDb(); int SetChannelScalar(); int GetChannelDb(); int GetChannelScalar();
        [PreserveSig] int SetMute(bool mute, IntPtr ctx);
        [PreserveSig] int GetMute(out bool mute);
    }

    // flow: 0 = lautsprecher, 1 = mikro
    static IVolume Get(int flow)
    {
        var e = (IEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
        IDevice d;
        if (e.GetDefaultAudioEndpoint(flow, flow == 1 ? 2 : 1, out d) != 0) return null;
        var iid = typeof(IVolume).GUID;
        object o;
        return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 ? (IVolume)o : null;
    }

    public static float Volume
    {
        get { try { float v = 0; var x = Get(0); if (x != null) x.GetScalar(out v); return v; } catch { return 0; } }
        set { try { var x = Get(0); if (x != null) x.SetScalar(Math.Max(0, Math.Min(1, value)), IntPtr.Zero); } catch { } }
    }

    static bool mutedByUs;

    public static bool MicMuted
    {
        get { try { bool m = false; var x = Get(1); if (x != null) x.GetMute(out m); return m; } catch { return false; } }
        set { try { var x = Get(1); if (x != null) { x.SetMute(value, IntPtr.Zero); mutedByUs = value; } } catch { } }
    }

    // nach dem anruf / beim beenden: nur zurücknehmen, was wir selber stumm gemacht haben
    public static void UnmuteIfOurs() { if (mutedByUs) MicMuted = false; }
}

public static class Mac
{
    // Inter liegt neben der exe (fonts/), wird nicht in windows installiert. fehlt sie, gehts mit segoe weiter
    static readonly string FontDir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts");
    public const string Standard = "Inter (standard)";

    // selbst gewählte schrift, sonst die mitgelieferte
    public static FontFamily Ui
    {
        get
        {
            var name = Config.Get("schrift", Standard);
            return name == Standard ? Default : new FontFamily(name + ", Segoe UI");
        }
    }

    public static readonly FontFamily Default = System.IO.File.Exists(System.IO.Path.Combine(FontDir, "Inter-Regular.ttf"))
        ? new FontFamily(new Uri(FontDir + "\\"), "./#Inter, Segoe UI")
        : new FontFamily("Segoe UI Variable Text, Segoe UI");

    // dasselbe für die menüs (winforms)
    static readonly D.Text.PrivateFontCollection fonts = new D.Text.PrivateFontCollection();
    static D.Font menuFont;
    public static void ForgetFont() { menuFont = null; }
    static D.Font MenuFont
    {
        get
        {
            if (menuFont != null) return menuFont;
            var own = Config.Get("schrift", Standard);
            // gibts die schrift für die menüs nicht, nimmt windows von selbst eine andere
            if (own != Standard) return menuFont = new D.Font(own, 9.5f);
            var file = System.IO.Path.Combine(FontDir, "Inter-Regular.ttf");
            if (System.IO.File.Exists(file)) fonts.AddFontFile(file);
            return menuFont = fonts.Families.Length > 0 ? new D.Font(fonts.Families[0], 9.5f) : new D.Font("Segoe UI", 10f);
        }
    }

    public static TextBlock Glyph(string g, double size, Brush color)
    {
        return new TextBlock
        {
            Text = g, FontSize = size, Foreground = color, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
    }

    // lichtkante: oben links hell, mitte fast weg, unten rechts wieder ein schimmer
    public static Brush Rim()
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(210, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(50, 255, 255, 255), 0.3));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(25, 255, 255, 255), 0.7));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(120, 255, 255, 255), 1));
        return g;
    }

    // glanz auf der oberen hälfte
    public static Brush Gloss(byte strength)
    {
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        g.GradientStops.Add(new GradientStop(Color.FromArgb(strength, 255, 255, 255), 0));
        g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.55));
        g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(strength / 3), 255, 255, 255), 1));
        return g;
    }

    public static void Open(string what, string args = "")
    {
        try { Process.Start(what, args); } catch { }
    }

    // ---------- dropdown-menüs ----------

    // runde ecken, blaue auswahl, keine icon-spalte
    class Look : WF.ToolStripProfessionalRenderer
    {
        readonly bool light = Skin.Light();
        D.Color Back { get { return light ? D.Color.FromArgb(242, 242, 244) : D.Color.FromArgb(40, 40, 44); } }

        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e) { e.Graphics.Clear(Back); }
        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e) { }
        protected override void OnRenderImageMargin(WF.ToolStripRenderEventArgs e) { }
        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e)
        {
            using (var p = new D.Pen(D.Color.FromArgb(70, 128, 128, 128))) e.Graphics.DrawLine(p, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2);
        }
        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            var r = new D.Rectangle(5, 0, e.Item.Width - 10, e.Item.Height);
            using (var path = new D.Drawing2D.GraphicsPath())
            using (var blue = new D.SolidBrush(D.Color.FromArgb(Config.Accent.Color.R, Config.Accent.Color.G, Config.Accent.Color.B)))
            {
                path.AddArc(r.X, r.Y, 10, 10, 180, 90);
                path.AddArc(r.Right - 10, r.Y, 10, 10, 270, 90);
                path.AddArc(r.Right - 10, r.Bottom - 10, 10, 10, 0, 90);
                path.AddArc(r.X, r.Bottom - 10, 10, 10, 90, 90);
                e.Graphics.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.FillPath(blue, path);
            }
        }
        protected override void OnRenderItemCheck(WF.ToolStripItemImageRenderEventArgs e)
        {
            var color = e.Item.Selected || !light ? D.Color.White : D.Color.Black;
            using (var p = new D.Pen(color, 1.8f) { StartCap = D.Drawing2D.LineCap.Round, EndCap = D.Drawing2D.LineCap.Round })
            {
                int y = e.Item.Height / 2;
                e.Graphics.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
                e.Graphics.DrawLines(p, new[] { new D.Point(12, y), new D.Point(15, y + 3), new D.Point(21, y - 4) });
            }
        }
        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            var color = !e.Item.Enabled ? D.Color.Gray : e.Item.Selected || !light ? D.Color.White : D.Color.Black;
            e.Graphics.TextRenderingHint = D.Text.TextRenderingHint.AntiAliasGridFit;
            using (var brush = new D.SolidBrush(color))
            using (var format = new D.StringFormat { LineAlignment = D.StringAlignment.Center, FormatFlags = D.StringFormatFlags.NoWrap })
                e.Graphics.DrawString(e.Text, e.TextFont, brush, new D.RectangleF(e.TextRectangle.X, 0, e.Item.Width - e.TextRectangle.X, e.Item.Height), format);
        }
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

    static WF.ContextMenuStrip open;
    public static bool MenuOpen { get { return open != null && open.Visible; } }

    public static void Style(WF.ContextMenuStrip m)
    {
        m.Renderer = new Look();
        m.ShowImageMargin = false;
        m.ShowCheckMargin = true;
        m.Font = MenuFont;
        m.Padding = new WF.Padding(0, 6, 0, 6);
        m.Opacity = 0.94;
        foreach (WF.ToolStripItem item in m.Items)
        {
            item.Padding = new WF.Padding(4, 2, 4, 2);
            var parent = item as WF.ToolStripMenuItem;
            if (parent == null || !parent.HasDropDownItems) continue;
            var sub = (WF.ToolStripDropDownMenu)parent.DropDown;
            sub.Renderer = m.Renderer;
            sub.ShowImageMargin = false;
            sub.ShowCheckMargin = true;
            sub.Font = m.Font;
            foreach (WF.ToolStripItem child in sub.Items) child.Padding = new WF.Padding(4, 2, 4, 2);
        }
        m.Opened -= Round;
        m.Opened += Round;
    }

    static void Round(object sender, EventArgs e)
    {
        int round = 2;
        DwmSetWindowAttribute(((WF.ContextMenuStrip)sender).Handle, 33, ref round, 4);
    }

    // einträge: (text, aktion); null = trennlinie, aktion null = ausgegraut
    public static WF.ContextMenuStrip Menu(D.Point at, params Tuple<string, Action>[] items)
    {
        if (open != null) { open.Close(); open.Dispose(); }
        var m = new WF.ContextMenuStrip();
        foreach (var item in items)
        {
            if (item == null) { m.Items.Add(new WF.ToolStripSeparator()); continue; }
            var action = item.Item2;
            var entry = new WF.ToolStripMenuItem(Sprache.T(item.Item1)) { Enabled = action != null };
            if (action != null) entry.Click += delegate { action(); };
            m.Items.Add(entry);
        }
        open = m;
        Style(m);
        m.ShowCheckMargin = false;
        m.Show(at);
        Native.SetForegroundWindow(m.Handle); // damit klick daneben das menü schließt
        return m;
    }

    public static Tuple<string, Action> Entry(string text, Action action) { return Tuple.Create(text, action); }

    public static bool Sure(string question)
    {
        return MessageBox.Show(question, "zack", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel, MessageBoxOptions.DefaultDesktopOnly) == MessageBoxResult.OK;
    }
}

// ---------- kontrollzentrum ----------

public class ControlCenter : Window
{
    Border micDisc;
    TextBlock micGlyph;
    readonly TextBlock percent = new TextBlock { HorizontalAlignment = HorizontalAlignment.Right, FontSize = 12.5, FontWeight = FontWeights.SemiBold };
    readonly Grid sound = new Grid { Width = Slider, Height = 26, Background = Brushes.Transparent, Focusable = true, Cursor = Cursors.Hand };
    readonly Ellipse knob = new Ellipse { Width = 22, Height = 22, Fill = Brushes.White, HorizontalAlignment = HorizontalAlignment.Left };
    readonly Rectangle level = new Rectangle { Height = 8, RadiusX = 4, RadiusY = 4, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
    const double W = 336, Slider = 268, Bar = 124, Tall = 438;
    // pro glasstück zwei ausschnitte vom bild dahinter: fläche und vergrößerter rand
    readonly List<Tuple<FrameworkElement, ImageBrush, ImageBrush>> pieces = new List<Tuple<FrameworkElement, ImageBrush, ImageBrush>>();
    ImageSource blurred;
    readonly Brush fg, tile;

    readonly Island island;
    readonly TextBlock song = new TextBlock(), by = new TextBlock();
    readonly ImageBrush songArt = new ImageBrush { Stretch = Stretch.UniformToFill };
    readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
    TextBlock play;
    readonly Brush dimText = new SolidColorBrush(Color.FromArgb(175, 255, 255, 255));
    readonly Rectangle played = new Rectangle { Height = 4, RadiusX = 2, RadiusY = 2, HorizontalAlignment = HorizontalAlignment.Left };

    public ControlCenter(Island island)
    {
        this.island = island;
        Title = Sprache.T("zack kontrollzentrum");
        Guard.Keep(this);
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        Width = W;
        Height = Tall;
        FontFamily = Mac.Ui;
        bool light = Skin.Light();
        fg = light ? Brushes.Black : Brushes.White;
        if (light) dimText = new SolidColorBrush(Color.FromArgb(180,0,0,0));
        tile = new SolidColorBrush(light ? Color.FromArgb(150, 255, 255, 255) : Color.FromArgb(60, 255, 255, 255));

        // ebenen wie beim mac: jedes modul schwebt für sich, knöpfe und regler liegen nochmal darüber
        var all = new StackPanel { Margin = new Thickness(12) };

        var top = new Grid { Height = 160 };
        var net = new StackPanel { Width = 152, HorizontalAlignment = HorizontalAlignment.Left };
        net.Children.Add(Pill("\uE701", Sprache.En ? "Wi-Fi" : "WLAN", false, "ms-settings:network-wifi"));
        net.Children.Add(Pill("\uE702", "Bluetooth", true, "ms-settings:bluetooth"));
        top.Children.Add(net);

        var player = new StackPanel { Margin = new Thickness(14, 12, 14, 8) };
        player.Children.Add(Raised(new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(Color.FromRgb(70, 72, 84)), Child = new Border { CornerRadius = new CornerRadius(10), Background = songArt }, HorizontalAlignment = HorizontalAlignment.Left }));
        song.Foreground = fg;
        song.FontSize = 13;
        song.FontWeight = FontWeights.SemiBold;
        song.Margin = new Thickness(0, 7, 0, 0);
        by.Foreground = dimText;
        by.FontSize = 11;
        song.TextTrimming = by.TextTrimming = TextTrimming.CharacterEllipsis;
        player.Children.Add(song);
        player.Children.Add(by);

        var seek = new Grid { Width = Bar, Height = 14, Background = Brushes.Transparent };
        seek.Children.Add(new Rectangle { Height = 4, RadiusX = 2, RadiusY = 2, Fill = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)) });
        played.Fill = Brushes.White;
        seek.Children.Add(played);
        seek.MouseLeftButtonUp += (o, e) =>
        {
            if (!island.NowCanSeek || island.NowLength <= 0) return;
            double part = Math.Max(0, Math.Min(1, e.GetPosition(seek).X / Bar));
            played.Width = part * Bar;
            island.SeekTo(part * island.NowLength);
        };
        player.Children.Add(seek);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var b in new[] { new[] { "\uF8AC", "prev" }, new[] { "\uF5B0", "toggle" }, new[] { "\uF8AD", "next" } })
        {
            var what = b[1];
            var glyph = Mac.Glyph(b[0], what == "toggle" ? 20 : 15, fg);
            var button = Press(new Border { Width = 40, Height = 30, Background = Brushes.Transparent, Child = glyph }, () => island.Command(what));
            if (what == "toggle") play = glyph;
            buttons.Children.Add(button);
        }
        player.Children.Add(buttons);
        var box = Piece(30, 6, player);
        box.Width = 152;
        box.HorizontalAlignment = HorizontalAlignment.Right;
        top.Children.Add(box);
        all.Children.Add(top);

        var round = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(-4, 6, -4, 6) };
        micGlyph = Mac.Glyph("\uE720", 19, fg);
        micDisc = new Border { CornerRadius = new CornerRadius(30), Child = micGlyph };
        round.Children.Add(Round(micDisc, "Mikro an/aus", () => { Audio.MicMuted = !Audio.MicMuted; Mic(); }));
        round.Children.Add(Round(Mac.Glyph("\uE706", 19, fg), "Bildschirm", () => Mac.Open("ms-settings:display")));
        round.Children.Add(Round(Mac.Glyph("\uE708", 19, fg), "Nicht stören", () => Mac.Open("ms-settings:quiethours")));
        round.Children.Add(Round(Mac.Glyph("\uE722", 19, fg), "Bildschirmfoto", () => { Leave(); Mac.Open("ms-screenclip:"); }));
        all.Children.Add(round);
        var extra = new Grid { Height = 64, Margin = new Thickness(0,5,0,7) };
        var mix = Round(Mac.Glyph("\uE9E9",19,fg), "Mixer", () => Mac.Open("ms-settings:apps-volume"));
        mix.HorizontalAlignment = HorizontalAlignment.Left;
        mix.Margin = new Thickness(4,0,0,0);
        extra.Children.Add(mix);
        var project = Round(Mac.Glyph("\uEBC6",19,fg), "Projizieren", () => Mac.Open("DisplaySwitch.exe"));
        project.HorizontalAlignment = HorizontalAlignment.Left;
        project.Margin = new Thickness(84,0,0,0);
        extra.Children.Add(project);
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var moon = Raised(new Border { CornerRadius = new CornerRadius(18), Width = 36, Height = 36, Child = Mac.Glyph("\uE708",17,Brushes.White) });
        var state = new TextBlock { Foreground = fg, FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10,0,0,0), VerticalAlignment = VerticalAlignment.Center };
        line.Children.Add(moon);
        line.Children.Add(state);
        Action updateFocus = () => {
            moon.Background = Fokus.On ? (Brush)Config.Accent : tile;
            state.Text = Sprache.T("Fokus") + "  " + Sprache.T(Fokus.On ? "an" : "aus");
        };
        updateFocus();
        radios.Add(updateFocus);
        var focus = Piece(32,6,line);
        focus.Width = 152;
        focus.HorizontalAlignment = HorizontalAlignment.Right;
        extra.Children.Add(Press(focus, () => { Fokus.Toggle(); updateFocus(); }));
        all.Children.Add(extra);

        // ton: dicker balken mit griff, der eine ebene höher liegt
        percent.Foreground = fg;
        sound.ToolTip = Sprache.En ? "Volume · scroll or use arrow keys" : "Lautstärke · Mausrad oder Pfeiltasten";
        System.Windows.Automation.AutomationProperties.SetName(sound, Sprache.T("Ton"));
        sound.Children.Add(new Rectangle { Height = 8, RadiusX = 4, RadiusY = 4, Fill = new SolidColorBrush(Color.FromArgb(65, 255, 255, 255)) });
        level.Fill = Brushes.White;
        sound.Children.Add(level);
        knob.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 8, ShadowDepth = 2, Direction = 270, Opacity = 0.45 };
        sound.Children.Add(knob);
        MouseEventHandler drag = (o, e) =>
        {
            if (!sound.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
            Audio.Volume = (float)Math.Max(0, Math.Min(1, (e.GetPosition(sound).X - 13) / (Slider - 26)));
            Level();
        };
        sound.MouseMove += drag;
        sound.MouseLeftButtonDown += (o, e) => { sound.Focus(); sound.CaptureMouse(); drag(o, e); };
        sound.MouseWheel += (o, e) =>
        {
            AdjustVolume(e.Delta / 120.0 * 0.02);
            e.Handled = true;
        };
        sound.KeyDown += (o, e) =>
        {
            if (e.Key == Key.Right || e.Key == Key.Up) AdjustVolume(0.02);
            else if (e.Key == Key.Left || e.Key == Key.Down) AdjustVolume(-0.02);
            else return;
            e.Handled = true;
        };
        sound.MouseLeftButtonUp += delegate { sound.ReleaseMouseCapture(); };
        all.Children.Add(Card("Ton", sound));

        refresh.Tick += delegate
        {
            if (!IsVisible) { refresh.Stop(); return; }
            Song();
            if (!sound.IsMouseCaptured) Level();
            Mic();
            updateFocus();
        };

        var layers = new Grid { Background = Brushes.Transparent };
        layers.Children.Add(all);
        Content = layers;
        layers.RenderTransform = scale;
        layers.RenderTransformOrigin = new Point(0.85, 0);
        Deactivated += delegate { Leave(); };
        KeyDown += (o, e) => { if (e.Key == Key.Escape) Leave(); };
    }

    static T Raised<T>(T e) where T : UIElement
    {
        e.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 3, Direction = 270, Opacity = 0.35 };
        return e;
    }

    // drückt sich beim klicken ein und federt zurück
    static T Press<T>(T e, Action click) where T : FrameworkElement
    {
        var t = new ScaleTransform(1, 1);
        e.RenderTransform = t;
        e.RenderTransformOrigin = new Point(0.5, 0.5);
        e.Cursor = Cursors.Hand;
        e.MouseLeftButtonDown += delegate { Feder.Scale(t, 0.92, 0.18); };
        e.MouseLeave += delegate { Feder.Scale(t, 1, 0.3, 0.6); };
        e.MouseLeftButtonUp += delegate { Feder.Scale(t, 1, 0.3, 0.6); click(); };
        return e;
    }

    readonly List<Action> radios = new List<Action>(); // zustand neu lesen beim öffnen

    // kreis schaltet, der rest der pille öffnet die einstellungen (netze, geräte)
    FrameworkElement Pill(string glyph, string name, bool bluetooth, string settings)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var icon = Mac.Glyph(glyph, 16, Brushes.White);
        var disc = Raised(new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Child = icon, Cursor = Cursors.Hand });
        row.Children.Add(disc);
        var texts = new StackPanel { Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(new TextBlock { Text = name, Foreground = fg, FontSize = 13, FontWeight = FontWeights.SemiBold });
        var sub = new TextBlock { Foreground = dimText, FontSize = 11, Visibility = Visibility.Collapsed };
        texts.Children.Add(sub);
        row.Children.Add(texts);
        var off = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255));
        disc.Background = off;
        Action read = async () =>
        {
            var on = await Funk.On(bluetooth);
            disc.Background = on == true ? (Brush)Config.Accent : off;
            sub.Text = on == null ? "" : Sprache.T(on == true ? "an" : "aus");
            sub.Visibility = on == null ? Visibility.Collapsed : Visibility.Visible;
        };
        radios.Add(read);
        disc.MouseLeftButtonDown += (o, e) => e.Handled = true;
        disc.MouseLeftButtonUp += async (o, e) =>
        {
            e.Handled = true;
            if (!await Funk.Flip(bluetooth)) Mac.Open(settings);
            await System.Threading.Tasks.Task.Delay(400);
            read();
        };
        var piece = Piece(37, 6, row);
        piece.Height = 74;
        piece.Margin = new Thickness(0, 0, 0, 12);
        piece.Background = Brushes.Transparent;
        return Press(piece, () => Mac.Open(settings));
    }

    FrameworkElement Round(UIElement content, string tip, Action click)
    {
        var piece = Piece(32, 6, content);
        piece.Width = piece.Height = 64;
        piece.ToolTip = Sprache.T(tip);
        return Press(piece, click);
    }

    Grid Piece(double radius, double depth, UIElement content)
    {
        ImageBrush back = new ImageBrush(), rim = new ImageBrush();
        back.ViewboxUnits = rim.ViewboxUnits = BrushMappingMode.RelativeToBoundingBox;
        var piece = Glas.Piece(radius, depth, back, rim, fg == Brushes.Black ? Color.FromArgb(155,245,248,255) : Color.FromArgb(135, 22, 24, 32), content);
        pieces.Add(Tuple.Create((FrameworkElement)piece, back, rim));
        return piece;
    }

    void Refract()
    {
        var root = (FrameworkElement)Content;
        root.Measure(new Size(W, Tall));
        root.Arrange(new Rect(0, 0, W, Tall));
        root.UpdateLayout();
        foreach (var p in pieces)
        {
            var at = p.Item1.TranslatePoint(new Point(0, 0), root);
            var box = new Rect(at.X / W, at.Y / Tall, p.Item1.ActualWidth / W, p.Item1.ActualHeight / Tall);
            p.Item2.ImageSource = p.Item3.ImageSource = blurred;
            p.Item2.Viewbox = box;
            box.Inflate(-box.Width * 0.09, -box.Height * 0.16);
            p.Item3.Viewbox = box;
        }
    }

    Border Card(string name, UIElement content)
    {
        var s = new StackPanel();
        var heading = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        heading.Children.Add(new TextBlock { Text = Sprache.T(name), Foreground = fg, FontSize = 12.5, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(percent);
        s.Children.Add(heading);
        s.Children.Add(content);
        s.Margin = new Thickness(22, 11, 22, 10);
        return new Border { Child = Piece(28, 6, s) };
    }

    void Song()
    {
        var title = island.NowTitle;
        song.Text = title ?? Sprache.T("gerade läuft nix");
        by.Text = title == null ? "" : island.NowArtist;
        songArt.ImageSource = title == null ? null : island.NowCover;
        play.Text = title != null && island.NowPlaying ? "\uF8AE" : "\uF5B0";
        double dur = title == null ? 0 : island.NowLength, pos = island.NowPos;
        played.Width = dur > 0 ? Bar * Math.Max(0, Math.Min(1, pos / dur)) : 0;
    }

    void Mic()
    {
        bool off = Audio.MicMuted;
        micDisc.Background = off ? Brushes.White : Brushes.Transparent;
        micGlyph.Foreground = off ? Brushes.Black : fg;
        micGlyph.Text = off ? "\uEC54" : "\uE720";
    }
    void AdjustVolume(double delta)
    {
        Audio.Volume = (float)Math.Max(0, Math.Min(1, Audio.Volume + delta));
        Level();
    }

    void Level()
    {
        double volume = Audio.Volume;
        percent.Text = Math.Round(volume * 100) + "%";
        double x = volume * (Slider - 26);
        knob.Margin = new Thickness(x + 2, 0, 0, 0);
        level.Width = x + 13;
    }

    public void Toggle()
    {
        if (IsVisible && !leaving) { Leave(); return; }
        leaving = false;
        Feder.Set(this, OpacityProperty, 1); // vom ausblenden hängt sonst noch 0 drauf
        Mic();
        Level();
        foreach (var read in radios) read();
        var mouse = WF.Screen.FromPoint(WF.Cursor.Position).Bounds;
        Left = mouse.Right / Skin.Scale() - W - 8;
        Top = mouse.Top / Skin.Scale() + Skin.BarH + 6;
        double s = Skin.Scale();
        try { blurred = Soft(Zack.Grab((int)(Left * s), (int)(Top * s), (int)(W * s), (int)(Tall * s))); }
        catch { blurred = null; }
        Refract();
        Song();
        refresh.Start();
        Show();
        Activate();
        Feder.Set(scale, ScaleTransform.ScaleXProperty, 0.86);
        Feder.Set(scale, ScaleTransform.ScaleYProperty, 0.86);
        Feder.Scale(scale, 1, 0.36, 0.74);
        Feder.FadeIn(this, 0.2);
        for (int i = 0; i < pieces.Count; i++)
        {
            var fall = new TranslateTransform();
            var piece = pieces[i].Item1;
            if (piece.Cursor == Cursors.Hand) continue; // knöpfe haben ihre eigene feder
            Feder.Set(fall, TranslateTransform.YProperty, -8 - i * 1.4);
            piece.RenderTransform = fall;
            Feder.To(fall, TranslateTransform.YProperty, 0, 0.26 + i * 0.012, 0.88);
        }
    }

    // leicht weich, aber man soll noch sehen was dahinter ist
    static ImageSource Soft(ImageSource src)
    {
        var img = new Image { Source = src, Stretch = Stretch.Fill, Width = W, Height = Tall, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 18 } };
        img.Measure(new Size(W, Tall));
        img.Arrange(new Rect(0, 0, W, Tall));
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)W, (int)Tall, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(img);
        bmp.Freeze();
        return bmp;
    }

    readonly ScaleTransform scale = new ScaleTransform(1, 1);

    bool leaving;

    void Leave()
    {
        if (!IsVisible || leaving) return;
        leaving = true;
        refresh.Stop();
        Feder.Scale(scale, 0.93, 0.22);
        Feder.To(this, OpacityProperty, 0, 0.18, 1, delegate { if (leaving) { leaving = false; Hide(); } });
    }
}

// ---------- launchpad ----------

public class Launchpad : Window
{
    const int Columns = 7, Lines = 5;
    readonly TextBox search = new TextBox();
    readonly System.Windows.Controls.Primitives.UniformGrid grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Columns, Rows = Lines };
    readonly StackPanel dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    readonly ScaleTransform zoom = new ScaleTransform(1, 1);
    readonly Func<List<global::Entry>> apps;
    readonly Func<string, ImageSource> icon;
    readonly Action<global::Entry> run;
    List<global::Entry> shown = new List<global::Entry>();
    bool menuOpen;
    public volatile bool Shown;
    readonly TranslateTransform slide = new TranslateTransform();
    DateTime turned;
    static readonly string HiddenFile = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "launchpad-aus.txt");
    readonly HashSet<string> hidden = new HashSet<string>(System.IO.File.Exists(HiddenFile) ? System.IO.File.ReadAllLines(HiddenFile) : new string[0]);

    // windows listet auch readmes, uninstaller, systemwerkzeuge usw. die bleiben nur in der suche
    static readonly System.Text.RegularExpressions.Regex JunkName = new System.Text.RegularExpressions.Regex(
        @"uninstall|deinstall|help\b|hilfe|manual|handbuch|guide|read ?me|liesmich|changelog|änderungen|neu in dieser|documentation|web ?site|on the web|^www\.|license|privacy|updat|setup|install|command prompt|developer|sample|tools for|reference|support|troubleshoot|konfigur|software development|telemetr|validator|verbose|info zu|odbc|pydoc|idle \(|^python|node\.js|iscsi|pilot core|pageant|psftp|puttygen|vban|virtual io|macro buttons|output matrix|graphic eq|streamer view|debuggable|^detach$|^unlock$|readdxt|nvdxt|start user mode|erste schritte|feedback|dev home|windows-(tools|speicher|sicherung)|powershell ise|\(x86\)|spreadsheet compare|aufzeichnungs|utility librar",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    // liegt da wirklich ein programm auf dem pc? links, dokumente und tote einträge fliegen raus
    public static bool Installed(global::Entry a)
    {
        // steam-spiele starten über steam://, da fragt man steam ob sie installiert sind
        if (a.Id.StartsWith("steam://rungameid/"))
        {
            object v = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam\Apps\" + a.Id.Substring(18), "Installed", 0);
            return v is int && (int)v == 1;
        }
        var file = string.IsNullOrEmpty(a.Target) ? a.Id : a.Target;
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && System.IO.Path.IsPathRooted(file)) return System.IO.File.Exists(file);
        // store-apps haben kein ziel, sind aber nur gelistet wenn sie installiert sind
        return string.IsNullOrEmpty(a.Target) && a.Id.Contains("!");
    }

    public static bool Junk(global::Entry a)
    {
        // alles aus system32 ist windows-werkzeug
        return JunkName.IsMatch(a.Name) || a.Id.StartsWith("{1AC14E77") || a.Id.StartsWith("{D65231B0") || a.Id.StartsWith("{F38BF404");
    }
    int page;
    double cell = 130, size = 100;

    public Launchpad(Func<List<global::Entry>> apps, Func<string, ImageSource> icon, Action<global::Entry> run)
    {
        this.apps = apps;
        this.icon = icon;
        this.run = run;
        Title = Sprache.T("zack launchpad");
        Guard.Keep(this);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = Mac.Ui;

        var root = new Grid();
        var content = new Grid { Margin = new Thickness(170, 40, 170, 28), RenderTransform = zoom, RenderTransformOrigin = new Point(0.5, 0.5) };
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(70) });
        content.RowDefinitions.Add(new RowDefinition());
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });

        search.Width = 260;
        search.Height = 32;
        search.FontSize = 15;
        search.TextAlignment = TextAlignment.Center;
        search.VerticalContentAlignment = VerticalAlignment.Center;
        search.Foreground = search.CaretBrush = Brushes.White;
        search.Background = Brushes.Transparent;
        search.BorderThickness = new Thickness(0);
        search.VerticalAlignment = VerticalAlignment.Top;
        search.TextChanged += delegate { page = 0; Fill(); };
        content.Children.Add(new Border { Width = 270, Height = 34, Child = Glas.Edge(17, 6), CornerRadius = new CornerRadius(17), Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)), VerticalAlignment = VerticalAlignment.Top });
        search.Margin = new Thickness(0, 1, 0, 0);
        content.Children.Add(search);
        var hint = new TextBlock { Text = Sprache.T("Suchen"), FontSize = 15, Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0), IsHitTestVisible = false };
        search.TextChanged += delegate { hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        content.Children.Add(hint);
        Grid.SetRow(grid, 1);
        content.Children.Add(grid);
        Grid.SetRow(dots, 2);
        content.Children.Add(dots);
        root.Children.Add(new Rectangle { Fill = new SolidColorBrush(Color.FromArgb(90, 0, 0, 0)) });
        root.Children.Add(content);
        Content = root;
        grid.RenderTransform = slide;
        IsVisibleChanged += delegate { Shown = IsVisible; };
        Activated += delegate { if (Raise != null) Dispatcher.BeginInvoke(Raise); };
        start.Tick += delegate
        {
            start.Stop();
            if (!leaving && IsVisible) Animate((FrameworkElement)((Grid)Content).Children[1], 1.14, 1, 0.01, 1, 300, null);
        };

        MouseWheel += (o, e) => Turn(e.Delta < 0 ? 1 : -1);
        MouseLeftButtonUp += delegate { Leave(); }; // klick ins leere schließt
        Deactivated += delegate { if (!menuOpen) Hide(); };
        PreviewKeyDown += (o, e) =>
        {
            if (e.Key == Key.Escape) Leave();
            else if (e.Key == Key.PageDown) Turn(1);
            else if (e.Key == Key.PageUp) Turn(-1);
            else if (e.Key == Key.Enter && shown.Count > 0) { Hide(); run(shown[0]); }
            else return;
            e.Handled = true;
        };
    }

    void Turn(int by)
    {
        int pages = Math.Max(1, (shown.Count + Columns * Lines - 1) / (Columns * Lines));
        int next = Math.Max(0, Math.Min(pages - 1, page + by));
        // ein wisch = eine seite, nicht fünf
        if (next == page || (DateTime.Now - turned).TotalMilliseconds < 260) return;
        turned = DateTime.Now;
        Go(next);
    }

    void Go(int next)
    {
        int from = next > page ? 1 : -1;
        page = next;
        Fill();
        if (!SystemParameters.ClientAreaAnimation) return;
        // schnell hintereinander gewischt: die neue seite setzt da an, wo die alte grad ist
        Feder.Set(slide, TranslateTransform.XProperty, slide.X + from * 420);
        Feder.To(slide, TranslateTransform.XProperty, 0, 0.42, 0.88);
        Feder.FadeIn(grid, 0.35);
    }

    void Fill()
    {
        var q = search.Text.Trim().ToLowerInvariant();
        // ohne suchbegriff nur echte apps (jeder name einmal), beim tippen findet man alles
        shown = q.Length == 0
            ? apps().Where(a => Installed(a) && !Junk(a) && !hidden.Contains(a.Id)).GroupBy(a => a.Name).Select(g => g.First()).ToList()
            : apps().Where(a => a.Name.ToLowerInvariant().Contains(q)).ToList();
        grid.Children.Clear();
        foreach (var app in shown.Skip(page * Columns * Lines).Take(Columns * Lines))
        {
            var entry = app;
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = cell, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            s.Children.Add(new Image { Source = icon(entry.Id), Width = size, Height = size });
            s.Children.Add(new TextBlock { Text = entry.Name, Foreground = Brushes.White, FontSize = 13, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 6, ShadowDepth = 1, Direction = 270, Opacity = 0.6 } });
            s.MouseLeftButtonUp += (o, e) => { e.Handled = true; Leave(); run(entry); };
            s.MouseRightButtonUp += (o, e) =>
            {
                e.Handled = true;
                menuOpen = true;
                var menu = Mac.Menu(WF.Cursor.Position, Mac.Entry(Sprache.T("Aus dem Launchpad entfernen"), () =>
                {
                    hidden.Add(entry.Id);
                    System.IO.File.WriteAllLines(HiddenFile, hidden.ToArray());
                    Fill();
                }));
                menu.Closed += delegate { menuOpen = false; Activate(); };
            };
            grid.Children.Add(s);
        }
        dots.Children.Clear();
        int pages = (shown.Count + Columns * Lines - 1) / (Columns * Lines);
        for (int i = 0; i < pages && pages > 1; i++)
        {
            int to = i;
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(5), Fill = Brushes.White, Opacity = i == page ? 1 : 0.35 };
            dot.MouseLeftButtonUp += (o, e) => { e.Handled = true; if (to != page) Go(to); };
            dots.Children.Add(dot);
        }
    }

    Brush glass;
    bool leaving;
    public Action Raise; // das dock bleibt über dem launchpad
    readonly DispatcherTimer start = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };

    // der blur ist das teure: einmal auf einem kleinen bild rechnen und behalten
    Brush Back()
    {
        if (glass != null) return glass;
        var small = new TransformedBitmap(Skin.Wallpaper(false), new ScaleTransform(0.25, 0.25));
        small.Freeze();
        return glass = Skin.Glass(small, new Rect(0, 0, small.PixelWidth, small.PixelHeight), 28);
    }

    public void Forget() { glass = null; } // neue bildschirmgröße

    // beim start im leerlauf: hintergrund und icons häppchenweise, damit nix hängt
    public void Prepare()
    {
        Back();
        var todo = new Queue<global::Entry>(apps().Where(a => Installed(a) && !Junk(a) && !hidden.Contains(a.Id)));
        Action next = null;
        next = () =>
        {
            if (todo.Count == 0) return;
            // während der ladescreen wischt pause: jedes häppchen hält die animation ~40 ms an
            if (Intro.Sweeping)
            {
                var later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                later.Tick += delegate { later.Stop(); next(); };
                later.Start();
                return;
            }
            try { icon(todo.Dequeue().Id); }
            catch { }
            Dispatcher.BeginInvoke(next, DispatcherPriority.ApplicationIdle);
        };
        Dispatcher.BeginInvoke(next, DispatcherPriority.ApplicationIdle);
    }

    public void Toggle()
    {
        if (IsVisible && !leaving) { Leave(); return; }
        leaving = false;
        double s = Skin.Scale();
        var mouse = WF.Screen.FromPoint(WF.Cursor.Position);
        var screen = mouse.Bounds;
        Left = screen.Left / s;
        Top = screen.Top / s;
        Width = screen.Width / s;
        // bis ganz unten, sonst bleibt hinterm dock ein scharfer streifen. die icons halten abstand
        Height = screen.Height / s;
        double dockRoom = mouse.Primary ? Skin.DockReserve : 0;
        Background = Back();
        double side = Math.Max(20, Width * 0.089);
        ((Grid)((Grid)Content).Children[1]).Margin = new Thickness(side, 40, side, 28 + dockRoom);
        cell = Math.Min(130, (Width - 2 * side) / Columns);
        size = Math.Max(40, Math.Min(Math.Min(100, cell - 20), (Height - dockRoom - 170) / Lines - 34));
        page = 0;
        search.Clear();
        Fill();
        var content = (FrameworkElement)((Grid)Content).Children[1];
        bool animate = SystemParameters.ClientAreaAnimation;
        content.BeginAnimation(OpacityProperty, null);
        // fast unsichtbar statt 0: nur so zeichnet wpf die icons schon vor, bevor die bewegung läuft
        content.Opacity = animate ? 0.01 : 1;
        if (animate) { Feder.Set(zoom, ScaleTransform.ScaleXProperty, 1.14); Feder.Set(zoom, ScaleTransform.ScaleYProperty, 1.14); }
        Show();
        Activate();
        search.Focus();
        if (Raise != null) Raise();
        if (!animate) return;
        // erst loslegen, wenn das fenster wirklich gezeichnet ist, sonst verschluckt windows den anfang
        // kurz warten, bis das erste bild steht. liefe die feder da schon, sähe man nur noch das ende
        start.Stop();
        start.Start();
    }

    void Leave()
    {
        if (!SystemParameters.ClientAreaAnimation) { Hide(); return; }
        leaving = true;
        var content = (FrameworkElement)((Grid)Content).Children[1];
        Animate(content, zoom.ScaleX, 1.08, content.Opacity, 0, 150, () => { if (leaving) { leaving = false; Hide(); } });
    }

    void Animate(FrameworkElement content, double from, double to, double fadeFrom, double fadeTo, int ms, Action done)
    {
        double response = ms * 1.4 / 1000;
        Feder.Set(zoom, ScaleTransform.ScaleXProperty, from);
        Feder.Set(zoom, ScaleTransform.ScaleYProperty, from);
        Feder.Set(content, OpacityProperty, fadeFrom);
        Feder.To(zoom, ScaleTransform.ScaleXProperty, to, response, 0.86, delegate { content.CacheMode = null; });
        Feder.To(zoom, ScaleTransform.ScaleYProperty, to, response, 0.86);
        Feder.To(content, OpacityProperty, fadeTo, response * 0.8, 1, done);
    }
}
