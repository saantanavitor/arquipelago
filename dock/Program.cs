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

        if (args.Length >= 2 && args[0] == "--foto-barra") { PhotoBar(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--foto-previa") { PhotoPreview(args[1..]); return; }
        if (args.Length >= 2 && args[0] == "--conferir") { Check(args[1]); return; }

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
        List<BarWindow> BuildBars() => Native.Monitors().Select(m =>
        {
            Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
            return new BarWindow(m.h, m.i.Monitor, dpi / 96.0, test ? 5000 : 0);
        }).ToList();
        var bars = BuildBars();
        // O encerramento do WPF trava depois de um menu com foco; aqui a limpeza é feita e o processo acaba.
        void Quit()
        {
            DockWindow.CloseMenu(); Panel.ShutAll();
            foreach (var d in docks) d.Close();
            foreach (var b in bars) b.Close();
            if (!test) Taskbar.Restore();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        DockWindow.Quit = Quit;
        void Refresh() { var list = apps.Refresh(); var front = Native.GetForegroundWindow(); for (int i = 0; i < docks.Count; i++) { docks[i].Update(list, front); if (i < bars.Count) { bars[i].Cover(docks[i].Full); bars[i].Watch(); } } if (!test) Taskbar.Apply(); }
        Refresh();
        foreach (var d in docks) d.Show();
        foreach (var b in bars) b.Show();
        OpenSearch(app, apps, test);
        void Each(Action<BarView> a) => app.Dispatcher.BeginInvoke(() => { foreach (var b in bars) a(b.View); });
        Media.Start();
        Tray.Changed += () => Each(v => v.ShowTray());
        if (!test) Tray.Start(app.Dispatcher); // só pode haver uma bandeja por vez
        int beat = 0;
        var pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        pulse.Tick += (_, _) =>
        {
            bool slow = beat++ % 4 == 0;
            foreach (var b in bars) { b.View.ShowClock(); b.View.ShowVolume(); if (slow) b.View.ShowBattery(); }
        };
        pulse.Start();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { if (stop.WaitOne(0)) Quit(); else Refresh(); };
        t.Start();
        // Mudaram os monitores: refaz tudo.
        var redo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        redo.Tick += (_, _) => { redo.Stop(); Panel.ShutAll(); foreach (var d in docks) d.Close(); foreach (var b in bars) b.Close(); docks = Build(); bars = BuildBars(); Refresh(); foreach (var d in docks) d.Show(); foreach (var b in bars) b.Show(); Tray.Ask(); };
        void Later() => app.Dispatcher.BeginInvoke(() => { redo.Stop(); redo.Start(); });
        SystemEvents.DisplaySettingsChanged += (_, _) => Later();
        var wall = Glass.Stamp();
        var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        look.Tick += (_, _) => { if (Glass.Stamp() is { } w && w != wall) { wall = w; foreach (var d in docks) d.Repaint(); foreach (var b in bars) b.Repaint(); } };
        look.Start();
        // Um erro num painel não pode derrubar a barra e a dock.
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            try { File.AppendAllText(Path.Combine(Apps.Dir, "erros.log"), $"{DateTime.Now:s} {e.Exception}\n"); } catch { }
        };
        AppDomain.CurrentDomain.UnhandledException += (_, _) => { if (!test) Taskbar.Restore(); };
        app.SessionEnding += (_, _) => Quit();
        app.Run();
    }

    // Busca no monitor onde está o mouse, pela lupa ou pela tecla Windows (que vira F24).
    static void OpenSearch(Application app, Apps apps, bool test)
    {
        BarView.Search = () =>
        {
            Native.GetCursorPos(out var c);
            var m = Native.Monitors().OrderByDescending(m => c.X >= m.i.Monitor.Left && c.X < m.i.Monitor.Right && c.Y >= m.i.Monitor.Top && c.Y < m.i.Monitor.Bottom).First();
            Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
            double k = dpi / 96.0; var r = m.i.Monitor;
            new Search(apps.Index).Open((r.Left + r.Right) / 2 / k, (r.Top + r.Height * .18) / k, r.Left / k, r.Right / k);
        };
        if (test) return;
        var src = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Arquipelago atalho") { ParentWindow = new IntPtr(-3) });
        src.AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x312) { done = true; BarView.Search(); } return IntPtr.Zero; });
        // Se outro programa ainda segura a tecla, tenta de novo até ela ficar livre.
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        t.Tick += (_, _) => { if (Native.RegisterHotKey(src.Handle, 1, 0x4000, 0x87)) t.Stop(); };
        if (!Native.RegisterHotKey(src.Handle, 1, 0x4000, 0x87)) t.Start();
        // Sem a troca da tecla Windows, a busca abre com Alt + Espaço.
        using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Keyboard Layout"))
            if (!(k?.GetValue("Scancode Map") is byte[] map && Convert.ToHexString(map).Contains("76005BE0"))) Native.RegisterHotKey(src.Handle, 2, 0x4001, 0x20);
        app.Exit += (_, _) => src.Dispose();
    }

    static BitmapSource Draw(UIElement e, double w, double h)
    {
        e.Measure(new Size(w, h)); var s = new Size(w, double.IsInfinity(h) ? e.DesiredSize.Height : h);
        for (int i = 0; i < 2; i++) { e.Arrange(new Rect(s)); e.UpdateLayout(); }
        var o = new RenderTargetBitmap((int)s.Width, (int)Math.Ceiling(s.Height), 96, 96, PixelFormats.Pbgra32);
        o.Render(e);
        return o;
    }

    // Barra e painéis de verdade sobre o papel de parede, sem abrir nada na tela. Os ícones da bandeja são de exemplo.
    static void PhotoBar(string file)
    {
        var mon = Native.Monitors().First(m => (m.i.Flags & 1) != 0);
        var r = mon.i.Monitor;
        var wall = Glass.Wallpaper(r);
        Media.Start(); Thread.Sleep(1500);
        var apps = new Apps(true);
        foreach (var a in apps.Refresh().Where(a => a.Icon != null).Take(6)) Tray.Icons.Add(new TrayIcon { Hwnd = (uint)Tray.Icons.Count, Exe = a.Key, Image = a.Icon, Pinned = Tray.Icons.Count < 1 });
        var bar = Draw(new BarView(r.Width, Glass.Frost(wall, (int)BarView.H, true), mon.h), r.Width, BarView.H);
        var cards = new (Panel p, double x, double y)[]
        {
            (new Panel("a", new Calendar(), 292), r.Width - 700, BarView.Line), (new Panel("b", new ControlPanel(), 320), r.Width - 356, BarView.Line),
        };
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawImage(wall, new Rect(0, 0, r.Width, r.Height));
            d.DrawImage(bar, new Rect(0, 0, r.Width, BarView.H));
            foreach (var (p, x, y) in cards) { var i = Draw(p.Detach(), p.Width, double.PositiveInfinity); d.DrawImage(i, new Rect(x, y, i.PixelWidth, i.PixelHeight)); }
        }
        var o = new RenderTargetBitmap(r.Width, r.Height, 96, 96, PixelFormats.Pbgra32);
        o.Render(v);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(o));
        using (var f = File.Create(file)) enc.Save(f);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    // Mostra por um instante, sem tirar o foco, a prévia das janelas indicadas.
    static void PhotoPreview(string[] handles)
    {
        var r = Native.Monitors().OrderBy(m => m.i.Monitor.Left).Last().i.Monitor;
        var p = new Preview(new DockApp { Windows = handles.Select(h => (IntPtr)long.Parse(h)).ToList() }, r.Left + r.Width / 2, r.Bottom - 100, r.Left, r.Width, 1, _ => { });
        p.Show();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; t.Tick += (_, _) => System.Diagnostics.Process.GetCurrentProcess().Kill(); t.Start();
        Dispatcher.Run();
    }

    // Conferência automática das partes que não dependem da tela.
    static void Check(string file)
    {
        var o = new List<string>();
        void Is(string what, object got, object want) => o.Add($"{(Equals(got, want) ? "ok   " : "FALHA")} {what}: {got}{(Equals(got, want) ? "" : $" (esperado {want})")}");
        void Sum(string s, double want) => Is(s, Calc.Try(s, out double v) ? Math.Round(v, 6) : double.NaN, want);
        Sum("2+3*4", 14); Sum("(2+3)*4", 20); Sum("1.500,50*2", 3001); Sum("200+10%", 220); Sum("50*10%", 5); Sum("2^3^2", 512); Sum("-2^2", -4); Sum("10/4", 2.5); Sum("7-10", -3); Sum("200-5*10%", 199.5);
        foreach (var s in new[] { "2026-12-25", "brave", "10", "-5", "1/0", "(2", "2+", "" }) Is($"\"{s}\" não é conta", Calc.Try(s, out _), s == "2026-12-25");
        Is("Carnaval 2027", Calendar.Holidays(2027).First(h => h.Value == "Carnaval").Key.ToString("dd/MM"), "09/02");
        Is("Corpus Christi 2026", Calendar.Holidays(2026).First(h => h.Value == "Corpus Christi").Key.ToString("dd/MM"), "04/06");
        var search = new Search(new Apps(true).Index);
        foreach (var q in new[] { "brave", "calc", "som", "desligar", "fp", "2+2", "configuracoes" }) { search.SetText(q); o.Add($"busca \"{q}\": {string.Join(" | ", search.Titles)}"); }
        o.Add($"som: {Sound.Read()} saídas: {string.Join(" | ", Sound.Outputs().Select(s => s.Name + (s.InUse ? "*" : "")))}");
        Media.Start(); Thread.Sleep(1500);
        o.Add($"música: {(Media.Now == null ? "nenhuma" : "encontrada")} bateria {Stats.Battery()?.ToString() ?? "não tem"}");
        // Painéis abertos de verdade. Rodar numa área de trabalho oculta, para não tirar o foco de ninguém.
        void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        var index = new Apps(true).Index;
        foreach (var (name, make) in new (string, Func<Panel>)[] { ("busca", () => new Search(index)), ("relógio", () => new Panel("r", new Calendar(), 292)), ("controles", () => new Panel("c", new ControlPanel(), 320)) })
            try
            {
                var p = make(); p.Open(960, 40, 0, 1920); Pump(150);
                bool shown = p.IsVisible;
                var again = make(); again.Open(960, 40, 0, 1920); Pump(50);
                bool toggled = !p.IsVisible && !again.IsVisible;
                Pump(300);
                var q = make(); q.Open(960, 40, 0, 1920); Pump(100);
                q.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(q), 0, System.Windows.Input.Key.Escape) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
                Pump(50);
                Is($"painel {name}: abre, fecha no segundo clique, fecha com Esc", (shown, toggled, !q.IsVisible), (true, true, true));
                Pump(300);
            }
            catch (Exception e) { o.Add($"FALHA painel {name}: {e}"); }
        // Dock: presente na área vazia e no navegador; recolhida nos outros programas, voltando com o mouse na borda.
        var scr = Native.Monitors().First(m => (m.i.Flags & 1) != 0); var sr = scr.i.Monitor;
        var fake = new Native.POINT { X = sr.Left + 300, Y = sr.Top + 300 };
        DockWindow.Cursor_ = () => fake;
        var live = new Apps(true); var dw = new DockWindow(scr.h, sr, 1, live); dw.Show();
        void Beat(int ms) { for (int i = 0; i < ms / 100; i++) { dw.Update(live.Refresh(), IntPtr.Zero); Pump(100); } }
        Window Win() { var w = new Window { Title = "programa", Width = sr.Width, Height = sr.Height - 40, Left = sr.Left, Top = sr.Top + 40, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false }; w.Show(); return w; }
        Beat(400); Is("dock na área vazia", dw.Tucked, false);
        var pw = Win(); Beat(800); Is("dock recolhida em programa comum", dw.Tucked, true);
        fake.Y = sr.Bottom - 1; Beat(300); Is("mouse na borda, longe da dock, não chama", dw.Tucked, true);
        fake.X = sr.Left + sr.Width / 2; Beat(300); Is("mouse na borda chama a dock", dw.Tucked, false);
        fake.Y = sr.Bottom - 40; Beat(900); Is("fica enquanto o mouse está nela", dw.Tucked, false);
        fake.Y = sr.Top + 300; Beat(900); Is("recolhe quando o mouse sai", dw.Tucked, true);
        pw.WindowState = WindowState.Minimized; Beat(400); Is("volta ao minimizar", dw.Tucked, false);
        pw.Close(); DockWindow.Browsers.Add(Path.GetFileNameWithoutExtension(Environment.ProcessPath));
        var bw = Win(); Beat(900); Is("presente no navegador", dw.Tucked, false); bw.Close(); dw.Close();
        File.WriteAllLines(file, o);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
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
