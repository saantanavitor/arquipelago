using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Arquipelago;

/// <summary>Conteúdo da barra de cima.</summary>
sealed class BarView : Grid
{
    public const double H = 56, Top = 6, IslandH = 34;
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    readonly TextBlock clock = Look.Label("", 13), date = Look.Label("", 13, false, Look.Dim), song = Look.Label("", 13), play = Look.Glyph("\uE768", 12),
        cpu = Look.Label("", 12.5), mem = Look.Label("", 12.5), vol = Look.Label("", 12.5), volIcon = Look.Glyph("\uE995", 14), bat = Look.Label("", 12.5), batIcon = Look.Glyph("\uE83F", 16);
    readonly Island media, tray;
    readonly StackPanel pinned = Look.Row();
    readonly Border batBox, more;
    readonly TextBlock moreIcon = Look.Glyph("\uE70D", 9, Look.Dim);
    readonly IntPtr monitor;

    public Action<Panel, FrameworkElement> OpenPanel = (_, _) => { };
    public static Action Search = () => { };

    public BarView(double width, BitmapSource frost, IntPtr monitor)
    {
        this.monitor = monitor;
        Width = width; Height = H; Background = null;
        Island Make(UIElement c, Thickness p) => new(c, frost, new Size(width, H), this, IslandH, p) { VerticalAlignment = VerticalAlignment.Top };
        static Thickness T(double x, double y) => new(x, y, x, y);

        var left = Make(Look.Button(Look.Glyph("\uE721", 14), () => Search(), T(12, 8), 17), new Thickness(0));
        left.HorizontalAlignment = HorizontalAlignment.Left; left.Margin = new Thickness(10, Top, 0, 0);
        Children.Add(left);

        date.Margin = new Thickness(9, 0, 0, 0);
        Border cb = null;
        cb = Look.Button(Look.Row(clock, date), () => OpenPanel(new Panel("relogio" + monitor, new Calendar(), 292), cb), T(16, 6), 17);
        var mid = Make(cb, new Thickness(0));
        mid.HorizontalAlignment = HorizontalAlignment.Center; mid.Margin = new Thickness(0, Top, 0, 0);
        Children.Add(mid);

        song.MaxWidth = 210; song.TextTrimming = TextTrimming.CharacterEllipsis; song.Margin = new Thickness(6, 0, 8, 0);
        media = Make(Look.Row(Look.Button(Look.Glyph("\uE892", 11), () => Media.Do(Media.Previous), T(8, 7), 13), Look.Button(play, () => Media.Do(Media.Toggle), T(8, 7), 13), Look.Button(Look.Glyph("\uE893", 11), () => Media.Do(Media.Next), T(8, 7), 13), song), new Thickness(4, 0, 6, 0));

        cpu.MinWidth = mem.MinWidth = 32;
        cpu.Margin = new Thickness(6, 0, 10, 0); mem.Margin = new Thickness(6, 0, 0, 0);
        var stats = Make(Look.Button(Look.Row(Look.Glyph("\uE950", 14, Look.Accent), cpu, Look.Glyph("\uE964", 14, Look.Accent), mem), () => Run("taskmgr.exe"), T(13, 6), 17), new Thickness(0));

        more = Look.Button(moreIcon, null, T(8, 9), 13);
        more.MouseLeftButtonUp += (_, _) => OpenPanel(new Panel("bandeja" + monitor, new TrayGrid(), 236), more);
        tray = Make(Look.Row(pinned, more), T(5, 0));

        vol.Margin = new Thickness(6, 0, 0, 0); vol.MinWidth = 34;
        Border vb = null;
        vb = Look.Button(Look.Row(volIcon, vol), () => OpenPanel(new Panel("som" + monitor, new SoundPanel(), 300), vb), T(10, 6), 14);
        vb.MouseRightButtonUp += (_, _) => { Sound.ToggleMute(); ShowVolume(); };
        vb.MouseWheel += (_, e) => { if (Sound.Read() is { } v) Sound.Set(v.level + (e.Delta > 0 ? 2 : -2)); ShowVolume(); };
        bat.Margin = new Thickness(6, 0, 0, 0);
        batBox = Look.Button(Look.Row(batIcon, bat), () => Run("ms-settings:batterysaver"), T(8, 6), 14);
        Border pb = null;
        pb = Look.Button(Look.Glyph("\uE7E8", 14, Look.Warn), () => OpenPanel(new Panel("energia" + monitor, new PowerPanel(), 220), pb), T(10, 7), 14);
        var sys = Make(Look.Row(vb, batBox, pb), T(3, 3));

        var right = Look.Row(media, stats, tray, sys);
        right.HorizontalAlignment = HorizontalAlignment.Right; right.VerticalAlignment = VerticalAlignment.Top; right.Margin = new Thickness(0, Top, 10, 0);
        foreach (FrameworkElement e in right.Children) e.Margin = new Thickness(7, 0, 0, 0);
        Children.Add(right);
        tray.LayoutUpdated += (_, _) => Report();
        ShowClock(); ShowStats(); ShowVolume(); ShowMedia(); ShowTray();
    }

