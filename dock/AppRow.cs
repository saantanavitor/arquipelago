using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Arquipelago;

/// <summary>Os apps no meio da barra: abrir, alternar, prévia das janelas e menus.</summary>
sealed class AppRow : StackPanel
{
    const double Cell = 40, IconSize = 28;

    sealed class Item : Grid
    {
        public DockApp App; public bool Launcher;
        public readonly Border Glow = new() { Width = Cell - 3, Height = Cell - 7, CornerRadius = new CornerRadius(10), Background = Look.Hover, Opacity = 0 };
        public readonly Image Icon = new() { Width = IconSize, Height = IconSize, Margin = new Thickness(0, 0, 0, 3), RenderTransform = new TranslateTransform() };
        public readonly StackPanel Dots = new() { Orientation = Orientation.Horizontal, Height = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) };
        public bool Active;

        public Item(ImageSource icon, string name)
        {
            Width = Height = Cell; Background = Brushes.Transparent;
            Icon.Source = icon; RenderOptions.SetBitmapScalingMode(Icon, BitmapScalingMode.HighQuality);
            Children.Add(Glow); Children.Add(Icon); Children.Add(Dots);
            ToolTip = name; ToolTipService.SetInitialShowDelay(this, 350); ToolTipService.SetPlacement(this, System.Windows.Controls.Primitives.PlacementMode.Top);
            MouseEnter += (_, _) => Light(); MouseLeave += (_, _) => Light();
        }

        // Realce suave: mais forte com o mouse, leve no app em uso.
        public void Light() => Glow.BeginAnimation(OpacityProperty, new DoubleAnimation(IsMouseOver ? 1 : Active ? .55 : 0, TimeSpan.FromMilliseconds(120)));

        // Um ponto por janela aberta, até quatro; o primeiro se alonga no app em uso.
        public void Mark(int windows, bool active)
        {
            int n = Math.Min(windows, 4);
            while (Dots.Children.Count > n) Dots.Children.RemoveAt(Dots.Children.Count - 1);
            while (Dots.Children.Count < n) Dots.Children.Add(new Border { Width = 4, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Brushes.White, Margin = new Thickness(Dots.Children.Count == 0 ? 0 : 3, 0, 0, 0) });
            Dots.Opacity = active ? 1 : .6;
            if (n > 0) ((Border)Dots.Children[0]).Width = active ? 12 : 4;
            if (Active != active) { Active = active; Light(); }
        }

