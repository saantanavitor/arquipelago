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

/// <summary>Conteúdo da barra de cima: ícones fixados, som/controles e relógio. O resto mora no painel.</summary>
sealed class BarView : Grid
{
    public const double H = 56;
    public const double Line = 30;
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    readonly TextBlock clock = Look.Label("", 13), date = Look.Label("", 13, false), volIcon = Look.Glyph("\uE995", 15), bat = Look.Label("", 12.5, false), batIcon = Look.Glyph("\uE83F", 16);
    readonly StackPanel pinned = Look.Row(), left = Look.Row();
    readonly UIElement battery;
    readonly IntPtr monitor;
    readonly ImageBrush frostBrush;
    public ImageSource Frost { set => frostBrush.ImageSource = value; }

    public Action<Panel, FrameworkElement> OpenPanel = (_, _) => { };
    public static Action Search = () => { };

    public BarView(double width, BitmapSource frost, IntPtr monitor)
    {
        this.monitor = monitor;
        Width = width; Height = H; Background = null;
        static Thickness T(double x, double y) => new(x, y, x, y);

        Border cb = null, vb = null;
        date.Margin = new Thickness(0, 0, 8, 0); date.Opacity = .85;
        cb = Look.Button(Look.Row(date, clock), () => OpenPanel(new Panel("relogio" + monitor, new Calendar(), 292), cb), T(9, 4), 7);
        bat.Margin = new Thickness(5, 0, 0, 0);
        battery = Look.Row(batIcon, bat); ((FrameworkElement)battery).Margin = new Thickness(12, 0, 0, 0);
        vb = Look.Button(Look.Row(volIcon, battery), () => OpenPanel(new Panel("controles" + monitor, new ControlPanel(), 320), vb), T(9, 5), 7);
        vb.MouseRightButtonUp += (_, _) => { Sound.ToggleMute(); ShowVolume(); };
        vb.MouseWheel += (_, e) => { if (Sound.Read() is { } v) Sound.Set(v.level + (e.Delta > 0 ? 2 : -2)); ShowVolume(); };

        Children.Add(new Border { Height = Line, VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true,
            Background = frostBrush = new ImageBrush(frost) { ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, width, H), Stretch = Stretch.Fill } });
        Children.Add(new Border { Height = Line, VerticalAlignment = VerticalAlignment.Top, Background = Look.B(16, 17, 26, 120) });
        var right = Look.Row(pinned, vb, cb);
        right.Height = Line; right.HorizontalAlignment = HorizontalAlignment.Right; right.VerticalAlignment = VerticalAlignment.Top; right.Margin = new Thickness(0, 0, 8, 0);
        pinned.Margin = new Thickness(0, 0, 4, 0);
        left.Height = Line; left.HorizontalAlignment = HorizontalAlignment.Left; left.VerticalAlignment = VerticalAlignment.Top; left.Margin = new Thickness(8, 0, 0, 0);
        Children.Add(left);
        Children.Add(right);
        LayoutUpdated += (_, _) => Report();
        ShowClock(); ShowBattery(); ShowVolume(); ShowTray();
    }

    public static void Run(string f) { try { Process.Start(new ProcessStartInfo(f) { UseShellExecute = true }); } catch { } }

    public void ShowClock()
    {
        var n = DateTime.Now;
        clock.Text = n.ToString("HH:mm");
        date.Text = n.ToString("ddd d MMM", Pt).Replace(".", "");
    }

    public void ShowBattery()
    {
        var b = Stats.Battery();
        battery.Visibility = b == null ? Visibility.Collapsed : Visibility.Visible;
        if (b is not { } x) return;
        bat.Text = x.level + "%";
        int n = x.level / 10;
        batIcon.Text = ((char)(x.charging ? n switch { 10 => 0xEA93, 9 => 0xE83E, _ => 0xE85A + n } : n == 10 ? 0xE83F : 0xE850 + n)).ToString();
        batIcon.Foreground = x.level <= 20 && !x.charging ? Look.Warn : Look.Fg;
    }

    public void ShowVolume()
    {
        if (Sound.Read() is not { } v) return;
        volIcon.Text = v.mute || v.level == 0 ? "\uE74F" : v.level < 34 ? "\uE993" : v.level < 67 ? "\uE994" : "\uE995";
    }

    public void ShowTray()
    {
        foreach (var (row, side) in new[] { (left, false), (pinned, true) })
        {
            var on = Tray.Icons.Where(i => i.Right == side && i.Pinned && !i.Hidden && i.Image != null).ToList();
            while (row.Children.Count > on.Count) row.Children.RemoveAt(row.Children.Count - 1);
            while (row.Children.Count < on.Count) row.Children.Add(TrayButton.New());
            for (int i = 0; i < on.Count; i++) TrayButton.Fill((Border)row.Children[i], on[i]);
        }
    }

    void Report()
    {
        if (PresentationSource.FromVisual(this) == null) return;
        var seen = new HashSet<string>();
        foreach (Border b in left.Children.Cast<Border>().Concat(pinned.Children.Cast<Border>()))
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
        b.MouseLeftButtonDown += (_, e) => { if (Keyboard.Modifiers is not (ModifierKeys.Alt or ModifierKeys.Control) && It() is { } i) Tray.Click(i, false, true, false); };
        b.MouseLeftButtonUp += (_, e) => { if (It() is not { } i) return; if (Keyboard.Modifiers == ModifierKeys.Alt) Tray.TogglePin(i); else if (Keyboard.Modifiers == ModifierKeys.Control) Tray.ToggleSide(i); else Tray.Click(i, false, false); };
        b.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && It() is { } i) Tray.Click(i, false, true, true); };
        b.MouseRightButtonDown += (_, e) => { if (It() is { } i) Tray.Click(i, true, true); };
        b.MouseRightButtonUp += (_, e) => { if (It() is { } i) Tray.Click(i, true, false); };
        return b;
    }
    public static void Fill(Border b, TrayIcon i) { b.Tag = i; ((Image)b.Child).Source = i.Image; b.ToolTip = string.IsNullOrEmpty(i.Tip) ? null : i.Tip; }
}