    public static void Run(string f) { try { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); } catch { } }

    public void ShowClock()
    {
        var n = DateTime.Now;
        clock.Text = n.ToString("HH:mm");
        date.Text = n.ToString("ddd d MMM", Pt).Replace(".", "");
    }

    public static int LastCpu, LastMem;
    public void ShowStats()
    {
        cpu.Text = LastCpu + "%"; mem.Text = LastMem + "%";
        cpu.Foreground = LastCpu >= 90 ? Look.Warn : Look.Fg; mem.Foreground = LastMem >= 90 ? Look.Warn : Look.Fg;
        var b = Stats.Battery();
        batBox.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible;
        if (b is not { } x) return;
        bat.Text = x.level + "%";
        int n = x.level / 10;
        batIcon.Text = ((char)(x.charging ? n switch { 10 => 0xEA93, 9 => 0xE83E, _ => 0xE85A + n } : n == 10 ? 0xE83F : 0xE850 + n)).ToString();
        batIcon.Foreground = x.level <= 20 && !x.charging ? Look.Warn : Look.Fg;
    }

    public void ShowVolume()
    {
        if (Sound.Read() is not { } v) { vol.Text = "–"; return; }
        vol.Text = v.level + "%";
        volIcon.Text = v.mute || v.level == 0 ? "\uE74F" : v.level < 34 ? "\uE993" : v.level < 67 ? "\uE994" : "\uE995";
        vol.Opacity = v.mute ? .5 : 1;
    }

    public void ShowMedia()
    {
        var t = Media.Now;
        media.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        if (t == null) return;
        song.Text = t.Title; song.ToolTip = t.Artist.Length > 0 ? $"{t.Title}\n{t.Artist}" : t.Title;
        play.Text = t.Playing ? "\uE769" : "\uE768";
    }

    public void ShowTray()
    {
        var on = Tray.Icons.Where(i => i.Pinned && !i.Hidden && i.Image != null).ToList();
        while (pinned.Children.Count > on.Count) pinned.Children.RemoveAt(pinned.Children.Count - 1);
        while (pinned.Children.Count < on.Count) pinned.Children.Add(TrayButton.New());
        for (int i = 0; i < on.Count; i++) TrayButton.Fill((Border)pinned.Children[i], on[i]);
    }

    void Report()
    {
        if (PresentationSource.FromVisual(this) == null) return;
        var seen = new HashSet<string>();
        foreach (Border b in pinned.Children)
            if (b.Tag is TrayIcon i && b.ActualWidth > 0)
            {
                Point p = b.PointToScreen(default), q = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
                Tray.Rects[(i.Key, monitor)] = new Native.RECT { Left = (int)p.X, Top = (int)p.Y, Right = (int)q.X, Bottom = (int)q.Y };
                seen.Add(i.Key);
            }
        foreach (var k in Tray.Rects.Keys) if (k.monitor == monitor && !seen.Contains(k.key)) Tray.Rects.TryRemove(k, out _);
    }
}

