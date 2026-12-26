using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using global::Windows.Graphics.Imaging;
using global::Windows.Media.Ocr;

namespace Arquipelago;

/// <summary>Copia texto de qualquer pedaço da tela. O reconhecimento é o do próprio Windows, feito no PC.</summary>
static class Grab
{
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);

    static Window open;

    public static void Start()
    {
        if (open != null) return;
        Panel.ShutAll();
        // Um instante para a busca sumir da tela antes da foto.
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        t.Tick += (_, _) => { t.Stop(); Show(); };
        t.Start();
    }

    static BitmapSource Shot(Native.RECT r)
    {
        IntPtr screen = Native.GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), bmp = CreateCompatibleBitmap(screen, r.Width, r.Height), old = SelectObject(dc, bmp);
        try
        {
            BitBlt(dc, 0, 0, r.Width, r.Height, screen, r.Left, r.Top, 0x40CC0020);
            SelectObject(dc, old);
            var s = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); s.Freeze();
            return s;
        }
        finally { DeleteDC(dc); Native.DeleteObject(bmp); Native.ReleaseDC(IntPtr.Zero, screen); }
    }

    static void Show()
    {
        if (open != null) return;
        var (_, r, k) = Tools.Here();
        var view = new GrabView(Shot(r));
        var w = open = new Window { Title = "Arquipelago texto", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Background = Brushes.Black, Content = view, Cursor = Cursors.Cross, WindowStartupLocation = WindowStartupLocation.Manual, Left = r.Left / k, Top = r.Top / k, Width = r.Width / k, Height = r.Height / k };
        w.SourceInitialized += (_, _) => { var h = new WindowInteropHelper(w).Handle; Native.SetWindowLong(h, -20, Native.GetWindowLong(h, -20) | 0x80); Native.SetWindowPos(h, new IntPtr(-1), r.Left, r.Top, r.Width, r.Height, 0); };
        w.Closing += (_, _) => open = null; // antes de fechar: perder o foco no meio não pode fechar de novo
        w.Deactivated += (_, _) => { if (open == w) w.Close(); };
        w.PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); };
        w.MouseRightButtonUp += (_, _) => w.Close();
        view.Done = async part =>
        {
            w.Close();
            if (part == null) return;
            string text = null;
            try { text = await Read(part); } catch { }
            if (text == null) Toast.Say("O Windows não tem o leitor de texto instalado", "\uE783");
            else if (text.Length == 0) Toast.Say("Não achei texto nesse pedaço", "\uE783");
            else
            {
                bool ok = true; try { Clipboard.SetText(text); } catch { ok = false; }
                Toast.Say(ok ? "Copiado: " + text.Replace("\r\n", " ") : "Não deu para copiar. Tente de novo", "\uE8C6");
            }
        };
        w.Show(); w.Activate(); Native.SetForegroundWindow(new WindowInteropHelper(w).Handle);
    }

    /// <summary>Nulo quando o Windows não tem leitor instalado.</summary>
    public static async Task<string> Read(BitmapSource s)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages() ?? (OcrEngine.AvailableRecognizerLanguages.Count > 0 ? OcrEngine.TryCreateFromLanguage(OcrEngine.AvailableRecognizerLanguages[0]) : null);
        if (engine == null) return null;
        // Letra pequena de tela é lida melhor ampliada.
        double max = OcrEngine.MaxImageDimension, k = Math.Min(Math.Max(s.PixelWidth, s.PixelHeight) < 1400 ? 2.5 : 1.5, max / Math.Max(s.PixelWidth, s.PixelHeight));
        var big = new FormatConvertedBitmap(new TransformedBitmap(s, new ScaleTransform(k, k)), PixelFormats.Bgra32, null, 0);
        var px = new byte[big.PixelWidth * 4 * big.PixelHeight]; big.CopyPixels(px, big.PixelWidth * 4, 0);
        for (int i = 3; i < px.Length; i += 4) px[i] = 255;
        using var soft = SoftwareBitmap.CreateCopyFromBuffer(px.AsBuffer(), BitmapPixelFormat.Bgra8, big.PixelWidth, big.PixelHeight, BitmapAlphaMode.Premultiplied);
        var r = await engine.RecognizeAsync(soft);
        return string.Join("\r\n", r.Lines.Select(l => l.Text)).Trim();
    }
}

/// <summary>Foto da tela escurecida, com o pedaço escolhido em destaque.</summary>
sealed class GrabView : Grid
{
    readonly BitmapSource shot;
    readonly System.Windows.Shapes.Path dim = new() { Fill = Look.B(6, 7, 14, 130) };
    readonly Border frame = new() { BorderBrush = Look.Accent, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(4), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Visibility = Visibility.Collapsed };
    readonly UIElement tip;
    Point from; Rect sel;
    public Action<BitmapSource> Done = _ => { };

    public GrabView(BitmapSource shot)
    {
        this.shot = shot;
        Children.Add(new Image { Source = shot, Stretch = Stretch.Fill }); Children.Add(dim); Children.Add(frame);
        tip = Toast.View("Arraste sobre o texto que você quer copiar. Esc cancela", "\uE8C6"); ((FrameworkElement)tip).HorizontalAlignment = HorizontalAlignment.Center; ((FrameworkElement)tip).VerticalAlignment = VerticalAlignment.Top; tip.IsHitTestVisible = false;
        Children.Add(tip);
        SizeChanged += (_, _) => Select(sel);
        MouseLeftButtonDown += (_, e) => { from = e.GetPosition(this); CaptureMouse(); };
        MouseMove += (_, e) => { if (IsMouseCaptured) Select(new Rect(from, e.GetPosition(this))); };
        MouseLeftButtonUp += (_, _) => { if (!IsMouseCaptured) return; ReleaseMouseCapture(); Done(Part()); };
    }

    public void Select(Rect r)
    {
        sel = r;
        var all = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        dim.Data = r.Width > 0 ? new CombinedGeometry(GeometryCombineMode.Exclude, all, new RectangleGeometry(r)) : all;
        frame.Visibility = r.Width > 0 ? Visibility.Visible : Visibility.Collapsed;
        frame.Margin = new Thickness(r.X - 2, r.Y - 2, 0, 0); frame.Width = r.Width + 4; frame.Height = r.Height + 4;
    }

    public BitmapSource Part()
    {
        double kx = shot.PixelWidth / ActualWidth, ky = shot.PixelHeight / ActualHeight;
        int x = Math.Clamp((int)(sel.X * kx), 0, shot.PixelWidth - 1), y = Math.Clamp((int)(sel.Y * ky), 0, shot.PixelHeight - 1);
        int w = Math.Min((int)(sel.Width * kx), shot.PixelWidth - x), h = Math.Min((int)(sel.Height * ky), shot.PixelHeight - y);
        return w < 6 || h < 6 ? null : new CroppedBitmap(shot, new Int32Rect(x, y, w, h));
    }
}