/// <summary>Ícones que o usuário tirou da faixa.</summary>
sealed class TrayGrid : StackPanel
{
    readonly WrapPanel wrap = new();
    public TrayGrid()
    {
        Children.Add(wrap);
        var tip = Look.Label("Alt + clique leva o ícone de volta para a faixa", 11, false, Look.Dim); tip.Margin = new Thickness(4, 9, 0, 0);
        Children.Add(tip);
        Show();
        Loaded += (_, _) => { Tray.Changed += Show; Show(); };
        Unloaded += (_, _) => Tray.Changed -= Show;
    }
    void Show()
    {
        var l = Tray.Icons.Where(i => !i.Pinned && !i.Hidden && i.Image != null).ToList();
        if (Parent is Border card) card.Visibility = l.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        while (wrap.Children.Count > l.Count) wrap.Children.RemoveAt(wrap.Children.Count - 1);
        while (wrap.Children.Count < l.Count) { var b = TrayButton.New(); b.Padding = new Thickness(11); wrap.Children.Add(b); }
        for (int i = 0; i < l.Count; i++) TrayButton.Fill((Border)wrap.Children[i], l[i]);
    }
}

/// <summary>Tudo que não precisa ficar à vista: música, som, programas em segundo plano e energia.</summary>
sealed class ControlPanel : StackPanel
{
    readonly Border fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(12), Background = Look.B(240, 241, 248) };
    readonly Grid track = new() { Height = 24, Background = Brushes.Transparent };
    readonly TextBlock speaker = Look.Glyph("\uE995", 13, Look.B(40, 42, 58)), outName = Look.Label("", 12.5, false, Look.Dim), arrow = Look.Glyph("\uE70D", 9, Look.Dim);
    readonly TextBlock title = Look.Label("", 13.5), artist = Look.Label("", 12, false, Look.Dim), play = Look.Glyph("\uE768", 16);
    readonly StackPanel outs = new() { Visibility = Visibility.Collapsed }, power = new() { Visibility = Visibility.Collapsed };
    readonly Border music;

    static Border Card(UIElement c) => new() { Child = c, CornerRadius = new CornerRadius(14), Background = Look.B(255, 255, 255, 16), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 10) };
    static Grid Ends(FrameworkElement l, FrameworkElement r) { var g = new Grid(); l.HorizontalAlignment = HorizontalAlignment.Left; r.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(l); g.Children.Add(r); return g; }

    public ControlPanel()
    {
        title.TextTrimming = artist.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 8, 0) }; text.Children.Add(title); text.Children.Add(artist);
        var keys = Look.Row(Look.Button(Look.Glyph("\uE892", 13), () => Media.Do(Media.Previous), new(8, 9, 8, 9)), Look.Button(play, () => Media.Do(Media.Toggle), new(8, 8, 8, 8)), Look.Button(Look.Glyph("\uE893", 13), () => Media.Do(Media.Next), new(8, 9, 8, 9)));
        var mg = new Grid(); mg.ColumnDefinitions.Add(new ColumnDefinition()); mg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(keys, 1); mg.Children.Add(text); mg.Children.Add(keys);
        Children.Add(music = Card(mg));

        track.Children.Add(new Border { CornerRadius = new CornerRadius(12), Background = Look.Hover }); track.Children.Add(fill);
        speaker.HorizontalAlignment = HorizontalAlignment.Left; speaker.Margin = new Thickness(7, 0, 0, 0); speaker.IsHitTestVisible = false; track.Children.Add(speaker);
        void Drag(MouseEventArgs e) { Sound.Set((int)Math.Round(e.GetPosition(track).X / track.ActualWidth * 100)); Level(); }
        track.MouseLeftButtonDown += (_, e) => { track.CaptureMouse(); Drag(e); };
        track.MouseMove += (_, e) => { if (track.IsMouseCaptured) Drag(e); };
        track.MouseLeftButtonUp += (_, _) => track.ReleaseMouseCapture();
        track.SizeChanged += (_, _) => Level();
        track.MouseWheel += (_, e) => { if (Sound.Read() is { } v) Sound.Set(v.level + (e.Delta > 0 ? 2 : -2)); Level(); };
        outName.TextTrimming = TextTrimming.CharacterEllipsis; outName.MaxWidth = 230;
        var pick = Look.Button(Ends(outName, arrow), () => Toggle(outs, arrow), new(6, 6, 6, 6), 8); pick.Margin = new Thickness(-4, 6, -4, -6);
        var sound = new StackPanel(); sound.Children.Add(track); sound.Children.Add(pick); sound.Children.Add(outs); outs.Margin = new Thickness(-4, 8, -4, -4);
        Children.Add(Card(sound));

        Children.Add(Card(new TrayGrid()));

        var turn = Look.Glyph("\uE70D", 9, Look.Dim);
        var row = Look.Row(Look.Glyph("\uE7E8", 14), new Border { Width = 11 }, Look.Label("Energia", 13));
        Children.Add(Look.Button(Ends(row, turn), () => Toggle(power, turn), new(12, 8, 12, 8), 12));
        power.Children.Add(new PowerPanel()); Children.Add(power);
        ShowMedia(); List();
        void Media_() => Dispatcher.BeginInvoke(ShowMedia);
        Loaded += (_, _) => Media.Changed += Media_;
        Unloaded += (_, _) => Media.Changed -= Media_;
    }

    static void Toggle(UIElement e, TextBlock a) { bool on = e.Visibility != Visibility.Visible; e.Visibility = on ? Visibility.Visible : Visibility.Collapsed; a.Text = on ? "\uE70E" : "\uE70D"; }

    void ShowMedia()
    {
        var t = Media.Now;
        music.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
        if (t == null) return;
        title.Text = t.Title; artist.Text = t.Artist; artist.Visibility = t.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        play.Text = t.Playing ? "\uE769" : "\uE768";
    }

    void Level()
    {
        if (Sound.Read() is not { } v) return;
        fill.Width = 28 + Math.Max(0, track.ActualWidth - 28) * v.level / 100; fill.Opacity = v.mute ? .4 : 1;
        speaker.Text = v.mute || v.level == 0 ? "\uE74F" : "\uE995";
    }

    void List()
    {
        outs.Children.Clear();
        foreach (var o in Sound.Outputs().OrderBy(o => o.Name))
        {
            if (o.InUse) outName.Text = o.Name;
            var n = Look.Label(o.Name, 12.5, o.InUse); n.TextTrimming = TextTrimming.CharacterEllipsis; n.MaxWidth = 225;
            outs.Children.Add(Look.Button(Ends(n, Look.Glyph(o.InUse ? "\uE73E" : "", 12, Look.Accent)), () => { Sound.Choose(o.Id); List(); Level(); }, new Thickness(6, 7, 6, 7), 8));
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
    IntPtr hwnd;

    public BarWindow(IntPtr monitor, Native.RECT mon, double scale, int offset)
    {
        this.monitor = monitor; this.mon = mon; this.scale = scale; this.offset = offset;
        Title = "Arquipelago barra"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = mon.Left / scale; Top = (mon.Top - offset) / scale; Width = mon.Width / scale; Height = BarView.H;
        Content = View = new BarView(Width, Glass.Frost(Glass.Wallpaper(mon), (int)(BarView.H * scale), true), monitor)
        { OpenPanel = (p, from) => { double x = from.TranslatePoint(new Point(from.ActualWidth / 2, 0), this).X; p.Open(Left + x, Top + BarView.Line, Left, Left + Width); } };
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80);
            Native.SetWindowPos(hwnd, new IntPtr(-1), mon.Left, mon.Top - offset, mon.Width, (int)(BarView.H * scale), 0x10);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x21) { done = true; return 3; } return IntPtr.Zero; });
            Reserve();
        };
        Closing += (_, _) => { Taskbar.Release(hwnd); };
    }

    public void Reserve() { if (offset == 0 && hwnd != IntPtr.Zero) Taskbar.Reserve(hwnd, mon, (int)(BarView.Line * scale)); }
    /// <summary>Papel de parede novo: troca só o vidro, sem refazer a janela.</summary>
    public void Repaint() => View.Frost = Glass.Frost(Glass.Wallpaper(mon), (int)(BarView.H * scale), true);

    // A reserva pode cair (papel de parede ou monitor que muda, Explorer que reinicia). Confere sempre e refaz.
    DateTime lost = DateTime.MaxValue, tried;
    public void Watch()
    {
        if (offset != 0 || hwnd == IntPtr.Zero) return;
        var i = new Native.MONITORINFOEX { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (!Native.GetMonitorInfo(monitor, ref i) || i.Work.Top >= mon.Top + (int)(BarView.Line * scale)) { lost = DateTime.MaxValue; return; }
        var now = DateTime.UtcNow;
        if (lost == DateTime.MaxValue) lost = now;
        if ((now - lost).TotalMilliseconds < 700 || (now - tried).TotalSeconds < 3) return;
        tried = now;
        Taskbar.Release(hwnd); Reserve(); Tray.Ask();
    }

    public void Cover(bool full) { if (hwnd != IntPtr.Zero && Native.IsWindowVisible(hwnd) == full) Native.ShowWindowAsync(hwnd, full ? 0 : 8); }
}
