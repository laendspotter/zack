// kleine karte rechts neben der insel: geparkte dateien und downloads. rein- und rausziehen
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

public class Shelf : Window
{
    const double ChipW = 58, CardW = 270, MaxRows = 6;

    class Down { public string Path, From; public DateTime Until; public bool Running; public long Size; }

    readonly Island island;
    readonly List<string> parked = new List<string>();
    readonly List<Down> downs = new List<Down>();
    readonly StackPanel rows = new StackPanel();
    readonly Border chip = new Border(), card = new Border();
    readonly TextBlock count = new TextBlock();
    readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
    readonly StackPanel all = new StackPanel();
    FileSystemWatcher watcher;
    string folder, shown;
    bool dragOver, dragOut;
    DateTime openUntil = DateTime.MinValue;

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);

    public Shelf(Island island)
    {
        this.island = island;
        Title = Sprache.T("zack ablage");
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = Mac.Ui;
        AllowDrop = true;

        var black = new SolidColorBrush(Color.FromRgb(8, 8, 8));
        var rim = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255));
        count.Foreground = Brushes.White;
        count.FontSize = 12.5;
        count.HorizontalAlignment = HorizontalAlignment.Center;
        count.VerticalAlignment = VerticalAlignment.Center;
        chip.Width = ChipW;
        chip.Height = 34;
        chip.CornerRadius = new CornerRadius(17);
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        chip.Child = count;
        card.Width = CardW;
        card.CornerRadius = new CornerRadius(18);
        card.Padding = new Thickness(6);
        card.Margin = new Thickness(0, 6, 0, 0);
        card.Child = rows;
        foreach (var b in new[] { chip, card }) { b.Background = black; b.BorderBrush = rim; b.BorderThickness = new Thickness(1); }
        all.Children.Add(chip);
        all.Children.Add(card);
        Content = all;

        MouseEnter += delegate { openUntil = DateTime.MaxValue; Update(); };
        MouseLeave += delegate { openUntil = DateTime.Now.AddMilliseconds(400); };
        DragEnter += (o, e) => Over(e);
        DragOver += (o, e) => Over(e);
        DragLeave += delegate { dragOver = false; openUntil = DateTime.Now.AddSeconds(1.5); };
        Drop += (o, e) => Take(e);
        tick.Tick += delegate { Scan(); Update(); };
        tick.Start();
        Watch();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | 0x08000000); // nicht in alt+tab, kein fokus
    }

    // ---------- ablegen ----------

    public void Over(DragEventArgs e)
    {
        bool files = Parts.On("ablage") && !dragOut && e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = DragDropEffects.None;
        if (files)
        {
            // "verknüpfen" statt verschieben: ablegen darf die datei nie bewegen
            e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
            dragOver = true;
            openUntil = DateTime.Now.AddSeconds(3);
            Update();
        }
        e.Handled = true;
    }

    public void Take(DragEventArgs e)
    {
        dragOver = false;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null || dragOut || !Parts.On("ablage")) return;
        foreach (var f in files) { parked.Remove(f); parked.Insert(0, f); }
        openUntil = DateTime.Now.AddSeconds(2);
        e.Handled = true;
        Update();
    }

    // ---------- downloads ----------

    static readonly string[] Partial = { ".crdownload", ".part", ".partial", ".opdownload" };
    static bool IsPartial(string path) { return Partial.Contains(Path.GetExtension(path).ToLowerInvariant()); }

    void Watch()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                folder = key == null ? null : key.GetValue("{374DE290-123F-4565-9164-39C4925E467B}") as string;
            if (folder == null) folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            watcher = new FileSystemWatcher(folder);
            // browser laden in eine teildatei und benennen sie am ende um: genau das heißt "fertig"
            watcher.Renamed += (o, e) =>
            {
                if (IsPartial(e.OldFullPath) && !IsPartial(e.FullPath) && Path.GetExtension(e.FullPath).ToLowerInvariant() != ".tmp")
                    Dispatcher.BeginInvoke((Action)delegate { Done(e.FullPath); });
            };
            watcher.EnableRaisingEvents = true;
        }
        catch { watcher = null; } // ordner weg: dann halt keine download-anzeige
    }

    void Done(string path)
    {
        if (Parts.On("downloads")) Arrived(path, null, 12);
    }

    // über localsend angekommen: bleibt länger stehen als ein download
    public void FromPhone(string path, string sender)
    {
        Arrived(path, sender == "" ? Sprache.T("vom handy") : Sprache.T("von ") + sender, 60);
    }

    void Arrived(string path, string from, int seconds)
    {
        downs.RemoveAll(d => d.Running || d.Path == path);
        downs.Insert(0, new Down { Path = path, From = from, Until = DateTime.Now.AddSeconds(seconds) });
        openUntil = DateTime.Now.AddSeconds(6);
        System.Media.SystemSounds.Asterisk.Play();
        Update();
    }

    int scans;

    // laufende downloads: teildateien, die sich gerade noch ändern
    void Scan()
    {
        downs.RemoveAll(d => !d.Running && d.Until < DateTime.Now && !IsMouseOver);
        if (++scans % 2 != 0 || watcher == null) return;
        downs.RemoveAll(d => d.Running);
        if (!Parts.On("downloads")) return;
        try
        {
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles().Where(f => IsPartial(f.Name)))
            {
                f.Refresh();
                if ((DateTime.Now - f.LastWriteTime).TotalSeconds < 20) downs.Add(new Down { Path = f.FullName, Running = true, Size = f.Length });
            }
        }
        catch { }
    }

    // ---------- zeichnen ----------

    void Update()
    {
        parked.RemoveAll(p => !File.Exists(p) && !Directory.Exists(p));
        Parking.Prune();
        int items = parked.Count + downs.Count + Parking.All.Count;
        // weg, wenn die insel weg ist oder es nix zu zeigen gibt
        if ((items == 0 && !dragOver) || (!island.IsVisible && !dragOver)) { if (IsVisible) Hide(); shown = null; return; }

        bool open = dragOver || DateTime.Now < openUntil;
        count.Text = downs.Any(d => d.Running) ? "⬇ " + items : "▤ " + items;
        if (open && card.Visibility != Visibility.Visible) Feder.FadeIn(card, 0.3);
        card.Visibility = open ? Visibility.Visible : Visibility.Collapsed;

        // nur neu bauen, wenn sich was geändert hat, sonst flackert es unter der maus
        var state = open + "|" + string.Join("|", parked.ToArray()) + "|" + string.Join("|", downs.Select(d => d.Path + d.Running + d.Size).ToArray()) + dragOver + string.Join("|", Parking.All.Select(w => w.Window.ToString()).ToArray());
        if (open && state != shown)
        {
            rows.Children.Clear();
            foreach (var w in Parking.All.Take((int)MaxRows)) rows.Children.Add(WindowRow(w));
            foreach (var d in downs.Take((int)MaxRows))
                rows.Children.Add(Row(d.Path, d.Running ? Sprache.T("lädt · ") + Size(d.Size) : d.From ?? Sprache.T("download fertig"), d.Running, delegate { downs.Remove(d); }));
            foreach (var p in parked.Take((int)MaxRows))
            {
                var path = p;
                rows.Children.Add(Row(path, Sprache.T("geparkt · ziehen oder klicken"), false, delegate { parked.Remove(path); }));
            }
            if (items == 0) rows.Children.Add(new TextBlock { Text = Sprache.T("hier loslassen"), Foreground = Brushes.White, FontSize = 13, Margin = new Thickness(0, 10, 0, 10), HorizontalAlignment = HorizontalAlignment.Center });
        }
        shown = state;

        Left = SystemParameters.PrimaryScreenWidth / 2 + 205;
        Top = Math.Max(0, island.Top) + 6;
        if (!IsVisible) { Feder.FadeIn(all, 0.3); Show(); }
    }

    static string Size(long b)
    {
        return b >= 1L << 30 ? (b / (double)(1L << 30)).ToString("0.0") + " GB" : b >= 1 << 20 ? (b >> 20) + " MB" : Math.Max(1, b >> 10) + " KB";
    }

    FrameworkElement WindowRow(Parking.Item item)
    {
        var text = new StackPanel { Margin = new Thickness(10, 4, 8, 4) };
        text.Children.Add(new TextBlock { Text = item.Title, Foreground = Brushes.White, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = Sprache.T("geparktes fenster · klicken"), Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 155)), FontSize = 11 });
        var row = new Border { Child = text, Height = 40, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        row.MouseEnter += delegate { row.Background = new SolidColorBrush(Color.FromRgb(38, 38, 38)); };
        row.MouseLeave += delegate { row.Background = Brushes.Transparent; };
        row.MouseLeftButtonUp += delegate { Parking.Restore(item); shown = null; Update(); };
        return row;
    }

    FrameworkElement Row(string path, string info, bool running, Action remove)
    {
        var g = new Grid { Height = 40 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        g.Children.Add(new Image { Source = running ? null : Zack.ShellIcon(path, 48), Width = 26, Height = 26 });
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Path.GetFileName(path);
        if (running) name = Path.GetFileNameWithoutExtension(path);
        text.Children.Add(new TextBlock { Text = name, Foreground = Brushes.White, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
        text.Children.Add(new TextBlock { Text = info, Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 155)), FontSize = 11 });
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        var x = new TextBlock { Text = "✕", Foreground = new SolidColorBrush(Color.FromRgb(150, 150, 155)), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Padding = new Thickness(5), Visibility = running ? Visibility.Hidden : Visibility.Visible };
        x.MouseLeftButtonDown += (o, e) => { e.Handled = true; remove(); shown = null; Update(); };
        Grid.SetColumn(x, 2);
        g.Children.Add(x);

        var row = new Border { Child = g, CornerRadius = new CornerRadius(12), Background = Brushes.Transparent, Cursor = Cursors.Hand, Padding = new Thickness(4, 0, 2, 0) };
        if (running) return row;
        Point? down = null;
        row.MouseEnter += delegate { row.Background = new SolidColorBrush(Color.FromRgb(38, 38, 38)); };
        row.MouseLeave += delegate { row.Background = Brushes.Transparent; down = null; };
        row.MouseLeftButtonDown += (o, e) => down = e.GetPosition(row);
        row.MouseMove += (o, e) =>
        {
            if (down == null || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(row) - down.Value).Length < 6) return;
            down = null;
            dragOut = true;
            try { DragDrop.DoDragDrop(row, new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
            catch { }
            dragOut = false;
            openUntil = DateTime.Now.AddSeconds(1);
            shown = null;
        };
        if (LocalSend.Exe != null && Parts.On("localsend"))
        {
            row.ToolTip = Sprache.T("rechtsklick: mit localsend ans handy schicken");
            row.MouseRightButtonUp += delegate { LocalSend.Send(path); };
        }
        row.MouseLeftButtonUp += delegate
        {
            if (down == null) return;
            down = null;
            Mac.Open("explorer.exe", "\"" + path + "\"");
        };
        return row;
    }
}
