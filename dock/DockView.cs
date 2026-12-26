using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Arquipelago;

/// <summary>Desenho e movimento da dock. Não sabe nada de janelas do Windows.</summary>
sealed class DockView : Canvas
{
    public const double Base = 46, Gap = 9, PadX = 11, GlassH = 64, Bottom = 9, Grow = .42, Reach = 150, Radius = 21;

    public sealed class Item
    {
        public DockApp App; public string Label; public bool Launcher, Bin;
        public Image Img; public StackPanel Dots; public double DotW = 4;
        public double Appear, Size, X, Bounce = -1; public bool Leaving, Active;
        public bool Separated => Bin;
    }

    public readonly List<Item> Items = new();
    readonly Border shadow, frost, tint, solid, rim, tip;
    readonly Rectangle sep;
    readonly TextBlock tipText;
    readonly ImageBrush frostBrush;
    readonly double screenW;
    double mouse = double.NaN, lastMouse, zoom, tipAlpha;
    bool covering, quiet;
    TimeSpan last;
    bool ticking;
    public Item Hover { get; private set; }

    public DockView(double width, double height, BitmapSource frostImage)
    {
        Width = width; Height = height; screenW = width;
        Background = Brushes.Transparent; // sem isto o mouse não chega; fora do desenho, o Windows passa o clique adiante
        Border Layer(Brush b) => new() { CornerRadius = new CornerRadius(Radius), Background = b, IsHitTestVisible = false };
        shadow = Layer(new SolidColorBrush(Color.FromRgb(8, 9, 14)));
        shadow.Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 7, Direction = 270, Opacity = .5, Color = Colors.Black };
        frostBrush = new ImageBrush(frostImage) { ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
        frost = Layer(frostBrush);
        tint = Layer(new LinearGradientBrush(Color.FromArgb(120, 34, 36, 50), Color.FromArgb(160, 16, 17, 26), 90));
        solid = Layer(Look.B(26, 27, 38)); solid.Opacity = 0;
        rim = Layer(null);
        rim.BorderThickness = new Thickness(1);
        rim.BorderBrush = new LinearGradientBrush(Color.FromArgb(105, 255, 255, 255), Color.FromArgb(26, 255, 255, 255), 90);
        sep = new Rectangle { Width = 1, Height = 34, Fill = new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), IsHitTestVisible = false };
        tipText = new TextBlock { Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 13, FontWeight = FontWeights.SemiBold };
        tip = new Border
        {
            Child = tipText, Padding = new Thickness(11, 5, 11, 6), CornerRadius = new CornerRadius(9), Opacity = 0, IsHitTestVisible = false,
            Background = new SolidColorBrush(Color.FromArgb(235, 30, 32, 43)), BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255)),
            Effect = new DropShadowEffect { BlurRadius = 12, ShadowDepth = 3, Direction = 270, Opacity = .4 },
        };
        foreach (var e in new UIElement[] { shadow, frost, tint, solid, rim, sep, tip }) Children.Add(e);
        SetZIndex(tip, 100);
        Add(new Item { Launcher = true, Label = "Iniciar" }, Icons.Launcher(), 0);
        Add(new Item { Bin = true, Label = "Lixeira" }, Icons.Load("shell:RecycleBinFolder"), 1);
    }

    void Add(Item it, BitmapSource icon, int at)
    {
        it.Img = new Image { Source = icon, Stretch = Stretch.Fill, IsHitTestVisible = false };
        RenderOptions.SetBitmapScalingMode(it.Img, BitmapScalingMode.HighQuality);
        it.Dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 4, IsHitTestVisible = false, Opacity = 0 };
        Children.Add(it.Img); Children.Add(it.Dots);
        Items.Insert(at, it);
    }

    public void SetApps(List<DockApp> apps, IntPtr foreground)
    {
        foreach (var it in Items.Where(i => i.App != null)) it.Leaving = !apps.Contains(it.App);
        for (int n = 0; n < apps.Count; n++)
        {
            var a = apps[n];
            var it = Items.FirstOrDefault(i => i.App == a);
            if (it == null) Add(it = new Item { App = a, Label = a.Name }, a.Icon ?? Icons.Launcher(), Items.Count - 1);
            it.Active = a.Windows.Contains(foreground);
        }
        // Fixados e abertos na ordem pedida; quem está saindo fica onde estava.
        var ordered = Items.Where(i => i.App != null && !i.Leaving).OrderBy(i => apps.IndexOf(i.App)).ToList();
        int k = 0;
        for (int i = 0; i < Items.Count; i++) if (Items[i].App != null && !Items[i].Leaving) Items[i] = ordered[k++];
        Wake();
    }

    public void MouseAt(double? x) { mouse = x ?? double.NaN; if (x != null) lastMouse = x.Value; Wake(); }
    public ImageSource Frost { set => frostBrush.ImageSource = value; }
    /// <summary>Há uma janela por baixo: o vidro vira um fundo sólido, porque ali não é mais papel de parede.</summary>
    public bool Covering { set { if (covering != value) { covering = value; Wake(); } } }
    /// <summary>Esconde o nome do app enquanto a prévia está aberta.</summary>
    public bool Quiet { set { if (quiet != value) { quiet = value; Wake(); } } }
    public void StartBounce(Item it) { it.Bounce = 0; Wake(); }

    void Wake() { if (ticking) return; ticking = true; last = TimeSpan.Zero; CompositionTarget.Rendering += Tick; }

    void Tick(object s, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == last) return;
        double dt = last == TimeSpan.Zero ? 1 / 60.0 : Math.Min(.05, (now - last).TotalSeconds);
        last = now;
        if (Step(dt)) return;
        CompositionTarget.Rendering -= Tick; // parada, a dock não gasta nada
        ticking = false;
    }

    /// <summary>Leva a animação ao fim de uma vez (para fotos e testes).</summary>
    public void Settle() { for (int i = 0; i < 600 && Step(1 / 60.0); i++) { } }

    bool Step(double dt)
    {
        bool busy = false;
        double Toward(double v, double to, double speed)
        {
            double n = v + (to - v) * (1 - Math.Exp(-speed * dt));
            if (Math.Abs(to - n) < .002) return to;
            busy = true;
            return n;
        }
        bool over = !double.IsNaN(mouse);
        zoom = Toward(zoom, over ? 1 : 0, 16);
        solid.Opacity = Toward(solid.Opacity, covering ? .93 : 0, 12);
        foreach (var it in Items.ToList())
        {
            it.Appear = Toward(it.Appear, it.Leaving ? 0 : 1, 12);
            if (it.Leaving && it.Appear == 0) { Children.Remove(it.Img); Children.Remove(it.Dots); Items.Remove(it); }
            if (it.Bounce >= 0)
            {
                // Pula até a janela abrir, sempre terminando no chão.
                double b0 = Math.Floor(it.Bounce); it.Bounce += dt * 1.7; busy = true;
                if (Math.Floor(it.Bounce) > b0 && (it.App?.Windows.Count > 0 || it.Bounce >= 4)) it.Bounce = -1;
            }
        }

        double SepW(Item i) => i.Separated ? Gap + 1 : 0;
        double baseW = Items.Sum(i => (Base + Gap) * i.Appear + SepW(i)) - Gap;
        double left0 = (screenW - baseW) / 2, x0 = left0, total = 0, before = 0;
        foreach (var it in Items)
        {
            x0 += SepW(it);
            double c = x0 + Base * it.Appear / 2, d = Math.Abs(lastMouse - c) / Reach;
            double f = d >= 1 ? 0 : Math.Pow(Math.Cos(d * Math.PI / 2), 2);
            it.Size = Base * (1 + Grow * zoom * f);
            // Quanto a dock cresceu à esquerda do mouse: o ícone sob o cursor não foge dele.
            double grown = (it.Size - Base) * it.Appear, part = Math.Clamp((lastMouse - (c - Base / 2)) / Base, 0, 1);
            total += grown; before += grown * part;
            x0 += (Base + Gap) * it.Appear;
        }
        double left = left0 - before, x = left, floor = Height - Bottom - (GlassH - Base) / 2 - 1;
        Item hover = null; double near = double.MaxValue;
        foreach (var it in Items)
        {
            if (it.Separated) { SetLeft(sep, x); SetTop(sep, Height - Bottom - GlassH / 2 - sep.Height / 2); x += SepW(it); }
            it.X = x;
            double size = it.Size * Math.Max(.01, it.Appear), hop = it.Bounce < 0 ? 0 : Math.Abs(Math.Sin(it.Bounce * Math.PI)) * 20 * Math.Pow(.72, Math.Floor(it.Bounce));
            it.Img.Width = it.Img.Height = size;
            it.Img.Opacity = it.Appear;
            SetLeft(it.Img, x); SetTop(it.Img, floor - size - hop);
            bool run = it.App?.Windows.Count > 0;
            // Um ponto por janela aberta, até quatro; o primeiro se alonga no app em uso.
            int dots = Math.Clamp(it.App?.Windows.Count ?? 0, 1, 4);
            if (run || it.Dots.Children.Count == 0)
            {
                while (it.Dots.Children.Count > dots) it.Dots.Children.RemoveAt(it.Dots.Children.Count - 1);
                while (it.Dots.Children.Count < dots) it.Dots.Children.Add(new Border { Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Background = Brushes.White, Margin = new Thickness(it.Dots.Children.Count == 0 ? 0 : 3, 0, 0, 0) });
            }
            it.DotW = Toward(it.DotW, it.Active ? 12 : 4, 18);
            ((Border)it.Dots.Children[0]).Width = it.DotW;
            it.Dots.Opacity = Toward(it.Dots.Opacity, run ? (it.Active ? 1 : .65) : 0, 14);
            SetLeft(it.Dots, x + (size - it.DotW - (it.Dots.Children.Count - 1) * 7) / 2); SetTop(it.Dots, floor + 3.5);
            double away = Math.Abs(mouse - (x + size / 2)) - size / 2; // o ícone mais próximo, até na beirada
            if (over && !it.Leaving && away < near) { near = away; hover = it; }
            x += size + Gap * it.Appear;
        }
        Hover = hover;

        double gl = left - PadX, gw = baseW + total + 2 * PadX, gt = Height - Bottom - GlassH;
        foreach (var b in new[] { shadow, frost, tint, solid, rim }) { SetLeft(b, gl); SetTop(b, gt); b.Width = gw; b.Height = GlassH; }
        frostBrush.Viewport = new Rect(-gl, -gt, Width, Height);
        GlassRect = new Rect(gl, gt, gw, GlassH);

        tipAlpha = Toward(tipAlpha, hover != null && !quiet ? 1 : 0, 20);
        tip.Opacity = tipAlpha;
        if (hover != null)
        {
            if (tipText.Text != hover.Label) tipText.Text = hover.Label;
            tip.Measure(new Size(400, 60));
            SetLeft(tip, Math.Round(hover.X + hover.Size / 2 - tip.DesiredSize.Width / 2));
            SetTop(tip, Math.Round(floor - Base * (1 + Grow) - tip.DesiredSize.Height - 10));
        }
        return busy;
    }

    public Rect GlassRect { get; private set; }
    /// <summary>Área que responde ao mouse: o vidro e, com ele ampliado, os ícones que passam dele.</summary>
    public bool Hits(Point p) => p.X >= GlassRect.Left && p.X <= GlassRect.Right && p.Y >= GlassRect.Top - (zoom > 0 ? Base * Grow : 0);
}
