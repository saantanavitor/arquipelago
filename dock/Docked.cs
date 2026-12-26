using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Arquipelago;

/// <summary>Janela presa numa borda do monitor, com o espaço dela reservado: a barra embaixo ou o painel ao lado.</summary>
abstract class Docked : Window
{
    protected readonly Native.RECT mon; protected readonly IntPtr monitor; protected readonly double scale; protected readonly int offset;
    protected IntPtr hwnd;
    public IntPtr Monitor => monitor;
    protected abstract int Edge { get; } // 0 esquerda, 3 embaixo
    protected abstract int Thick { get; }

    protected Docked(IntPtr monitor, Native.RECT mon, double scale, int offset)
    {
        this.monitor = monitor; this.mon = mon; this.scale = scale; this.offset = offset;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            Native.SetWindowLong(hwnd, -20, Native.GetWindowLong(hwnd, -20) | 0x8000000 | 0x80);
            Put();
            HwndSource.FromHwnd(hwnd).AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x21) { Tray.Dismiss(hwnd); done = true; return 3; } return IntPtr.Zero; });
            Reserve();
        };
        PreviewMouseDown += (_, _) => Tray.Dismiss(hwnd); // o aviso acima (0x21) nem sempre chega
        Closing += (_, _) => { Leave(); Taskbar.Release(hwnd); };
    }

    protected Native.RECT Spot => Edge == 0
        ? new() { Left = mon.Left, Right = mon.Left + Thick, Top = mon.Top + offset, Bottom = mon.Bottom + offset }
        : new() { Left = mon.Left, Right = mon.Right, Top = mon.Bottom - Thick + offset, Bottom = mon.Bottom + offset };
    protected void Put() { var s = Spot; Native.SetWindowPos(hwnd, new IntPtr(-1), s.Left, s.Top, s.Width, s.Height, 0x10); }
    protected virtual void Leave() { }
    public void Reserve() { if (offset == 0 && hwnd != IntPtr.Zero) Taskbar.Reserve(hwnd, mon, Thick, Edge); }

    // A reserva pode cair (papel de parede ou monitor que muda, Explorer que reinicia). Confere sempre e refaz.
    DateTime lost = DateTime.MaxValue, tried;
    void Watch()
    {
        if (offset != 0 || hwnd == IntPtr.Zero) return;
        var i = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf<Native.MONITORINFOEX>() };
        if (!Native.GetMonitorInfo(monitor, ref i) || (Edge == 0 ? i.Work.Left >= mon.Left + Thick : i.Work.Bottom <= mon.Bottom - Thick)) { lost = DateTime.MaxValue; return; }
        var now = DateTime.UtcNow;
        if (lost == DateTime.MaxValue) lost = now;
        if ((now - lost).TotalMilliseconds < 700 || (now - tried).TotalSeconds < 3) return;
        tried = now;
        Taskbar.Release(hwnd); Reserve(); Tray.Ask();
    }

    /// <summary>Os apps, quando a janela os mostra.</summary>
    public virtual AppRow Row => null;
    public virtual void Update(List<DockApp> list, IntPtr front, List<IntPtr> order)
    {
        Row?.Update(list, front);
        // Vale a janela que está por cima neste monitor, mesmo que você esteja usando o outro.
        var top = order.FirstOrDefault(h => !Native.IsIconic(h) && Native.MonitorFromWindow(h, 2) == monitor);
        bool full = FullScreen(front) || FullScreen(top); if (Row != null) Row.Full = full;
        // Compara com o estado real da janela: seja qual for o motivo de ela ter sumido, ela volta.
        if (hwnd != IntPtr.Zero && Native.IsWindowVisible(hwnd) == full) Native.ShowWindowAsync(hwnd, full ? 0 : 8);
        Watch();
    }

    /// <summary>Papel de parede novo: troca só o vidro, sem refazer a janela.</summary>
    public abstract void Repaint();
    public abstract void Pulse(bool slow);
    public abstract void ShowTray();
    public abstract void ShowTools();

    // Jogo ou vídeo em tela cheia neste monitor.
    bool FullScreen(IntPtr h) => h != IntPtr.Zero && Native.Class(h) is not ("Progman" or "WorkerW") && Native.GetWindowRect(h, out var r)
        && (Native.GetWindowLong(h, -16) & 0xC00000) != 0xC00000
        && r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom;
}