static class TrayButton
{
    public static Border New()
    {
        var img = new Image { Width = 18, Height = 18 };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var b = Look.Button(img, null, new Thickness(6, 5, 6, 5), 9);
        ToolTipService.SetInitialShowDelay(b, 350);
        TrayIcon It() => b.Tag as TrayIcon;
        b.MouseLeftButtonDown += (_, e) => { if (Keyboard.Modifiers != ModifierKeys.Alt && It() is { } i) Tray.Click(i, false, true, false); };
        b.MouseLeftButtonUp += (_, e) => { if (It() is not { } i) return; if (Keyboard.Modifiers == ModifierKeys.Alt) Tray.TogglePin(i); else Tray.Click(i, false, false); };
        b.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && It() is { } i) Tray.Click(i, false, true, true); };
        b.MouseRightButtonDown += (_, e) => { if (It() is { } i) Tray.Click(i, true, true); };
        b.MouseRightButtonUp += (_, e) => { if (It() is { } i) Tray.Click(i, true, false); };
        return b;
    }
    public static void Fill(Border b, TrayIcon i) { b.Tag = i; ((Image)b.Child).Source = i.Image; b.ToolTip = string.IsNullOrEmpty(i.Tip) ? null : i.Tip; }
}

/// <summary>Programas em segundo plano que não estão fixados.</summary>
sealed class TrayGrid : StackPanel
{
    readonly WrapPanel wrap = new();
    readonly TextBlock none = Look.Label("Nenhum outro programa aqui.", 12.5, false, Look.Dim);
    public TrayGrid()
    {
        Children.Add(none); Children.Add(wrap);
        var tip = Look.Label("Alt + clique fixa ou solta um ícone", 11, false, Look.Dim); tip.Margin = new Thickness(4, 9, 0, 0);
        Children.Add(tip);
        Show();
        Loaded += (_, _) => Tray.Changed += Show;
        Unloaded += (_, _) => Tray.Changed -= Show;
    }
    void Show()
    {
        var l = Tray.Icons.Where(i => !i.Pinned && !i.Hidden && i.Image != null).ToList();
        none.Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        while (wrap.Children.Count > l.Count) wrap.Children.RemoveAt(wrap.Children.Count - 1);
        while (wrap.Children.Count < l.Count) { var b = TrayButton.New(); b.Padding = new Thickness(11); wrap.Children.Add(b); }
        for (int i = 0; i < l.Count; i++) TrayButton.Fill((Border)wrap.Children[i], l[i]);
    }
}

sealed class SoundPanel : StackPanel
{
    readonly Border fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(9), Background = new LinearGradientBrush(Color.FromRgb(118, 132, 255), Color.FromRgb(98, 92, 235), 0) };
    readonly Grid track = new() { Height = 18, Background = Brushes.Transparent, Margin = new Thickness(4, 4, 4, 12) };
    readonly TextBlock value = Look.Label("", 13);
    readonly StackPanel outs = new();

    public SoundPanel()
    {
        var head = new Grid { Margin = new Thickness(4, 0, 4, 8) };
        value.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(Look.Label("Volume", 14)); head.Children.Add(value);
        Children.Add(head);
        track.Children.Add(new Border { CornerRadius = new CornerRadius(9), Background = Look.Hover }); track.Children.Add(fill);
        void Drag(MouseEventArgs e) { Sound.Set((int)Math.Round(e.GetPosition(track).X / track.ActualWidth * 100)); Level(); }
        track.MouseLeftButtonDown += (_, e) => { track.CaptureMouse(); Drag(e); };
        track.MouseMove += (_, e) => { if (track.IsMouseCaptured) Drag(e); };
        track.MouseLeftButtonUp += (_, _) => track.ReleaseMouseCapture();
        track.SizeChanged += (_, _) => Level();
        MouseWheel += (_, e) => { if (Sound.Read() is { } v) Sound.Set(v.level + (e.Delta > 0 ? 2 : -2)); Level(); };
        Children.Add(track); Children.Add(outs);
        List();
    }

    void Level()
    {
        if (Sound.Read() is not { } v) return;
        fill.Width = Math.Max(18, track.ActualWidth * v.level / 100); fill.Opacity = v.mute ? .35 : 1;
        value.Text = v.mute ? "mudo" : v.level + "%";
    }

    void List()
    {
        outs.Children.Clear();
        foreach (var o in Sound.Outputs().OrderBy(o => o.Name))
        {
            var g = new Grid();
            var n = Look.Label(o.Name, 13, o.InUse); n.TextTrimming = TextTrimming.CharacterEllipsis; n.Margin = new Thickness(0, 0, 22, 0);
            g.Children.Add(n);
            if (o.InUse) { var c = Look.Glyph("\uE73E", 12, Look.Accent); c.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(c); }
            outs.Children.Add(Look.Button(g, () => { Sound.Choose(o.Id); List(); Level(); }, new Thickness(10, 8, 10, 8)));
        }
    }
}

