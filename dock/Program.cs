using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Arquipelago;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--foto") { Photo(args[1], args.Length > 2 ? double.Parse(args[2]) : -1); return; }

        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar");
        if (args.Contains("--fechar")) { stop.Set(); Thread.Sleep(1200); Taskbar.Restore(); return; } // devolve a barra mesmo se a dock travou
        using var one = new Mutex(true, "Arquipelago.Unico", out bool first);
        if (!first) return;
        stop.Reset();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var apps = new Apps(args.Contains("--teste"));
        bool test = args.Contains("--teste"); // roda fora da tela, sem mexer na barra
        List<DockWindow> Build() => Native.Monitors().Select(m =>
        {
            Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
            return new DockWindow(m.h, m.i.Monitor, dpi / 96.0, apps, test ? 5000 : 0);
        }).ToList();
        var docks = Build();
        // O encerramento do WPF trava depois de um menu com foco; aqui a limpeza é feita e o processo acaba.
        void Quit()
        {
            DockWindow.CloseMenu();
            foreach (var d in docks) d.Close();
            if (!test) Taskbar.Restore();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        DockWindow.Quit = Quit;
        void Refresh() { var list = apps.Refresh(); var front = Native.GetForegroundWindow(); foreach (var d in docks) d.Update(list, front); if (!test) Taskbar.Apply(); }
        Refresh();
        foreach (var d in docks) d.Show();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { if (stop.WaitOne(0)) Quit(); else Refresh(); };
        t.Start();
        // Mudou o papel de parede ou os monitores: refaz tudo.
        var redo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        redo.Tick += (_, _) => { redo.Stop(); foreach (var d in docks) d.Close(); docks = Build(); Refresh(); foreach (var d in docks) d.Show(); };
        void Later() => app.Dispatcher.BeginInvoke(() => { redo.Stop(); redo.Start(); });
        SystemEvents.DisplaySettingsChanged += (_, _) => Later();
        var wall = Glass.Stamp();
        var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        look.Tick += (_, _) => { if (Glass.Stamp() is { } w && w != wall) { wall = w; Later(); } };
        look.Start();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => { if (!test) Taskbar.Restore(); };
        app.SessionEnding += (_, _) => Quit();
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

static class Startup
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool On
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue("Arquipelago") != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Run); if (value) k.SetValue("Arquipelago", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Arquipelago", false); }
    }
}
