using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Arquipelago;

/// <summary>Peças de desenho usadas pela barra e pelos painéis.</summary>
static class Look
{
    public static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI"), Symbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static readonly Brush Fg = B(245, 246, 250), Dim = B(255, 255, 255, 150), Accent = B(132, 146, 255), Warn = B(255, 120, 136), Hover = B(255, 255, 255, 30), Line = B(255, 255, 255, 36);

    public static SolidColorBrush B(byte r, byte g, byte b, byte a = 255) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

    public static TextBlock Label(string s = "", double size = 13, bool bold = true, Brush color = null) => new()
    { Text = s, FontFamily = Text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = color ?? Fg, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Glyph(string s, double size = 14, Brush color = null) => new()
    { Text = s, FontFamily = Symbols, FontSize = size, Foreground = color ?? Fg, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>Telinha com o pedaço que a janela vai ocupar.</summary>
    public static FrameworkElement Slot(double x, double part) => new Border
    {
        Width = 24, Height = 17, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1.4), BorderBrush = Accent, Padding = new Thickness(1.6), VerticalAlignment = VerticalAlignment.Center,
        Child = new Border { Width = 18 * part, CornerRadius = new CornerRadius(1.5), Background = Accent, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(18 * x, 0, 0, 0) },
    };

    /// <summary>Área clicável com realce suave ao passar o mouse.</summary>
    public static Border Button(UIElement content, Action click, Thickness? pad = null, double radius = 10)
    {
        var b = new Border { Child = content, Background = Brushes.Transparent, CornerRadius = new CornerRadius(radius), Padding = pad ?? new Thickness(8, 4, 8, 4), Cursor = Cursors.Arrow };
        b.MouseEnter += (_, _) => b.Background = Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        if (click != null) b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    public static TextBox Input(double size) => new() { Background = null, BorderThickness = new Thickness(0), Foreground = Fg, CaretBrush = Fg, FontFamily = Text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };

    public static StackPanel Row(params UIElement[] items)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var i in items) s.Children.Add(i);
        return s;
    }
}

/// <summary>Ilha de vidro: fundo desfocado, tom escuro, borda e sombra.</summary>
sealed class Island : Grid
{
    readonly ImageBrush frost;
    public ImageSource Frost { set => frost.ImageSource = value; }
    readonly Size area;
    readonly UIElement root;

    public Island(UIElement content, ImageSource blurred, Size area, UIElement root, double height, Thickness pad)
    {
        this.area = area; this.root = root;
        Height = height;
        var r = new CornerRadius(15);
        frost = new ImageBrush(blurred) { ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        Children.Add(new Border { CornerRadius = r, Background = Look.B(8, 9, 14), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = .38 } });
        Children.Add(new Border { CornerRadius = r, Background = frost });
        Children.Add(new Border { CornerRadius = r, Background = new LinearGradientBrush(Color.FromArgb(150, 34, 36, 50), Color.FromArgb(185, 16, 17, 26), 90) });
        Children.Add(new Border { CornerRadius = r, BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(95, 255, 255, 255), Color.FromArgb(24, 255, 255, 255), 90), Padding = pad, Child = content });
        LayoutUpdated += (_, _) => Align();
    }

    // O vidro mostra o pedaço do papel de parede que está mesmo atrás da ilha.
    void Align()
    {
        if (!IsLoaded && ActualWidth == 0) return;
        try
        {
            var p = TranslatePoint(default, root);
            var v = new Rect(-p.X, -p.Y, area.Width, area.Height);
            if (frost.Viewport != v) frost.Viewport = v;
        }
        catch { }
    }
}

/// <summary>Painel que abre sob a barra e fecha ao clicar fora ou com Esc.</summary>
class Panel : Window
{
    static Panel current; static DateTime closedAt; static object closedOwner;
    readonly object owner;
    protected readonly Border Card;
    bool closing;
    /// <summary>Não fecha ao perder o foco: um arquivo está sendo arrastado para fora.</summary>
    protected bool Hold;
    public static bool IsOpen(object owner) => Equals(current?.owner, owner);

    public Panel(object owner, UIElement content, double width)
    {
        this.owner = owner;
        Title = "Arquipelago painel"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; Topmost = true;
        ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.Height; Width = width + 48;
        Card = new Border
        {
            Child = content, Margin = new Thickness(24, 12, 24, 36), Padding = new Thickness(14), CornerRadius = new CornerRadius(18),
            Background = new LinearGradientBrush(Color.FromArgb(250, 36, 38, 52), Color.FromArgb(252, 22, 23, 33), 90), BorderThickness = new Thickness(1),
            BorderBrush = new LinearGradientBrush(Color.FromArgb(80, 255, 255, 255), Color.FromArgb(24, 255, 255, 255), 90),
            Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 8, Direction = 270, Opacity = .5 },
        };
        Content = Card;
        Deactivated += (_, _) => { if (!Hold) Shut(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Shut(); } };
        SourceInitialized += (_, _) => { var h = new System.Windows.Interop.WindowInteropHelper(this).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80); };
    }

    public void Shut() { if (closing) return; closing = true; closedAt = DateTime.UtcNow; closedOwner = owner; if (current == this) current = null; Close(); }
    /// <summary>Tira o cartão da janela, para desenhá-lo numa imagem.</summary>
    public UIElement Detach() { closing = true; Content = null; return Card; }
    public static void ShutAll() => current?.Shut();

    double floor = double.NaN;
    /// <summary>Abre para cima, com a base em bottom, e continua apoiado ali se o conteúdo crescer.</summary>
    public void OpenUp(double x, double bottom, double min, double max)
    {
        floor = bottom; Card.Margin = new Thickness(24, 30, 24, 8); Opacity = 0;
        SizeChanged += (_, _) => Top = floor - ActualHeight;
        ContentRendered += (_, _) => { Top = floor - ActualHeight; Opacity = 1; };
        Open(x, bottom - 400, min, max);
    }

    /// <summary>Abre centrado em x (unidades do monitor). Clicar de novo no mesmo botão só fecha.</summary>
    public void Open(double x, double y, double min, double max)
    {
        bool same = Equals(current?.owner, owner) || Equals(closedOwner, owner) && (DateTime.UtcNow - closedAt).TotalMilliseconds < 250;
        current?.Shut();
        if (same) { closing = true; Close(); return; }
        current = this;
        Left = Math.Clamp(x - Width / 2, min - 12, Math.Max(min - 12, max - Width + 12)); Top = y;
        Show();
        Activate();
        Native.SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }
}
