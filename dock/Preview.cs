using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Arquipelago;

/// <summary>Miniaturas ao vivo das janelas de um app, desenhadas pelo próprio Windows (DWM).</summary>
sealed class Preview : Window
{
    const double Pad = 8, Head = 28, Inner = 8, MaxW = 232, Ratio = 9 / 16.0;
    readonly List<(IntPtr thumb, IntPtr source, double x, double w, double h)> thumbs = new();
    readonly double scale;
    IntPtr hwnd;

    public DockApp App { get; }
    public List<IntPtr> Shown { get; }

    public Preview(DockApp app, double centerX, double bottom, double left, double width, double scale, Action<IntPtr> pick)
    {
        App = app; this.scale = scale;
        Shown = app.Windows.ToList();
        double card = Math.Clamp((width - 40) / Shown.Count, 120, MaxW);
        var fit = Shown.Take((int)((width - 40) / card)).ToList();
        double tw = card - 2 * Inner, th = Math.Round(tw * Ratio);

        Title = "Arquipelago previa"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        Background = Look.B(30, 32, 43); WindowStartupLocation = WindowStartupLocation.Manual;
        Width = fit.Count * card + 2 * Pad; Height = th + Head + Inner + 2 * Pad;
        Left = Math.Clamp(centerX - Width / 2, left + 8, left + width - Width - 8); Top = bottom - Height;

        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(Pad) };
        for (int n = 0; n < fit.Count; n++)
        {
            var h = fit[n];
            var title = Look.Label(Native.Title(h), 12); title.TextTrimming = TextTrimming.CharacterEllipsis; title.Margin = new Thickness(2, 0, 26, 0);
            var x = Look.Button(Look.Glyph("\uE711", 9), () => Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero), new Thickness(6), 6);
            x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Center;
            var head = new Grid { Height = Head, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Inner, 0, Inner - 3, 0) };
            head.Children.Add(title); head.Children.Add(x);
            var box = Look.Button(head, () => pick(h), new Thickness(0), 9);
            box.Width = card; box.Height = th + Head + Inner;
            row.Children.Add(box);
            thumbs.Add((IntPtr.Zero, h, Pad + n * card + Inner, tw, th));
        }
        Content = row;
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80);
            int round = 2, edge = 0x4A4038; // cantos redondos e borda discreta
            DwmSetWindowAttribute(hwnd, 33, ref round, 4); DwmSetWindowAttribute(hwnd, 34, ref edge, 4);
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x21) { done = true; return 3; } return IntPtr.Zero; });
            Link();
        };
        Closed += (_, _) => { foreach (var t in thumbs) if (t.thumb != IntPtr.Zero) DwmUnregisterThumbnail(t.thumb); };
    }

    void Link()
    {
        for (int i = 0; i < thumbs.Count; i++)
        {
            var t = thumbs[i];
            if (DwmRegisterThumbnail(hwnd, t.source, out var id) != 0) continue;
            thumbs[i] = t with { thumb = id };
            DwmQueryThumbnailSourceSize(id, out var s);
            if (s.cx < 1 || s.cy < 1) continue;
            // Inteira dentro do quadro, centralizada.
            double k = Math.Min(t.w / s.cx, t.h / s.cy), w = s.cx * k, h = s.cy * k, x = t.x + (t.w - w) / 2, y = Pad + Head + (t.h - h) / 2;
            var p = new THUMB { flags = 1 | 4 | 8, opacity = 255, visible = 1, dest = new Native.RECT { Left = (int)(x * scale), Top = (int)(y * scale), Right = (int)((x + w) * scale), Bottom = (int)((y + h) * scale) } };
            DwmUpdateThumbnailProperties(id, ref p);
        }
    }

    public int Linked => thumbs.Count(t => t.thumb != IntPtr.Zero);

    public bool UnderMouse
    {
        get { Native.GetCursorPos(out var c); return Native.GetWindowRect(hwnd, out var r) && c.X >= r.Left && c.X < r.Right && c.Y >= r.Top && c.Y < r.Bottom; }
    }

    [StructLayout(LayoutKind.Sequential)] struct THUMB { public int flags; public Native.RECT dest, src; public byte opacity; public int visible, clientOnly; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr id);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out Native.SIZE s);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMB p);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
}
