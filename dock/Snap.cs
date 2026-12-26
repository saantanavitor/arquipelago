using System.Runtime.InteropServices;

namespace Arquipelago;

/// <summary>Encaixa a janela em uso num pedaço da tela. As ilhas ficam sempre livres.</summary>
static class Snap
{
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out Native.RECT v, int n);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);

    /// <summary>Última janela usada que não é nossa.</summary>
    public static IntPtr Last;
    public static void See(IntPtr front) { if (Ok(front)) Last = front; }
    public static IntPtr Now { get { See(Native.GetForegroundWindow()); return Last; } }

    static bool Ok(IntPtr h)
    {
        if (h == IntPtr.Zero || !Native.IsWindow(h)) return false;
        Native.GetWindowThreadProcessId(h, out int pid);
        return pid != Environment.ProcessId && Native.Class(h) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd");
    }

    static Native.RECT Work(IntPtr h)
    {
        var m = Native.MonitorFromWindow(h, 2);
        return Native.Monitors().First(x => x.h == m).i.Work;
    }

    public static Native.RECT Area(Native.RECT w, string side, double part)
    {
        int n = (int)Math.Round(w.Width * part), x = side == "esquerda" ? w.Left : side == "direita" ? w.Right - n : w.Left + (w.Width - n) / 2;
        return new Native.RECT { Left = x, Top = w.Top, Right = x + n, Bottom = w.Bottom };
    }

    // Janelas do Windows 11 têm uma borda invisível: o que conta é o que se vê.
    public static Native.RECT Seen(IntPtr h) { if (DwmGetWindowAttribute(h, 9, out var r, 16) != 0 || r.Width <= 0) Native.GetWindowRect(h, out r); return r; }

    static bool Sizable(IntPtr h) => (Native.GetWindowLong(h, -16) & 0x40000) != 0;

    static void Put(IntPtr h, Native.RECT to)
    {
        // Duas vezes: ao mudar de tela com outra escala, a primeira muda o tamanho das bordas.
        for (int i = 0; i < 2; i++)
        {
            Native.GetWindowRect(h, out var all); var v = Seen(h);
            Native.SetWindowPos(h, IntPtr.Zero, to.Left - (v.Left - all.Left), to.Top - (v.Top - all.Top), to.Width + (all.Width - v.Width), to.Height + (all.Height - v.Height), 0x14);
        }
    }

    public static void Do(IntPtr h, string side, double part)
    {
        if (!Native.IsWindow(h)) return;
        if (!Sizable(h)) { Toast.Say("Essa janela não muda de tamanho", "\uE783"); return; }
        if (Native.IsZoomed(h) || Native.IsIconic(h)) ShowWindow(h, 9);
        Put(h, Area(Work(h), side, part));
    }

    /// <summary>Repetir o atalho alterna entre metade, um terço e dois terços.</summary>
    public static void Cycle(IntPtr h, string side)
    {
        if (!Native.IsWindow(h)) return;
        var parts = new[] { .5, 1 / 3.0, 2 / 3.0 };
        var v = Seen(h); var w = Work(h);
        int at = Native.IsZoomed(h) ? -1 : Array.FindIndex(parts, p => { var a = Area(w, side, p); return Math.Abs(a.Left - v.Left) < 8 && Math.Abs(a.Right - v.Right) < 8; });
        Do(h, side, parts[(at + 1) % 3]);
    }

    public static void Max(IntPtr h) { if (Native.IsWindow(h)) Native.ShowWindowAsync(h, Native.IsZoomed(h) ? 9 : 3); }

    public static void Other(IntPtr h)
    {
        var all = Native.Monitors();
        if (!Native.IsWindow(h) || all.Count < 2) return;
        int at = all.FindIndex(m => m.h == Native.MonitorFromWindow(h, 2));
        var a = all[at].i.Work; var b = all[(at + 1) % all.Count].i.Work;
        bool max = Native.IsZoomed(h);
        if (max) ShowWindow(h, 9);
        var v = Seen(h);
        // Mantém a proporção: metade de uma tela vira metade da outra. Tamanho fixo só muda de lugar.
        double kx = Sizable(h) ? (double)b.Width / a.Width : 1, ky = Sizable(h) ? (double)b.Height / a.Height : 1;
        int x = b.Left + (int)((v.Left - a.Left) * kx), y = b.Top + (int)((v.Top - a.Top) * ky), n = (int)(v.Width * kx), g = (int)(v.Height * ky);
        x = Math.Clamp(x, b.Left, Math.Max(b.Left, b.Right - n)); y = Math.Clamp(y, b.Top, Math.Max(b.Top, b.Bottom - g));
        Put(h, new Native.RECT { Left = x, Top = y, Right = x + n, Bottom = y + g });
        if (max) ShowWindow(h, 3);
    }
}
