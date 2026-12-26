using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Arquipelago;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--foto") { Photo(args[1], args.Length > 2 ? double.Parse(args[2]) : -1); return; }

        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar");
        if (args.Contains("--fechar")) { stop.Set(); return; }
        using var one = new Mutex(true, "Arquipelago.Unico", out bool first);
        if (!first) return;
        stop.Reset();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var apps = new Apps(args.Contains("--teste"));
        var docks = Native.Monitors().Select(m =>
        {
            Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
            return new DockWindow(m.i.Monitor, dpi / 96.0, apps, args.Contains("--teste") ? 5000 : 0); // --teste: roda fora da tela
        }).ToList();
        void Refresh() { var list = apps.Refresh(); var front = Native.GetForegroundWindow(); foreach (var d in docks) d.Update(list, front); }
        Refresh();
        foreach (var d in docks) d.Show();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { if (stop.WaitOne(0)) app.Shutdown(); else Refresh(); };
        t.Start();
        app.Run();
    }

    // Desenha a dock de verdade sobre o papel de parede, sem abrir nada na tela.
    static void Photo(string file, double mouse)
    {
        var mon = Native.Monitors().First(m => (m.i.Flags & 1) != 0).i.Monitor;
        var wall = Glass.Wallpaper(mon);
        var view = new DockView(mon.Width, DockWindow.H, Glass.Frost(wall, (int)DockWindow.H));
        view.SetApps(new Apps(true).Refresh(), Native.GetForegroundWindow());
        if (mouse >= 0) view.MouseAt(mouse);
        view.Settle();
        view.Measure(new Size(mon.Width, DockWindow.H)); view.Arrange(new Rect(0, 0, mon.Width, DockWindow.H)); view.UpdateLayout();
        view.Settle(); view.UpdateLayout();
        var dock = new RenderTargetBitmap(mon.Width, (int)DockWindow.H, 96, 96, PixelFormats.Pbgra32);
        dock.Render(view);
        var v = new DrawingVisual();
        using (var d = v.RenderOpen()) { d.DrawImage(wall, new Rect(0, 0, mon.Width, mon.Height)); d.DrawImage(dock, new Rect(0, mon.Height - DockWindow.H, mon.Width, DockWindow.H)); }
        var o = new RenderTargetBitmap(mon.Width, mon.Height, 96, 96, PixelFormats.Pbgra32);
        o.Render(v);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(o));
        using var f = File.Create(file); enc.Save(f);
    }
}
