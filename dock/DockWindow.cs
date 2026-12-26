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
    readonly Native.RECT mon;
    IntPtr hwnd, lastFront;
    bool covered;

    public DockWindow(Native.RECT mon, double scale, Apps apps, int offset = 0)
    {
        this.mon = mon; this.apps = apps;
        Title = "Arquipelago"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null;
        ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = mon.Left / scale; Top = (mon.Bottom + offset) / scale - H; Width = mon.Width / scale; Height = H;
        view = new DockView(Width, H, Glass.Frost(Glass.Wallpaper(mon), (int)(H * scale)));
        Content = view;
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80); // não rouba o foco nem aparece no Alt+Tab
            int h = (int)(H * scale);
            Native.SetWindowPos(hwnd, new IntPtr(-1), mon.Left, mon.Bottom - h + offset, mon.Width, h, 0x10);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x21) { done = true; return 3; } return IntPtr.Zero; });
        };
        MouseMove += (_, e) => Track(e.GetPosition(view));
        MouseLeave += (_, _) => view.MouseAt(null);
        MouseLeftButtonUp += (_, _) => { if (view.Hover is { } it) Click(it); };
        MouseRightButtonUp += (_, _) => { if (view.Hover is { } it) Menu(it); };
    }

    void Track(Point p) => view.MouseAt(view.Hits(p) ? p.X : null);

    public void Update(List<DockApp> list, IntPtr front)
    {
        if (front != hwnd) lastFront = front;
        view.SetApps(list, front);
        bool full = FullScreen(front);
        if (full != covered) { covered = full; Visibility = full ? Visibility.Hidden : Visibility.Visible; }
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
        else if (!w.Contains(lastFront)) Show(w[0]);
        else if (w.Count == 1) Native.ShowWindowAsync(lastFront, 6);
        else Show(w[(w.IndexOf(lastFront) + 1) % w.Count]);
    }

    void Menu(DockView.Item it)
    {
        if (it.App == null) return;
        var m = new ContextMenu { Style = MenuStyle, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, PlacementTarget = view,
            PlacementRectangle = new Rect(it.X, view.GlassRect.Top - 34, 1, 1) };
        void Add(string text, Action a) { var i = new MenuItem { Header = text, Style = ItemStyle }; i.Click += (_, _) => a(); m.Items.Add(i); }
        foreach (var h in it.App.Windows.ToList())
        {
            string t = Native.Title(h);
            Add(t.Length > 46 ? t[..45] + "…" : t, () => Show(h));
        }
        if (it.App.Windows.Count > 0) m.Items.Add(new Separator { Background = new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), Margin = new Thickness(8, 4, 8, 4) });
        Add(it.App.Windows.Count > 0 ? "Nova janela" : "Abrir", () => Launch(it));
        Add(it.App.Pinned ? "Tirar da dock" : "Manter na dock", () => apps.TogglePin(it.App));
        if (it.App.Windows.Count > 0) Add(it.App.Windows.Count == 1 ? "Fechar" : "Fechar todas", () => { foreach (var h in it.App.Windows.ToList()) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); });
        m.IsOpen = true;
    }

    static readonly Style MenuStyle = (Style)XamlReader.Parse("""
        <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ContextMenu">
          <Setter Property="Foreground" Value="#F2F3F8"/><Setter Property="FontFamily" Value="Segoe UI Variable Text, Segoe UI"/><Setter Property="FontSize" Value="13"/>
          <Setter Property="HasDropShadow" Value="False"/>
          <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ContextMenu">
            <Border Background="#F01E202B" BorderBrush="#33FFFFFF" BorderThickness="1" CornerRadius="12" Padding="5" Margin="14">
              <Border.Effect><DropShadowEffect BlurRadius="18" ShadowDepth="4" Direction="270" Opacity=".45"/></Border.Effect>
              <StackPanel IsItemsHost="True"/></Border>
          </ControlTemplate></Setter.Value></Setter>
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
