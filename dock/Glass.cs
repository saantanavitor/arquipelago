using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>
/// Vidro fosco. Atrás da barra há sempre papel de parede, então ele é desfocado uma vez só:
/// nada de capturar a tela, e as bordas ficam lisas.
/// </summary>
static class Glass
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m, [MarshalAs(UnmanagedType.LPWStr)] string f);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string m);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint i);
        uint GetMonitorDevicePathCount();
        Native.RECT GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string m);
    }

    /// <summary>Muda quando o papel de parede de algum monitor muda, inclusive em apresentação de slides. Quem responde é o Explorer: se ele travar, trava quem perguntou. Chamar fora da tela.</summary>
    public static string Stamp()
    {
        IDesktopWallpaper dw = null;
        try
        {
            dw = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")));
            var o = "";
            for (uint i = 0; i < dw.GetMonitorDevicePathCount(); i++)
            {
                string f = dw.GetWallpaper(dw.GetMonitorDevicePathAt(i));
                o += f + (File.Exists(f) ? File.GetLastWriteTimeUtc(f).Ticks : 0);
            }
            return o;
        }
        catch { return null; }
        finally { if (dw != null) Marshal.ReleaseComObject(dw); }
    }

    /// <summary>Papel de parede de um monitor, no tamanho dele (modo "preencher").</summary>
    public static BitmapSource Wallpaper(Native.RECT mon)
    {
        string file = null; IDesktopWallpaper dw = null;
        try
        {
            dw = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")));
            for (uint i = 0; i < dw.GetMonitorDevicePathCount(); i++)
            {
                string id = dw.GetMonitorDevicePathAt(i);
                Native.RECT r;
                try { r = dw.GetMonitorRECT(id); } catch { continue; }
                if (r.Left == mon.Left && r.Top == mon.Top) { file = dw.GetWallpaper(id); break; }
            }
        }
        catch { }
        finally { if (dw != null) Marshal.ReleaseComObject(dw); }
        if (string.IsNullOrEmpty(file) || !File.Exists(file))
            file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        var v = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality);
        using (var d = v.RenderOpen())
        {
            d.DrawRectangle(new SolidColorBrush(Color.FromRgb(28, 30, 40)), null, new Rect(0, 0, mon.Width, mon.Height));
            try
            {
                var bmp = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(file)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                double k = Math.Max(mon.Width / (double)bmp.PixelWidth, mon.Height / (double)bmp.PixelHeight), w = bmp.PixelWidth * k, h = bmp.PixelHeight * k;
                d.DrawImage(bmp, new Rect((mon.Width - w) / 2, (mon.Height - h) / 2, w, h));
            }
            catch { }
        }
        var o = new RenderTargetBitmap(mon.Width, mon.Height, 96, 96, PixelFormats.Pbgra32);
        o.Render(v);
        o.Freeze();
        return o;
    }

    /// <summary>Recorte da base da tela, reduzido, desfocado e com as cores mais vivas.</summary>
    public static BitmapSource Frost(BitmapSource wall, int stripHeight)
    {
        const int K = 6;
        int H = Math.Min(stripHeight, wall.PixelHeight);
        var strip = new CroppedBitmap(wall, new Int32Rect(0, wall.PixelHeight - H, wall.PixelWidth, H));
        var small = new FormatConvertedBitmap(new TransformedBitmap(strip, new ScaleTransform(1.0 / K, 1.0 / K)), PixelFormats.Bgr32, null, 0);
        int w = small.PixelWidth, h = small.PixelHeight;
        var p = new byte[w * h * 4];
        small.CopyPixels(p, w * 4, 0);
        for (int pass = 0; pass < 3; pass++) { Blur(p, w, h, 4, w, h, 4); Blur(p, h, w, w * 4, w, h, 4); }
        for (int i = 0; i < p.Length; i += 4)
        {
            double g = .114 * p[i] + .587 * p[i + 1] + .299 * p[i + 2];
            for (int c = 0; c < 3; c++) p[i + c] = (byte)Math.Clamp(g + (p[i + c] - g) * 1.7 + 6, 0, 255);
            p[i + 3] = 255;
        }
        var o = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, p, w * 4);
        o.Freeze();
        return o;
    }

    // Média móvel ao longo de uma direção (len pixels separados por step).
    static void Blur(byte[] p, int len, int lines, int step, int w, int h, int r)
    {
        int lineStep = step == 4 ? w * 4 : 4;
        var tmp = new byte[len * 3];
        for (int y = 0; y < lines; y++)
        {
            int o = y * lineStep;
            for (int c = 0; c < 3; c++)
            {
                int sum = 0;
                for (int k = -r; k <= r; k++) sum += p[o + Math.Clamp(k, 0, len - 1) * step + c];
                for (int x = 0; x < len; x++)
                {
                    tmp[x * 3 + c] = (byte)(sum / (2 * r + 1));
                    sum += p[o + Math.Min(x + r + 1, len - 1) * step + c] - p[o + Math.Max(x - r, 0) * step + c];
                }
            }
            for (int x = 0; x < len; x++) for (int c = 0; c < 3; c++) p[o + x * step + c] = tmp[x * 3 + c];
        }
    }
}
