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
        if (args.Length >= 2 && args[0] == "--foto-barra") { PhotoBar(args[1], args[2..]); return; }
        if (args.Length >= 2 && args[0] == "--foto-previa") { PhotoPreview(args[1..]); return; }
        if (args.Length >= 2 && args[0] == "--conferir") { Check(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--conferir-ferramentas") { Proof.Check(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--foto-ferramentas") { Proof.Photos(args[1], args[2..]); return; }

        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar");
        if (args.Contains("--fechar")) { stop.Set(); Thread.Sleep(1200); Taskbar.Restore(); return; } // devolve a barra mesmo se o programa travou
        using var one = new Mutex(true, "Arquipelago.Unico", out bool first);
        if (!first) return;
        stop.Reset();

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var apps = new Apps(args.Contains("--teste"));
        bool test = args.Contains("--teste"); // roda fora da tela, sem mexer na barra
        List<BarWindow> BuildBars() => Native.Monitors().Select(m =>
        {
            Native.GetDpiForMonitor(m.h, 0, out int dpi, out _);
            return new BarWindow(m.h, m.i.Monitor, dpi / 96.0, apps, test ? 5000 : 0);
        }).ToList();
        var bars = BuildBars();
        // O encerramento do WPF trava depois de um menu com foco; aqui a limpeza é feita e o processo acaba.
        void Quit()
        {
            AppRow.CloseMenu(); Panel.ShutAll();
            foreach (var b in bars) b.Close();
            if (!test) Taskbar.Restore();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        AppRow.Quit = Quit;
        void Refresh() { var list = apps.Refresh(); var front = Native.GetForegroundWindow(); Snap.See(front); foreach (var b in bars) b.Update(list, front, apps.Order); if (!test) Taskbar.Apply(); }
        Refresh();
        foreach (var b in bars) b.Show();
        OpenSearch(app, apps, test);
        void Each(Action<BarView> a) => app.Dispatcher.BeginInvoke(() => { foreach (var b in bars) a(b.View); });
        Media.Start();
        Tray.Changed += () => Each(v => v.ShowTray());
        Awake.Changed += () => Each(v => v.ShowTools()); Shelf.Changed += () => Each(v => v.ShowTools());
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
        redo.Tick += (_, _) => { redo.Stop(); Panel.ShutAll(); foreach (var b in bars) b.Close(); bars = BuildBars(); Refresh(); foreach (var b in bars) b.Show(); Tray.Ask(); };
        void Later() => app.Dispatcher.BeginInvoke(() => { redo.Stop(); redo.Start(); });
        SystemEvents.DisplaySettingsChanged += (_, _) => Later();
        var wall = Glass.Stamp();
        var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        look.Tick += (_, _) => { if (Glass.Stamp() is { } w && w != wall) { wall = w; foreach (var b in bars) b.Repaint(); } };
        look.Start();
        // Um erro num painel não pode derrubar a barra.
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
            Tools.Center(new Search(apps.Index));
        };
        if (test) return;
        var src = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("Arquipelago atalho") { ParentWindow = new IntPtr(-3), WindowStyle = 0, ExtendedWindowStyle = 0x8000000 /* nunca pega o foco */ });
        src.AddHook((IntPtr _, int m, IntPtr w, IntPtr _, ref bool done) =>
        {
            if (m == 0x312) { done = true; if (!Tools.Hotkey((int)w)) BarView.Search(); }
            else if (m == 0x31D) { done = true; Clips.Changed(); }
            return IntPtr.Zero;
        });
        Tools.Register(src.Handle); Clips.Listen(src.Handle);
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

    // Barra e painéis de verdade sobre o papel de parede, sem abrir nada na tela. Ícones de bandeja: arquivos indicados; ">" à frente vai para a direita.
    static void PhotoBar(string file, string[] icons)
    {
        var mon = Native.Monitors().First(m => (m.i.Flags & 1) != 0);
        var r = mon.i.Monitor;
        var wall = Glass.Wallpaper(r);
        Media.Start(); Thread.Sleep(1500);
        bool ground = icons.Contains("escuro"); icons = icons.Where(i => i != "escuro").ToArray();
        foreach (var i in icons) Tray.Icons.Add(new TrayIcon { Hwnd = (uint)Tray.Icons.Count, Exe = i, Right = i[0] == '>', Pinned = true, Image = BitmapFrame.Create(new Uri(Path.GetFullPath(i.TrimStart('>'))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad) });
        var apps = new Apps(true);
        var view = new BarView(r.Width, Glass.Frost(wall, (int)BarView.H), mon.h, apps);
        view.Row.Update(apps.Refresh(), Native.GetForegroundWindow());
        if (ground) view.GroundNow();
        var bar = Draw(view, r.Width, BarView.H);
        var cards = new (Panel p, double x)[] { (new Panel("a", new Calendar(), 292), r.Width - 690), (new Panel("b", new ControlPanel(), 320), r.Width - 356) };
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            d.DrawImage(wall, new Rect(0, 0, r.Width, r.Height));
            d.DrawImage(bar, new Rect(0, r.Height - BarView.H, r.Width, BarView.H));
            foreach (var (p, x) in cards) { var i = Draw(p.Detach(), p.Width, double.PositiveInfinity); d.DrawImage(i, new Rect(x, r.Height - BarView.H - i.PixelHeight + 28, i.PixelWidth, i.PixelHeight)); }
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
        // Painel apoiado na barra: a base não sai do lugar quando o conteúdo cresce.
        var up = new Panel("u", new ControlPanel(), 320); up.OpenUp(960, 1036, 0, 1920); Pump(300);
        double base0 = up.Top + up.ActualHeight, h0 = up.ActualHeight; ((FrameworkElement)((System.Windows.Controls.Border)up.Content).Child).MinHeight = h0 + 60; Pump(200);
        Is("painel abre para cima, visível", (Math.Round(base0), up.Opacity), (1036.0, 1.0)); Is("cresce para cima", (up.ActualHeight > h0, Math.Round(up.Top + up.ActualHeight)), (true, 1036.0)); up.Shut();
        // Barra de verdade na área oculta: conta janelas, acompanha as que fecham e some em tela cheia.
        var scr = Native.Monitors().First(m => (m.i.Flags & 1) != 0); var sr = scr.i.Monitor;
        var live = new Apps(true); var bw = new BarWindow(scr.h, sr, 1, live, 1); bw.Show();
        var bh = new System.Windows.Interop.WindowInteropHelper(bw).Handle;
        int me = 0; void Beat(int ms) { for (int i = 0; i < ms / 100; i++) { var l = live.Refresh(); bw.Update(l, IntPtr.Zero, live.Order); me = l.Where(a => a.Windows.Count > 0).Sum(a => a.Windows.Count); Pump(100); } }
        Window Win(bool full) { var w = new Window { Title = "programa", Width = full ? sr.Width : 500, Height = full ? sr.Height : 400, Left = sr.Left, Top = sr.Top, WindowStyle = full ? WindowStyle.None : WindowStyle.SingleBorderWindow, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false }; w.Show(); return w; }
        Beat(300); var w1 = Win(false); var w2 = Win(false); Beat(300); Is("conta duas janelas", me, 2);
        var drift = bw.View.Row.PreviewDrift(); Is("prévia abre em cima do ícone", drift.Count > 0 && drift.All(d => Math.Abs(d) <= 1), true); o.Add("desvio da prévia: " + string.Join(" | ", drift));
        w1.Close(); Beat(300); Is("percebe a que fechou", me, 1); w2.Close();
        var wf = Win(true); Beat(600); Is("some em tela cheia", Native.IsWindowVisible(bh), false);
        wf.Close(); Beat(600); Is("volta depois", Native.IsWindowVisible(bh), true); bw.Close();
        File.WriteAllLines(file, o);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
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