        public void Hop() => Icon.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -5, TimeSpan.FromMilliseconds(170)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(3), EasingFunction = new SineEase { EasingMode = EasingMode.EaseOut } });
    }

    readonly Apps apps;
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(50) };
    IntPtr lastFront;

    /// <summary>Medidas da barra na tela: borda esquerda, topo, largura e escala.</summary>
    public (double left, double top, double width, double scale) Place;
    public bool Full;

    public AppRow(Apps apps)
    {
        this.apps = apps;
        Orientation = Orientation.Horizontal; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        Children.Add(Wire(new Item(Icons.Launcher(), "Iniciar") { Launcher = true }));
        watch.Tick += (_, _) => Watch();
    }

    Item Wire(Item it)
    {
        it.MouseEnter += (_, _) => watch.Start();
        it.MouseLeftButtonUp += (_, _) => { Mute(it); Click(it); };
        it.MouseRightButtonUp += (_, _) => { Mute(it); Menu(it); };
        return it;
    }

    public void Update(List<DockApp> list, IntPtr front)
    {
        Native.GetWindowThreadProcessId(front, out int pid);
        if (pid != Environment.ProcessId) lastFront = front;
        var items = Children.OfType<Item>().Where(i => i.App != null).ToList();
        foreach (var gone in items.Where(i => !list.Contains(i.App))) Children.Remove(gone);
        for (int n = 0; n < list.Count; n++)
        {
            var a = list[n];
            var it = items.FirstOrDefault(i => i.App == a) ?? Wire(new Item(a.Icon ?? Icons.Launcher(), a.Name) { App = a });
            if (Children.IndexOf(it) != n + 1) { Children.Remove(it); Children.Insert(n + 1, it); } // depois do botão Iniciar
            it.Mark(a.Windows.Count, !Native.IsIconic(front) && a.Windows.Contains(front));
        }
    }

    static void Open(string file, string args = "") { try { Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = true }); } catch { } }

    static void Launch(Item it)
    {
        it.Hop();
        if (it.App.Launch.StartsWith("shell:")) Open("explorer.exe", it.App.Launch); else Open(it.App.Launch);
    }

    public static void Show(IntPtr h) { if (Native.IsIconic(h)) Native.ShowWindowAsync(h, 9); Native.SetForegroundWindow(h); }

    void Click(Item it)
    {
        if (it.Launcher) { Native.keybd_event(0x5B, 0, 0, IntPtr.Zero); Native.keybd_event(0x5B, 0, 2, IntPtr.Zero); return; }
        var w = it.App.Windows;
        if (w.Count == 0) Launch(it);
        else if (!w.Contains(lastFront) || Native.IsIconic(lastFront)) Show(w.Contains(lastFront) ? lastFront : w[0]);
        else if (w.Count == 1) Native.ShowWindowAsync(lastFront, 6);
        else Show(w[(w.IndexOf(lastFront) + 1) % w.Count]);
    }

    // Prévia: abre depois de um instante sobre o ícone, troca na hora entre ícones e fica aberta com o mouse nela.
    Preview preview; Item over, muted; DateTime since; double previewX;

    void Mute(Item it) { muted = it; ClosePreview(); }
    public void ClosePreview() { preview?.Close(); preview = null; }

    void Watch()
    {
        var it = Children.OfType<Item>().FirstOrDefault(i => i.IsMouseOver);
        if (it != over) { over = it; since = DateTime.UtcNow; if (it != null && it != muted) muted = null; }
        double ms = (DateTime.UtcNow - since).TotalMilliseconds;
        bool wants = it?.App?.Windows.Count > 0 && it != muted && !Full && open?.IsOpen != true;
        // Com janelas abertas a prévia já mostra o nome; sem elas, fica a dica comum.
        if (it != null) ToolTipService.SetIsEnabled(it, !(it.App?.Windows.Count > 0));
        if (wants && (preview != null || ms >= 350)) OpenPreview(it.App, CenterOf(it));
        else if (preview != null && !wants)
        {
            if (Full || preview.App.Windows.Count == 0) ClosePreview();
            else if (it == null && preview.UnderMouse) { since = DateTime.UtcNow; OpenPreview(preview.App, null); }
            else if (ms >= 300) ClosePreview();
        }
        if (it == null && preview == null) { muted = null; watch.Stop(); }
    }

    /// <summary>Centro do ícone, contado do canto da barra inteira.</summary>
    double CenterOf(Item it) => it.TranslatePoint(new Point(Cell / 2, 0), Window.GetWindow(this)).X;

    /// <summary>Para a conferência: distância entre o centro da prévia e o do ícone, em cada app com janela.</summary>
    public List<double> PreviewDrift()
    {
        var r = new List<double>();
        foreach (var it in Children.OfType<Item>().Where(i => i.App?.Windows.Count > 0).ToList())
        {
            ClosePreview(); OpenPreview(it.App, CenterOf(it));
            r.Add(Math.Round(preview.Left + preview.Width / 2 - it.PointToScreen(new Point(Cell / 2, 0)).X / Place.scale));
        }
        ClosePreview(); return r;
    }

    void OpenPreview(DockApp app, double? x)
    {
        if (preview != null && preview.App == app && preview.Shown.SequenceEqual(app.Windows)) return; // nada mudou
        preview?.Close();
        previewX = x ?? previewX;
        preview = new Preview(app, Place.left + previewX, Place.top - 6, Place.left, Place.width, Place.scale, h => { ClosePreview(); Show(h); });
        preview.Show();
    }

    public void Stop() { watch.Stop(); ClosePreview(); }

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

    /// <summary>Menu de uma opção só, junto do mouse.</summary>
    public static void Ask(string text, Action a)
    {
        var m = new ContextMenu { Style = MenuStyle, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        var i = new MenuItem { Header = text, Style = ItemStyle }; i.Click += (_, _) => a(); m.Items.Add(i); Popup(m);
    }

    void Menu(Item it)
    {
        var m = new ContextMenu { Style = MenuStyle, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, PlacementTarget = it, HorizontalOffset = -14, VerticalOffset = 6 };
        void Add(string text, Action a) { var i = new MenuItem { Header = text, Style = ItemStyle }; i.Click += (_, _) => a(); m.Items.Add(i); }
        void Line() => m.Items.Add(new Separator { Style = LineStyle });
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
        Add(it.App.Pinned ? "Tirar da barra" : "Manter na barra", () => apps.TogglePin(it.App));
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
