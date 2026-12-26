using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace Arquipelago;

/// <summary>Uma dock por monitor.</summary>
sealed class DockWindow : Window
{
    public const double H = 150;
    readonly DockView view;
    readonly Apps apps;
    readonly IntPtr monitor;
    readonly Native.RECT mon;
    IntPtr hwnd, lastFront;

    public DockWindow(IntPtr monitor, Native.RECT mon, double scale, Apps apps, int offset = 0)
    {
        this.monitor = monitor; this.mon = mon; this.apps = apps;
        Title = "Arquipelago"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = mon.Left / scale; Top = (mon.Bottom + offset) / scale - H; Width = mon.Width / scale; Height = H;
        view = new DockView(Width, H, Glass.Frost(Glass.Wallpaper(mon), (int)(H * scale)));
        view.RenderTransform = slide;
        Content = view;
        edge.Tick += (_, _) => Edge();
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80); // não rouba o foco nem aparece no Alt+Tab
            int h = (int)(H * scale);
            Native.SetWindowPos(hwnd, new IntPtr(-1), mon.Left, mon.Bottom - h + offset, mon.Width, h, 0x10);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => {
                if (m == 0x21) { done = true; return 3; } // clique sem ativar a dock
                return IntPtr.Zero;
            });
        };
        Closing += (_, _) => { watch.Stop(); edge.Stop(); ClosePreview(); };
        MouseMove += (_, e) => Track(e.GetPosition(view));
        MouseLeave += (_, _) => { inside = false; view.MouseAt(null); };
        MouseLeftButtonUp += (_, _) => { if (view.Hover is { } it) { Mute(it); Click(it); } };
        MouseRightButtonUp += (_, _) => { if (view.Hover is { } it) { Mute(it); Menu(it); } };
        watch.Tick += (_, _) => Watch(scale);
    }

    void Track(Point p) { inside = view.Hits(p); view.MouseAt(inside ? p.X : null); if (inside) watch.Start(); }

    // Prévia: abre depois de um instante sobre o ícone, troca na hora entre ícones e fica aberta com o mouse nela.
    readonly System.Windows.Threading.DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(50) };
    Preview preview; DockView.Item over, muted; DateTime since; bool inside;

    void Mute(DockView.Item it) { muted = it; ClosePreview(); }
    void ClosePreview() { preview?.Close(); preview = null; view.Quiet = false; }

    void Watch(double scale)
    {
        var it = inside ? view.Hover : null;
        if (it != over) { over = it; since = DateTime.UtcNow; if (it != null && it != muted) muted = null; }
        double ms = (DateTime.UtcNow - since).TotalMilliseconds;
        bool wants = it?.App?.Windows.Count > 0 && it != muted && !Full && open?.IsOpen != true;
        if (wants && (preview != null || ms >= 350)) OpenPreview(it.App, it.X + it.Size / 2, scale);
        else if (preview != null && !wants)
        {
            if (Full || preview.App.Windows.Count == 0) ClosePreview();
            else if (it == null && preview.UnderMouse) { since = DateTime.UtcNow; OpenPreview(preview.App, null, scale); }
            else if (ms >= 300) ClosePreview();
        }
        if (it == null && preview == null) { muted = null; watch.Stop(); }
    }

    double previewX;
    void OpenPreview(DockApp app, double? x, double scale)
    {
        if (preview != null && preview.App == app && preview.Shown.SequenceEqual(app.Windows)) return; // nada mudou
        preview?.Close();
        previewX = x ?? previewX;
        preview = new Preview(app, Left + previewX, Top + H - DockView.Bottom - DockView.GlassH - DockView.Base * DockView.Grow - 6, Left, Width, scale, h => { ClosePreview(); Show(h); });
        view.Quiet = true;
        preview.Show();
    }

    /// <summary>Papel de parede novo: troca só o vidro, sem refazer a janela.</summary>
    public void Repaint() => view.Frost = Glass.Frost(Glass.Wallpaper(mon), (int)(H * mon.Width / Width));

    /// <summary>Há algo em tela cheia neste monitor.</summary>
    public bool Full { get; private set; }

    public void Update(List<DockApp> list, IntPtr front)
    {
        if (front != hwnd) lastFront = front;
        view.SetApps(list, Native.IsIconic(front) ? IntPtr.Zero : front);
        // Vale a janela que está por cima neste monitor, mesmo que você esteja usando o outro.
        var top = apps.Order.FirstOrDefault(h => !Native.IsIconic(h) && Native.MonitorFromWindow(h, 2) == monitor);
        bool full = Full = FullScreen(front) || FullScreen(top);
        var g = view.GlassRect;
        double k = mon.Width / Width;
        // A janela que está de fato atrás da dock: a primeira, de cima para baixo, que alcança o lugar dela.
        var behind = apps.Order.FirstOrDefault(h => !Native.IsIconic(h) && Native.MonitorFromWindow(h, 2) == monitor && Native.GetWindowRect(h, out var r)
            && r.Bottom > mon.Bottom - (DockView.Bottom + DockView.GlassH) * k && r.Right > mon.Left + g.Left * k && r.Left < mon.Left + g.Right * k);
        view.Covering = behind != IntPtr.Zero;
        tuck = behind != IntPtr.Zero && !Browser(behind);
        if (tuck) edge.Start();
        else { edge.Stop(); Slide(false); }
        // Compara com o estado real da janela: seja qual for o motivo de ela ter sumido, ela volta.
        if (hwnd != IntPtr.Zero && Native.IsWindowVisible(hwnd) == full) Native.ShowWindowAsync(hwnd, full ? 0 : 8);
    }

    // Fora dos navegadores a dock sai da frente e volta com o mouse na borda de baixo.
    public static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "brave", "chrome", "msedge", "firefox", "opera", "vivaldi", "zen", "librewolf", "waterfox", "floorp", "chromium", "thorium", "arc" };
    static readonly Dictionary<IntPtr, bool> browser = new();
    static bool Browser(IntPtr h)
    {
        if (browser.TryGetValue(h, out bool b)) return b;
        if (browser.Count > 300) browser.Clear();
        // Site instalado como app (ex.: WhatsApp Web) roda no navegador, mas conta como app.
        return browser[h] = Browsers.Contains(System.IO.Path.GetFileNameWithoutExtension(Native.ExeOf(h) ?? "")) && Native.AppIdOf(h)?.Contains("_crx_") != true;
    }

    /// <summary>Posição do mouse; os testes trocam por uma de mentira.</summary>
    public static Func<Native.POINT> Cursor_ = () => { Native.GetCursorPos(out var c); return c; };
    readonly System.Windows.Threading.DispatcherTimer edge = new() { Interval = TimeSpan.FromMilliseconds(60) };
    readonly TranslateTransform slide = new();
    bool tuck; DateTime wanted;
    /// <summary>Recolhida para fora da tela.</summary>
    public bool Tucked { get; private set; }

    void Edge()
    {
        var c = Cursor_();
        double k = mon.Width / Width, x = (c.X - mon.Left) / k, up = (mon.Bottom - c.Y) / k;
        var g = view.GlassRect;
        bool here = up > 0 && up <= (Tucked ? 2 : DockView.Bottom + DockView.GlassH + 12) && x >= g.Left - 40 && x <= g.Right + 40;
        if (here || !Tucked && (inside || preview != null || open?.IsOpen == true)) { wanted = DateTime.UtcNow; if (!Full) Slide(false); }
        else if ((DateTime.UtcNow - wanted).TotalMilliseconds > 450) Slide(true);
    }

    void Slide(bool down)
    {
        if (Tucked == down) return;
        Tucked = down;
        if (down) { inside = false; view.MouseAt(null); ClosePreview(); }
        slide.BeginAnimation(TranslateTransform.YProperty, new System.Windows.Media.Animation.DoubleAnimation(down ? H : 0, TimeSpan.FromMilliseconds(220))
        { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = down ? System.Windows.Media.Animation.EasingMode.EaseIn : System.Windows.Media.Animation.EasingMode.EaseOut } });
    }

    // Jogo ou vídeo em tela cheia neste monitor.
    bool FullScreen(IntPtr h) => h != IntPtr.Zero && Native.Class(h) is not ("Progman" or "WorkerW") && Native.GetWindowRect(h, out var r)
        && (Native.GetWindowLong(h, -16) & 0xC00000) != 0xC00000
        && r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom;

    static void Open(string file, string args = "")
    {
        try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); } catch { }
    }

    void Launch(DockView.Item it)
    {
        view.StartBounce(it);
        if (it.App.Launch.StartsWith("shell:")) Open("explorer.exe", it.App.Launch); else Open(it.App.Launch);
    }

    static void Show(IntPtr h) { if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9); Native.SetForegroundWindow(h); }

    void Click(DockView.Item it)
    {
        if (it.Launcher) { Native.keybd_event(0x5B, 0, 0, IntPtr.Zero); Native.keybd_event(0x5B, 0, 2, IntPtr.Zero); return; }
        if (it.Bin) { Open("explorer.exe", "shell:RecycleBinFolder"); return; }
        var w = it.App.Windows;
        if (w.Count == 0) Launch(it);
        else if (!w.Contains(lastFront) || Native.IsIconic(lastFront)) Show(w.Contains(lastFront) ? lastFront : w[0]);
        else if (w.Count == 1) Native.ShowWindowAsync(lastFront, 6);
        else Show(w[(w.IndexOf(lastFront) + 1) % w.Count]);
    }

    public static Action Quit;
    static ContextMenu open;
    public static void CloseMenu() { if (open != null) open.IsOpen = false; open = null; }

    // O menu precisa do foco: sem ele, Esc e clique fora não o fecham.
    static void Popup(ContextMenu m)
    {
        CloseMenu();
        open = m;
        m.IsOpen = true;
        if (PresentationSource.FromVisual(m) is HwndSource s) Native.SetForegroundWindow(s.Handle);
        m.Focus();
    }

    void Menu(DockView.Item it)
    {
        var m = new ContextMenu { Style = MenuStyle, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, PlacementTarget = view,
            PlacementRectangle = new Rect(it.X, view.GlassRect.Top - 34, 1, 1) };
        void Add(string text, Action a) { var i = new MenuItem { Header = text, Style = ItemStyle }; i.Click += (_, _) => a(); m.Items.Add(i); }
        void Line() => m.Items.Add(new Separator { Style = LineStyle });
        if (it.Bin) { Add("Abrir a Lixeira", () => Click(it)); Popup(m); return; }
        if (it.Launcher)
        {
            Add("Buscar", () => BarView.Search());
            Add("Abrir o menu Iniciar", () => Click(it));
            Add("Gerenciador de Tarefas", () => Open("taskmgr.exe"));
            Add("Configurações do Windows", () => Open("ms-settings:"));
            Line();
            Add(Taskbar.Hidden ? "Mostrar a barra do Windows" : "Esconder a barra do Windows", () => { Taskbar.Hidden = !Taskbar.Hidden; Taskbar.Apply(); });
            Add(Startup.On ? "Não abrir com o Windows" : "Abrir com o Windows", () => Startup.On = !Startup.On);
            Add("Fechar o Arquipélago", () => Quit());
            Popup(m);
            return;
        }
        foreach (var h in it.App.Windows.ToList())
        {
            string t = Native.Title(h);
            Add(t.Length > 46 ? t[..45] + "…" : t, () => Show(h));
        }
        if (it.App.Windows.Count > 0) Line();
        Add(it.App.Windows.Count > 0 ? "Nova janela" : "Abrir", () => Launch(it));
        Add(it.App.Pinned ? "Tirar da dock" : "Manter na dock", () => apps.TogglePin(it.App));
        if (it.App.Windows.Count > 0) Add(it.App.Windows.Count == 1 ? "Fechar" : "Fechar todas", () => { foreach (var h in it.App.Windows.ToList()) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); });
        Popup(m);
    }

    static readonly Style MenuStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ContextMenu">
          <Setter Property="Foreground" Value="#F2F3F8"/><Setter Property="FontFamily" Value="Segoe UI Variable Text, Segoe UI"/><Setter Property="FontSize" Value="13"/>
          <Setter Property="HasDropShadow" Value="False"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ContextMenu">
            <Border Background="#FA1E202B" BorderBrush="#33FFFFFF" BorderThickness="1" CornerRadius="12" Padding="5" Margin="14">
              <Border.Effect><DropShadowEffect BlurRadius="18" ShadowDepth="4" Direction="270" Opacity=".45"/></Border.Effect>
              <StackPanel IsItemsHost="True"/></Border>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    static readonly Style LineStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="Separator">
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="Separator"><Border Height="1" Margin="8,4" Background="#28FFFFFF"/></ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
    static readonly Style ItemStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="MenuItem">
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="MenuItem">
            <Border x:Name="b" Background="Transparent" CornerRadius="7" Padding="11,6,18,7"><ContentPresenter ContentSource="Header" RecognizesAccessKey="False"/></Border>
            <ControlTemplate.Triggers><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="b" Property="Background" Value="#6E7BFF"/></Trigger></ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
        """);
}