sealed class PowerPanel : StackPanel
{
    public static readonly (string name, string icon, bool ask, string file, string args)[] All =
    {
        ("Bloquear", "\uE72E", false, "rundll32.exe", "user32.dll,LockWorkStation"),
        ("Suspender", "\uE708", false, "rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0"),
        ("Sair da conta", "\uF3B1", true, "shutdown.exe", "/l"),
        ("Reiniciar", "\uE777", true, "shutdown.exe", "/r /t 0"),
        ("Desligar", "\uE7E8", true, "shutdown.exe", "/s /t 0"),
    };
    public static void Do(string file, string args) { try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true }); } catch { } }

    public PowerPanel()
    {
        foreach (var o in All)
        {
            var t = Look.Label(o.name, 13.5); t.Margin = new Thickness(13, 0, 0, 0);
            bool sure = !o.ask;
            Children.Add(Look.Button(Look.Row(Look.Glyph(o.icon, 15, o.ask ? Look.Warn : Look.Fg), t), () =>
            {
                if (!sure) { sure = true; t.Text = "Clique de novo para confirmar"; t.Foreground = Look.Warn; return; }
                Panel.ShutAll();
                Do(o.file, o.args);
            }, new Thickness(11, 9, 11, 9)));
        }
    }
}

/// <summary>Uma barra por monitor.</summary>
sealed class BarWindow : Window
{
    public readonly BarView View;
    readonly Native.RECT mon; readonly IntPtr monitor; readonly double scale; readonly int offset;
    IntPtr hwnd, anchor;

    public BarWindow(IntPtr monitor, Native.RECT mon, double scale, int offset)
    {
        this.monitor = monitor; this.mon = mon; this.scale = scale; this.offset = offset;
        Title = "Arquipelago barra"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = mon.Left / scale; Top = (mon.Top - offset) / scale; Width = mon.Width / scale; Height = BarView.H;
        Content = View = new BarView(Width, Glass.Frost(Glass.Wallpaper(mon), (int)(BarView.H * scale), true), monitor)
        { OpenPanel = (p, from) => { double x = from.TranslatePoint(new Point(from.ActualWidth / 2, 0), this).X; p.Open(Left + x, Top + BarView.Top + BarView.IslandH, Left, Left + Width); } };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80);
            Native.SetWindowPos(hwnd, new IntPtr(-1), mon.Left, mon.Top - offset, mon.Width, (int)(BarView.H * scale), 0x10);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x21) { done = true; return 3; } if (m == Taskbar.Created) Reserve(); return IntPtr.Zero; });
            Reserve();
            if (offset == 0) Anchor();
        };
        Closing += (_, _) => { Taskbar.Release(hwnd); if (anchor != IntPtr.Zero) Native.DestroyWindow(anchor); };
    }

    // O TrocaFone encosta a ilha dele numa janela com este nome, ao lado do relógio.
    // Esta é invisível e não recebe cliques: só marca o lugar.
    void Anchor()
    {
        int y = (int)((BarView.Top - 2) * scale), h = (int)((BarView.IslandH + 4) * scale);
        anchor = Native.CreateWindowEx(0x8080028 | 0x80, "Static", "YasbBar", unchecked((int)0x80000000), mon.Left - (int)(22 * scale), mon.Top + y, mon.Width, h, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Native.SetLayeredWindowAttributes(anchor, 0, 0, 2);
        Native.ShowWindowAsync(anchor, 8);
    }

    public void Reserve() { if (offset == 0 && hwnd != IntPtr.Zero) Taskbar.Reserve(hwnd, mon, (int)((BarView.Top + BarView.IslandH + 6) * scale), true); }
    public void Cover(bool full)
    {
        foreach (var h in new[] { hwnd, anchor })
            if (h != IntPtr.Zero && Native.IsWindowVisible(h) == full) Native.ShowWindowAsync(h, full ? 0 : 8);
    }
}
