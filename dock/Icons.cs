using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Deixa todos os ícones com a mesma forma: quem não é um bloco ganha um.</summary>
static class Icons
{
    const int N = 128; // o maior aparece com uns 86 pontos, numa tela a 150%
    const double U = N / 192.0;

    // Lembrados enquanto alguém os usa: trocar de aba ou abrir um jogo não relê tudo do disco.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, WeakReference<BitmapSource>> seen = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Programas mudaram: os ícones são lidos de novo.</summary>
    public static void Forget() => seen.Clear();

    /// <summary>Quadrado de cantos contínuos, como nos ícones do Mac.</summary>
    public static Geometry Squircle(double size)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            double r = size / 2;
            Point P(double t)
            {
                double x = Math.Cos(t), y = Math.Sin(t), e = 2 / 5.0;
                return new(r + r * Math.Sign(x) * Math.Pow(Math.Abs(x), e), r + r * Math.Sign(y) * Math.Pow(Math.Abs(y), e));
            }
            c.BeginFigure(P(0), true, true);
            for (int i = 1; i < 240; i++) c.LineTo(P(i * Math.PI / 120), true, true);
        }
        g.Freeze();
        return g;
    }

    public static BitmapSource Load(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (seen.TryGetValue(path, out var w) && w.TryGetTarget(out var had)) return had;
        try
        {
            // Programa sem ícone grande: o Windows devolve um pequeno dentro de uma moldura quase vazia.
            var i = Tile(Raw(path, 256), .2) ?? Tile(Raw(path, 48), 0);
            if (i != null) { if (seen.Count > 300) foreach (var k in seen.Where(k => !k.Value.TryGetTarget(out _)).ToList()) seen.TryRemove(k.Key, out _); seen[path] = new(i); }
            return i;
        }
        catch { return null; }
    }

    static BitmapSource Raw(string path, int size)
    {
        var iid = typeof(Native.IShellItemImageFactory).GUID;
        if (Native.SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var o) != 0) return null;
        try
        {
            // Só o ícone, sem miniatura; aceita imagem maior que o pedido.
            if (((Native.IShellItemImageFactory)o).GetImage(new Native.SIZE { cx = size, cy = size }, 4 | 1, out var hbmp) != 0) return null;
            try
            {
                Native.GetObject(hbmp, Marshal.SizeOf<Native.BITMAP>(), out var b);
                int h = Math.Abs(b.h), stride = b.w * 4;
                var px = new byte[stride * h];
                var bi = new Native.BITMAPINFOHEADER { size = 40, w = b.w, h = -h, planes = 1, bpp = 32 };
                IntPtr dc = Native.GetDC(IntPtr.Zero);
                Native.GetDIBits(dc, hbmp, 0, h, px, ref bi, 0);
                Native.ReleaseDC(IntPtr.Zero, dc);
                var s = BitmapSource.Create(b.w, h, 96, 96, PixelFormats.Pbgra32, null, px, stride);
                s.Freeze();
                return s;
            }
            finally { Native.DeleteObject(hbmp); }
        }
        finally { Marshal.ReleaseComObject(o); }
    }

    static BitmapSource Tile(BitmapSource src, double minFill)
    {
        if (src == null) return null;
        int w = src.PixelWidth, h = src.PixelHeight;
        var px = new byte[w * h * 4];
        src.CopyPixels(px, w * 4, 0);
        int l = w, t = h, r = -1, b = -1; long solid = 0; double lum = 0, alpha = 0;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4, a = px[i + 3];
                if (a < 24) continue;
                if (x < l) l = x; if (x > r) r = x; if (y < t) t = y; if (y > b) b = y;
                if (a > 200) solid++;
                lum += .114 * px[i] + .587 * px[i + 1] + .299 * px[i + 2]; alpha += a;
            }
        if (r < l) return null;
        int bw = r - l + 1, bh = b - t + 1;
        double fill = solid / (double)(bw * bh), aspect = bw / (double)bh;
        if (fill < minFill) return null;
        lum /= alpha; // 0 a 1
        var crop = new CroppedBitmap(src, new Int32Rect(l, t, bw, bh));
        bool block = fill > .86 && aspect is > .93 and < 1.07;

        var shape = Squircle(N);
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            d.PushClip(shape);
            if (block) d.DrawImage(crop, new Rect(-1, -1, N + 2, N + 2));
            else
            {
                Color At(double ax, double ay) { int i = ((t + (int)(ay * (bh - 1))) * w + l + (int)(ax * (bw - 1))) * 4; return Color.FromRgb(px[i + 2], px[i + 1], px[i]); }
                double Far(Color a, Color z) => Math.Abs(a.R - z.R) + Math.Abs(a.G - z.G) + Math.Abs(a.B - z.B);
                Color top = At(.5, .05), bottom = At(.5, .95), lt = At(.05, .5), rt = At(.95, .5);
                bool disc = fill is > .70 and < .83 && aspect is > .97 and < 1.03 && Far(lt, rt) < 60
                    && Math.Max(top.R, Math.Max(top.G, top.B)) - Math.Min(top.R, Math.Min(top.G, top.B)) > 25;
                // Ícone redondo: o bloco continua a cor da borda dele. Senão, bloco claro ou escuro, o que contrastar.
                var (c1, c2) = disc ? (top, bottom) : lum < .42 ? (Color.FromRgb(250, 251, 253), Color.FromRgb(214, 219, 230)) : (Color.FromRgb(62, 66, 82), Color.FromRgb(30, 32, 43));
                d.DrawRectangle(new LinearGradientBrush(c1, c2, 90), null, new Rect(0, 0, N, N));
                double k = N * (disc ? 1.05 : .72) / Math.Max(bw, bh);
                d.DrawImage(crop, new Rect((N - bw * k) / 2, (N - bh * k) / 2, bw * k, bh * k));
            }
            // Fio de luz em cima, para dar volume.
            d.DrawGeometry(null, new Pen(new LinearGradientBrush(Color.FromArgb(120, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), 90), 5 * U), shape);
            d.Pop();
        }
        return Bake(v);
    }

    static BitmapSource launcher;
    public static BitmapSource Launcher() => launcher ??= DrawLauncher();
    static BitmapSource DrawLauncher()
    {
        var shape = Squircle(N);
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.PushClip(shape);
            d.DrawRectangle(new LinearGradientBrush(Color.FromRgb(118, 132, 255), Color.FromRgb(88, 70, 214), 60), null, new Rect(0, 0, N, N));
            for (int i = 0; i < 9; i++)
                d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)), null,
                    new Rect(N * .26 + i % 3 * N * .18, N * .26 + i / 3 * N * .18, N * .12, N * .12), 6 * U, 6 * U);
            d.DrawGeometry(null, new Pen(new LinearGradientBrush(Color.FromArgb(130, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), 90), 5 * U), shape);
            d.Pop();
        }
        return Bake(v);
    }

    static BitmapSource Bake(Visual v)
    {
        var o = new RenderTargetBitmap(N, N, 96, 96, PixelFormats.Pbgra32);
        o.Render(v);
        o.Freeze();
        return o;
    }
}
