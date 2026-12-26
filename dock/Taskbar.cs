using System.Runtime.InteropServices;

namespace Arquipelago;

/// <summary>Esconde a barra do Windows enquanto a dock está aberta. Nada é alterado nela: só some e volta.</summary>
static class Taskbar
{
    [StructLayout(LayoutKind.Sequential)] struct APPBARDATA { public int cbSize; public IntPtr hWnd; public int msg, edge; public Native.RECT rc; public IntPtr lParam; }
    [DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(int m, ref APPBARDATA d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);

    public static readonly int Created = RegisterWindowMessage("TaskbarCreated"); // o Explorer reiniciou
    public static bool Hidden = true;

    // Só as do Explorer: outros programas criam janelas com o mesmo nome.
    public static IEnumerable<IntPtr> Bars()
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
            for (IntPtr h = IntPtr.Zero; (h = FindWindowEx(IntPtr.Zero, h, cls, null)) != IntPtr.Zero;)
                if (FindWindowEx(h, IntPtr.Zero, "Windows.UI.Composition.DesktopWindowContentBridge", null) != IntPtr.Zero) yield return h;
    }

    /// <summary>Chamado sempre: o Windows às vezes traz a barra de volta por conta própria.</summary>
    public static void Apply()
    {
        foreach (var h in Bars()) if (Native.IsWindowVisible(h) == Hidden) Native.ShowWindowAsync(h, Hidden ? 0 : 8);
    }

    public static void Restore() { Hidden = false; Apply(); }

    /// <summary>Reserva uma borda da tela (0 esquerda, 3 embaixo): janelas maximizadas não entram nela.</summary>
    public static void Reserve(IntPtr hwnd, Native.RECT mon, int size, int edge) => Tray.Aside(() =>
    {
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = hwnd, msg = 0x8000 + 77 };
        SHAppBarMessage(0, ref d);
        d.edge = edge; d.rc = mon;
        void Cut() { if (edge == 0) d.rc.Right = d.rc.Left + size; else d.rc.Top = d.rc.Bottom - size; }
        Cut();
        SHAppBarMessage(2, ref d);
        Cut();
        SHAppBarMessage(3, ref d);
    });

    public static void Release(IntPtr hwnd) => Tray.Aside(() =>
    {
        var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = hwnd };
        SHAppBarMessage(1, ref d);
    });
}
