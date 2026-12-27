using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Arquipelago;

static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int MapVirtualKeyEx(int code, int type, IntPtr layout);
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 4 && args[0] == "--vigia") Guard.Watch(args); else Run(args); // o vigia não carrega a parte visual
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static void Run(string[] args)
    {
        // Desenha pelo processador: se o driver de vídeo travar (comum com jogo pesado), a barra e o painel não somem. E a placa fica toda para o jogo.
        RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        if (args.Length >= 2 && args[0] == "--foto-barra") { PhotoBar(args[1], args[2..]); return; }
        if (args.Length >= 2 && args[0] == "--foto-painel") { PhotoSide(args[1], args[2..]); return; }
        if (args.Length >= 2 && args[0] == "--foto-previa") { PhotoPreview(args[1..]); return; }
        if (args.Length >= 2 && args[0] == "--conferir") { Check(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--conferir-ferramentas") { Proof.Check(args[1]); return; }
        if (args.Length >= 2 && args[0] == "--foto-ferramentas") { Proof.Photos(args[1], args[2..]); return; }

        bool test = args.Contains("--teste"); // roda fora da tela, sem mexer na barra e sem esbarrar no programa em uso
        string own = test ? ".Teste" : "";
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar" + own);
        if (args.Contains("--fechar")) { stop.Set(); Thread.Sleep(1200); Taskbar.Restore(); return; } // devolve a barra mesmo se o programa travou
        using var one = new Mutex(true, "Arquipelago.Unico" + own, out bool first);
        if (!first) return;
        if (args.Contains("--inicio") && !Startup.Early()) return;
        stop.Reset();
        using var alive = Guard.Beat(Environment.ProcessId);
        if (!test || args.Contains("--com-vigia")) Guard.Start(Array.IndexOf(args, "--voltou") is var fell and >= 0 && fell + 1 < args.Length && int.TryParse(args[fell + 1], out int falls) ? falls : 0, test);

        if (test && args.Contains("--girar")) new Thread(() => { while (true) { } }) { IsBackground = true }.Start(); // teste do vigia
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var apps = new Apps(args.Contains("--teste"));
        // --teste --painel arquivo: anota no arquivo cada mudança de modo e de monitor.
        string diary = test && Array.IndexOf(args, "--painel") is var at && at >= 0 && at + 1 < args.Length ? args[at + 1] : null;
        if (diary != null) SideWindow.Force = Memory.ReadOnly = true;
        Projects.ReadOnly = test;
        var modes = new Modes(); IntPtr gameAt = IntPtr.Zero;
        // O modo Trabalho continua ligado de um dia para o outro.
        if (!test) { if (Prefs.Get("trabalho")) modes.Choose(Mode.Trabalho); modes.Changed += () => { bool w = modes.Now == Mode.Trabalho; if (modes.Playing == null && Prefs.Get("trabalho") != w) Prefs.Set("trabalho", w); }; }
        void Note(string s) { if (diary != null) File.AppendAllText(diary, s + "\n"); }
        modes.Changed += () => Note($"modo {modes.Now} {modes.Playing?.Name}");
        if (SideWindow.On) Games.Load(apps.Index);
        static double Scale(IntPtr m) { Native.GetDpiForMonitor(m, 0, out int dpi, out _); return dpi / 96.0; }
        List<Docked> BuildBars()
        {
            var all = Native.Monitors();
            if (!SideWindow.On) return all.Select(m => (Docked)new BarWindow(m.h, m.i.Monitor, Scale(m.h), apps, test ? 5000 : 0)).ToList();
            var s = SideWindow.Pick(all, gameAt); Note($"painel na tela de {s.i.Monitor.Width}");
            // A dock fica no monitor principal, só com os apps; todo o resto, no painel.
            var p = all.First(m => (m.i.Flags & 1) != 0);
            return new() { new SideWindow(s.h, s.i.Monitor, Scale(s.h), modes, test ? 5000 : 0), new BarWindow(p.h, p.i.Monitor, Scale(p.h), apps, test ? 5000 : 0, true) };
        }
        var bars = BuildBars();
        // O encerramento do WPF trava depois de um menu com foco; aqui a limpeza é feita e o processo acaba.
        void Quit()
        {
            stop.Set(); // avisa o vigia que é para sair mesmo
            AppRow.CloseMenu(); Panel.ShutAll();
            foreach (var b in bars) b.Close();
            if (!test) Taskbar.Restore();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        AppRow.Quit = Quit;
        void Refresh() { var list = apps.Refresh(); var front = Native.GetForegroundWindow(); Snap.See(front); foreach (var b in bars) b.Update(list, front, apps.Order); if (!test) Taskbar.Apply(); if (SideWindow.On) Play(); }
        // Só olha qual programa está aberto. O painel vai para um monitor sem o jogo.
        Action move = () => { };
        void Play()
        {
            var g = Games.Open(apps.Order); modes.See(g?.game, g?.exe, DateTime.UtcNow);
            if (g is { } on && !Native.IsIconic(on.window)) gameAt = Native.MonitorFromWindow(on.window, 2); else if (modes.Playing == null) gameAt = IntPtr.Zero;
            if (bars.Count > 0 && bars[0] is SideWindow w && Native.Monitors() is { Count: > 0 } on_ && SideWindow.Pick(on_, gameAt).h != w.Monitor) move();
        }
        Refresh();
        foreach (var b in bars) b.Show();
        // Os ícones do Claude e do DeepSeek demoram um pouco: vêm depois que tudo já está à vista.
        app.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { Harness(apps); foreach (var b in bars) (b as SideWindow)?.View.ShowProjects(); });
        OpenSearch(app, apps, test);
        void Each(Action<Docked> a) => app.Dispatcher.BeginInvoke(() => { foreach (var b in bars) a(b); });
        Media.Start();
        bool due = false; // vários avisos seguidos viram um desenho só
        Tray.Changed += () => { if (due) return; due = true; app.Dispatcher.BeginInvoke(() => { due = false; foreach (var b in bars) b.ShowTray(); }); };
        Shelf.Changed += () => Each(v => v.ShowTools());
        if (!test) Tray.Start(app.Dispatcher); // só pode haver uma bandeja por vez
        int beat = 0;
        var pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        pulse.Tick += (_, _) =>
        {
            alive.Set(); bool slow = beat++ % 4 == 0;
            foreach (var b in bars) b.Pulse(slow);
        };
        pulse.Start();
        if (test && args.Contains("--parar")) { var halt = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; halt.Tick += (_, _) => Thread.Sleep(Timeout.Infinite); halt.Start(); } // teste do vigia
        Task.Delay(20000).ContinueWith(_ => Apps.Tidy()); // a abertura usa bem mais memória que o dia a dia
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        t.Tick += (_, _) => { if (stop.WaitOne(0)) Quit(); else Refresh(); var pace = TimeSpan.FromMilliseconds(modes.Playing == null ? 250 : 500); if (t.Interval != pace) t.Interval = pace; }; // com jogo aberto, metade do trabalho
        t.Start();
        // Mudaram os monitores: refaz tudo.
        var redo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        redo.Tick += (_, _) => { if (!Native.Monitors().Any(m => (m.i.Flags & 1) != 0)) return; /* nenhuma tela por um instante: tenta de novo */ redo.Stop(); Panel.ShutAll(); foreach (var b in bars) b.Close(); bars = BuildBars(); Refresh(); foreach (var b in bars) b.Show(); Tray.Ask(); };
        void Later() => app.Dispatcher.BeginInvoke(() => { redo.Stop(); redo.Start(); });
        SystemEvents.DisplaySettingsChanged += (_, _) => Later();
        move = () => { if (!redo.IsEnabled) redo.Start(); };
        SideWindow.Changed += () => { if (SideWindow.On) { Games.Load(apps.Index); Harness(apps); } Later(); };
        string wall = null; bool asking = false; Task.Run(Glass.Stamp).ContinueWith(t => wall ??= t.Result);
        var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        look.Tick += (_, _) => { if (!test) Layouts.Guard(); if (asking) return; asking = true;
            Task.Run(Glass.Stamp).ContinueWith(t => app.Dispatcher.BeginInvoke(() => { asking = false; if (t.Result is not { } w || w == wall) return; bool first = wall == null; wall = w; if (!first) foreach (var b in bars) b.Repaint(); }));
        };
        look.Start();
        // O que foi instalado com o Arquipélago aberto também entra na busca e na lista de jogos.
        Apps.Freshen = () => { if (modes.Playing == null) apps.Renew(SideWindow.On); };
        Apps.Renewed += () => { Refresh(); Harness(apps); foreach (var b in bars) (b as SideWindow)?.View.ShowProjects(); };
        var news = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) }; news.Tick += (_, _) => Apps.Freshen(); news.Start();
        // Um erro num painel não pode derrubar a barra.
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            bool blind = e.Exception.HResult == unchecked((int)0x88980406); // o desenho morreu: só abrindo de novo
            Apps.Log(e.Exception);
            if (blind) System.Diagnostics.Process.GetCurrentProcess().Kill(); // o vigia reabre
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
            Tools.Center(new Search(apps.Index)); Apps.Freshen();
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

    /// <summary>Acha o Claude e o DeepSeek entre os programas instalados.</summary>
    static void Harness(Apps apps)
    {
        var i = apps.Index; DeepSeek.Find(i);
        if (i.FirstOrDefault(e => e.Name == "Claude") is { } c) SideView.ClaudeIcon = Icons.Load(@"shell:AppsFolder\" + c.Id) ?? Icons.Load(c.Target);
    }

    // O painel de verdade sobre o papel de parede. "jogo" finge o jogo mais recente aberto há 1h20; "trabalho" mostra projetos de exemplo; os demais são ícones de bandeja.
    static void PhotoSide(string file, string[] args)
    {
        Memory.ReadOnly = true;
        var m = SideWindow.Pick(Native.Monitors(), IntPtr.Zero); var r = m.i.Monitor; var wall = Glass.Wallpaper(r);
        Media.Start(); Thread.Sleep(1500);
        foreach (var i in args.Where(a => a.EndsWith(".png") && File.Exists(a))) Tray.Icons.Add(new TrayIcon { Hwnd = (uint)Tray.Icons.Count, Exe = i, Right = i.StartsWith("fone"), Pinned = true, Image = BitmapFrame.Create(new Uri(Path.GetFullPath(i)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad) });
        var apps = new Apps(true); Games.Load(apps.Index); var modes = new Modes();
        if (args.Contains("jogo")) { modes.See(Games.Recent.First(), null, DateTime.UtcNow.AddMinutes(-80)); }
        if (args.Contains("trabalho"))
        {
            Projects.ReadOnly = Clips.ReadOnly = true; Harness(apps); modes.Choose(Mode.Trabalho);
            foreach (var n in new[] { "Site novo", "Aplicativo", "Meu jogo", "Canal de vídeos", "Estudos" }) Projects.All.Add(new Project { Name = n, Folder = @"C:\" + n });
            Clips.Add("https://github.com/saantanavitor/arquipelago"); Clips.Add("Texto que você copiou"); Shelf.Add(new[] { Environment.ProcessPath });
        }
        var v = new SideView(r.Width, r.Height, Glass.Frost(wall, r.Height), m.h, modes);
        v.ShowApps(apps.Refresh()); v.ShowSound(Sound.Read(), Sound.Apps(), Sound.Outputs()); v.ShowClock(true); v.ShowMedia(); v.Drives.Show(Disks.Read());
        var img = Draw(v, SideView.Wide, r.Height);
        var d = new DrawingVisual(); using (var c = d.RenderOpen()) { c.DrawImage(wall, new Rect(0, 0, r.Width, r.Height)); c.DrawImage(img, new Rect(0, 0, img.PixelWidth, img.PixelHeight)); }
        var o = new RenderTargetBitmap(r.Width, r.Height, 96, 96, PixelFormats.Pbgra32); o.Render(d);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(o)); using (var f = File.Create(file)) enc.Save(f);
        if (args.Contains("jogo")) { var gp = new GamePanel(); gp.Type("xiv"); var gi = Draw(gp.Detach(), gp.Width, double.PositiveInfinity); var ge = new PngBitmapEncoder(); ge.Frames.Add(BitmapFrame.Create(gi)); using var gf = File.Create(Path.ChangeExtension(file, ".adicionar.png")); ge.Save(gf); }
        Console.WriteLine($"pede {v.Needs:0} de {r.Height}"); Console.Out.Flush();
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
        // Jogos: o que conta como jogo, pelo caminho.
        Memory.ReadOnly = true;
        foreach (var (exe, dir) in new[] { (@"D:\S\steamapps\common\Dead by Daylight\X\Binaries\Win64\DeadByDaylight-Win64-Shipping.exe", @"D:\S\steamapps\common\Dead by Daylight"), (@"D:\Games\Guild Wars 2\Gw2-64.exe", @"D:\Games\Guild Wars 2"),
            (@"D:\Games\Blish HUD\Blish HUD.exe", null), (@"C:\Program Files (x86)\Steam\steam.exe", null), (@"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe", null), (@"D:\S\steamapps\common\wallpaper_engine\wallpaper64.exe", null),
            (@"C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe", null), (@"D:\Games\avulso.exe", null), (null, null) }) Is($"jogo? {Path.GetFileName(exe) ?? "sem caminho"}", Games.FolderOf(exe), dir);
        Games.Load(live.Index); o.Add("jogos: " + string.Join(" | ", Games.Recent.Select(g => g.Name + (Icons.Load(g.IconFrom) == null ? " (sem ícone)" : ""))));
        Is("nenhuma ferramenta na lista de jogos", Games.All.Any(g => g.Name.Contains("Redistributable") || !Directory.Exists(g.Folder)), false);
        // Modos: liga sozinho, aguenta o iniciador fechar, volta ao de antes e respeita a escolha feita à mão.
        var md = new Modes(); var t0 = DateTime.UtcNow; var ga = new Game("A", @"X:\Games\A", "", null, 0); var gb = ga with { Name = "B", Folder = @"X:\Games\B" };
        md.See(null, null, t0); Is("sem jogo fica no Livre", md.Now, Mode.Livre);
        md.See(ga, "a", t0); Is("jogo aberto liga o modo Jogo", (md.Now, md.Playing?.Name), (Mode.Jogo, "A"));
        md.See(null, null, t0.AddSeconds(1)); md.See(null, null, t0.AddSeconds(6)); Is("iniciador fechou: ainda é jogo", md.Now, Mode.Jogo);
        md.See(ga, "a2", t0.AddSeconds(7)); Is("o tempo continua contando", md.Since, t0); md.See(null, null, t0.AddSeconds(20)); Is("a espera recomeça", md.Now, Mode.Jogo);
        md.Choose(Mode.Livre); md.See(ga, "a", t0.AddSeconds(21)); Is("escolha à mão vale durante o jogo", md.Now, Mode.Livre);
        md.See(gb, "b", t0.AddSeconds(30)); Is("outro jogo liga de novo", (md.Now, md.Playing?.Name), (Mode.Jogo, "B"));
        md.See(null, null, t0.AddSeconds(40)); md.See(null, null, t0.AddSeconds(49)); Is("fechou: volta ao modo de antes", (md.Now, md.Playing), (Mode.Livre, (Game)null));
        // Em que tela o painel fica.
        (IntPtr, Native.MONITORINFOEX) Mon(int id, int l, int w, int f) => ((IntPtr)id, new Native.MONITORINFOEX { Monitor = new Native.RECT { Left = l, Right = l + w, Bottom = 1080 }, Flags = f });
        var two = new List<(IntPtr, Native.MONITORINFOEX)> { Mon(1, 0, 1920, 1), Mon(2, 1920, 2560, 0) };
        Is("painel na tela larga; se o jogo está nela, vai para a outra; com uma tela só, fica", (SideWindow.Pick(two, 0).h, SideWindow.Pick(two, 1).h, SideWindow.Pick(two, 2).h, SideWindow.Pick(two.Take(1).ToList(), 1).h), ((IntPtr)2, (IntPtr)2, (IntPtr)1, (IntPtr)1));
        // Painel de verdade na área oculta.
        var pm = new Modes(); var sw = new SideWindow(scr.h, sr, 1, pm, 1); sw.Show(); Pump(300); var sh = new System.Windows.Interop.WindowInteropHelper(sw).Handle;
        int Width_() { Native.GetWindowRect(sh, out var x); return x.Width; } int open = Width_();
        const long GB = 1L << 30; sw.View.Drives.Show(new() { new("C", "", 584 * GB, 953 * GB), new("D", "Jogos", 40 * GB, 931 * GB), new("E", "", 1900 * GB, 3726 * GB) }); Pump(100);
        Is("discos: um por linha, sem encostar na data nem nos botões", (sw.View.Drives.Children.Count, Disks.Size(584 * GB), Disks.Size(1900 * GB), sw.View.Drives.ActualHeight <= 62, sw.View.Drives.ActualWidth <= 176 && sw.View.DriveGap >= 0), (3, "584 GB", "1,9 TB", true, true)); o.Add($"discos ocupam {sw.View.Drives.ActualWidth:0} x {sw.View.Drives.ActualHeight:0}");
        Is("Livre não mostra jogos", sw.View.ListShown, null); pm.See(ga, @"X:\Games\A\a.exe", DateTime.UtcNow); Pump(100); Is("com jogo aberto, mostra os outros", sw.View.ListShown, "Outros jogos");
        Sound.App Ap(string p, string n) => new(p, n, 50, false);
        sw.View.ShowSound((40, false), new() { Ap("", "Sons do Windows"), Ap(@"C:\b\brave.exe", "Brave"), Ap(@"C:\d\Discord.exe", "Discord"), Ap(@"X:\Games\A\bin\a.exe", "a"), Ap(@"C:\z\z.exe", "Z") }, new());
        Is("volumes: geral, jogo, conversa, outros", string.Join(" ", sw.View.VolumeKeys.Select(k => Path.GetFileName(k))), "geral a.exe Discord.exe brave.exe z.exe");
        int heard = -1; bool? hush = null; var kn = new Knob(null, "", "x", v => heard = v, m => hush = m); kn.Show(52, false); kn.Turn(1); Is("rodinha para cima", (heard, kn.Text), (55, "55")); kn.Turn(-1); kn.Turn(-1); Is("rodinha para baixo", heard, 45);
        kn.Show(90, false); Is("a leitura antiga não desfaz o que você acabou de mexer", kn.Text, "45"); for (int i = 0; i < 30; i++) kn.Turn(1); Is("para em 100", heard, 100); for (int i = 0; i < 30; i++) kn.Turn(-1); Is("e em 0", heard, 0);
        var km = new Knob(null, "", "x", v => heard = v, m => hush = m); km.Show(40, true); Is("mudo aparece", km.Text, "mudo"); km.Turn(1); Is("aumentar tira do mudo", (hush, km.Text), ((bool?)false, "45"));
        hush = null; heard = -1; km.Show(40, true); var kq = new Knob(null, "", "x", v => heard = v, m => hush = m); kq.Show(40, true); kq.Turn(-1); Is("baixar o que está mudo não devolve o som", (heard, hush, kq.Text), (-1, (bool?)null, "mudo"));
        var kr = new Knob(null, "", "x", v => heard = v, m => hush = m); kr.Show(94, false); kr.Turn(-1); Is("de 94 desce para 90, não 85", heard, 90);
        Media.Now = new Media.Track("Duas\r\n\r\nlinhas ", "Artista", true); sw.View.ShowMedia(); Is("título com quebra vira uma linha", sw.View.TitleShown, "Duas linhas");
        Media.Now = new Media.Track("Música com um nome bem comprido para testar o corte no fim", "Artista", true); sw.View.ShowMedia(); Shelf.Add(new[] { Environment.ProcessPath }); sw.View.ShowTools();
        for (int i = 0; i < 14; i++) Tray.Icons.Add(new TrayIcon { Hwnd = (uint)(900 + i), Exe = "x" + i, Right = i < 3, Pinned = true, Image = Icons.Launcher() }); sw.View.ShowTray(); Is("fones: um botão por ícone do TrocaFone", sw.View.PhonesShown, 3);
        Pump(300); Is($"tudo cheio cabe em 1080 (pede {sw.View.Needs:0})", sw.View.Needs <= 1080, true); Shelf.Clear();
        Tray.Icons.RemoveAll(i => i.Right); sw.View.ShowTray(); sw.View.ShowSound((40, false), new(), new() { new("1", "Fones", true), new("2", "Caixa", false) }); Is("sem o TrocaFone: um botão por saída", sw.View.PhonesShown, 2);
        sw.View.ShowSound((40, false), new(), new() { new("1", "Fones", true) }); Is("saída que sumiu sai do painel", sw.View.PhonesShown, 1);
        Tray.Icons.Add(new TrayIcon { Hwnd = 950, Exe = "tf", Right = true, Pinned = true, Image = Icons.Launcher() }); sw.View.ShowTray(); Is("TrocaFone voltou", sw.View.PhonesShown, 1); Tray.Icons.RemoveAll(i => i.Right); sw.View.ShowTray(); Is("e saiu de novo", sw.View.PhonesShown, 1);
        // Programa instalado com o Arquipélago aberto.
        var ap = new Apps(true); int apN = ap.Index.Count; var kept = ap.Index; ap.Refresh(); Is("lista igual não muda nada", ap.Take(kept.ToList()), false);
        Is("programa novo entra na lista", (ap.Take(kept.Append(new Entry("Zz Novo", "zz.novo", null)).ToList()), ap.Index.Count), (true, apN + 1)); var ns = new Search(kept); ns.SetText("zz novo"); Is("e a busca o acha", ns.Titles.FirstOrDefault(), "Zz Novo");
        Is("nada se repete na dock depois disso", ap.Refresh() is var rl && rl.SelectMany(a => a.Windows).Count() == rl.SelectMany(a => a.Windows).Distinct().Count() && rl.Distinct().Count() == rl.Count, true); Is("leitura vazia é ignorada", (ap.Take(new()), ap.Index.Count), (false, apN + 1));
        // Modo Trabalho: projetos no Claude e no DeepSeek.
        Projects.ReadOnly = Clips.ReadOnly = true; Harness(live); pm.Choose(Mode.Trabalho); Pump(50); Is("sem projeto, explica o que fazer", (sw.View.ProjectsShown, Projects.All.Count), (1, 0));
        string tmp = Path.Combine(Path.GetTempPath(), "arquipelago-teste-" + Guid.NewGuid().ToString("N")); string A_(string n) { var d = Path.Combine(tmp, n); Directory.CreateDirectory(d); return d; }
        Directory.CreateDirectory(Path.Combine(A_("com git"), ".git")); File.WriteAllText(Path.Combine(A_("com claude"), "CLAUDE.md"), ""); A_("fotos"); Is("acha as pastas de projeto e ignora as outras", string.Join(",", Projects.Found(tmp).Select(Path.GetFileName).Order()), "com claude,com git");
        var p1 = Projects.Add(A_("Olá & cia #1")); var p2 = Projects.Add(A_("Segundo") + "\\"); Projects.Add(p2.Folder.ToUpperInvariant()); Pump(50); Is("mesma pasta não entra duas vezes", (Projects.All.Count, sw.View.ProjectsShown, p2.Name, p1.Slot != p2.Slot), (2, 2, "Segundo", true));
        Is("link do Claude leva a pasta inteira", Uri.UnescapeDataString(new Uri(Projects.ClaudeLink(p1)).Query["?folder=".Length..]), p1.Folder);
        Projects.Rename(p2, " Dois "); Projects.Rename(p2, "  "); Is("troca o nome; vazio não vale", p2.Name, "Dois");
        if (DeepSeek.Exe != null)
        {
            // O servidor de verdade, numa casa só do teste: não toca nas conversas nem na chave de ninguém.
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); var went = new List<string>(); DeepSeek.Home = A_("casa"); DeepSeek.Port = 38918; DeepSeek.Browse = went.Add;
            string Enter(Project p) { var k = DeepSeek.Open(p); for (int i = 0; i < 350 && !k.IsCompleted; i++) Pump(100); return k.IsCompleted ? k.Result : "travou"; }
            string r1 = Enter(p1), r2 = Enter(p2), r3 = Enter(p1); var disk = File.ReadAllText(Path.Combine(DeepSeek.Home, @"storages\workspace.json"));
            using var doc = System.Text.Json.JsonDocument.Parse(disk); var ws = doc.RootElement.GetProperty("tables").GetProperty("workspaces").EnumerateObject().Select(x => x.Value).ToList();
            Is("DeepSeek abre os dois projetos", (r1, r2, r3, went.Count), ((string)null, (string)null, (string)null, 3));
            Is("cada um no seu endereço, e o mesmo na volta", (new Uri(went[0]).Host == new Uri(went[2]).Host, new Uri(went[0]).Host == new Uri(went[1]).Host), (true, false));
            Is("pastas e nomes certos no DeepSeek, uma conversa em cada", string.Join(" | ", ws.Select(x => $"{Path.GetFileName(x.GetProperty("path").GetString())}={x.GetProperty("title").GetString()}:{x.GetProperty("sessionIds").GetArrayLength()}").Order()), "Olá & cia #1=Olá & cia #1:1 | Segundo=Dois:1");
            DeepSeek.Stop(); Is("o servidor fecha", DeepSeek.Running, false);
        }
        for (int i = 0; i < 10; i++) Projects.Add(A_("Projeto " + i)); for (int i = 0; i < 5; i++) Clips.Add("copiado " + i); Shelf.Add(new[] { Environment.ProcessPath }); sw.View.ShowTools(); sw.View.ShowClips(); Pump(200);
        Is("mostra três copiados e o \"ver todos\"", sw.View.ClipsShown, 4); Is($"Trabalho cheio cabe em 1080 (pede {sw.View.Needs:0})", sw.View.Needs <= 1080, true);
        Projects.Remove(p1); Is("tirar da lista não apaga a pasta", (Projects.All.Contains(p1), Directory.Exists(p1.Folder)), (false, true));
        var name_ = new RenamePanel(p2); name_.Open(960, 40, 0, 1920); Pump(200); Is("janela de trocar o nome abre", name_.IsVisible, true); name_.Shut();
        // Copiados nas três abas, com tudo cheio.
        void Full(Mode m, string name) { pm.Choose(m); sw.View.ShowSound((50, false), new() { new Sound.App(@"C:\a\um.exe", "um", 50, false), new Sound.App(@"C:\a\dois.exe", "dois", 50, false), new Sound.App(@"C:\a\tres.exe", "tres", 50, false) }, new()); Pump(200); Is($"{name}: copiados à vista e tudo cabe em 1080 (pede {sw.View.Needs:0})", (sw.View.ClipsShown, sw.View.Needs <= 1080), (4, true)); }
        Full(Mode.Jogo, "Jogo com jogo aberto"); pm.See(null, null, DateTime.UtcNow.AddHours(5)); pm.See(null, null, DateTime.UtcNow.AddHours(6)); Full(Mode.Jogo, "Jogo sem jogo aberto"); Full(Mode.Livre, "Livre");
        Clips.Add("copiado agora"); sw.View.ShowClips(); Is("copiou no Livre: aparece na hora", sw.View.FirstClip, "copiado agora"); Shelf.Clear();
        // Capa da música.
        var dot = new RenderTargetBitmap(300, 300, 96, 96, PixelFormats.Pbgra32); var paint = new DrawingVisual(); using (var dc = paint.RenderOpen()) dc.DrawRectangle(Brushes.Crimson, null, new Rect(0, 0, 300, 300)); dot.Render(paint);
        var pe = new PngBitmapEncoder(); pe.Frames.Add(BitmapFrame.Create(dot)); var pm2 = new MemoryStream(); pe.Save(pm2);
        var keep = Media.Cover; Media.Cover = Media.Decode(pm2.ToArray()); sw.View.ShowMedia(); Is("a capa aparece, reduzida", (sw.View.HasCover, Media.Cover?.Image.PixelHeight ?? 0), (true, 160));
        Media.Cover = Media.Decode(new byte[] { 1, 2, 3 }); sw.View.ShowMedia(); Is("capa estragada volta ao ícone", sw.View.HasCover, false); Media.Cover = keep;
        // Memória: tetos do que foi copiado e ícone lido uma vez só.
        var clip0 = Clips.Recent.ToList(); Clips.Recent.Clear(); foreach (int n in new[] { 1, 2, 3 }) Clips.Add(new string((char)('a' + n), 100_000)); Clips.Trim(250_000); int left2 = Clips.Recent.Count; Clips.Trim(10); int last_ = Clips.Recent.Count;
        Clips.Recent.Clear(); Clips.Recent.AddRange(Enumerable.Range(0, 3).Select(_ => new Clip { Png = new byte[1000] })); Clips.Trim(images: 1500); Is("copiados: sai o mais antigo ao passar do teto, nunca o último", (left2, last_, Clips.Recent.Count), (2, 1, 1)); Clips.Recent.Clear(); Clips.Recent.AddRange(clip0);
        string np = Path.Combine(Environment.SystemDirectory, "charmap.exe"); var ic = Icons.Load(np); Is("ícone em uso não é lido de novo", ic != null && ReferenceEquals(ic, Icons.Load(np)), true);
        // Ler o som não pode deixar recursos abertos.
        int Handles() { using var me = System.Diagnostics.Process.GetCurrentProcess(); return me.HandleCount; }
        Sound.Outputs(true); Sound.Apps(); Sound.Read(); int before = Handles(); for (int i = 0; i < 60; i++) { Sound.Outputs(true); Sound.Apps(); Sound.Read(); }
        int grew = Handles() - before; Is($"60 leituras do som não acumulam recursos ({grew})", grew < 40, true);
        // Apps abertos: todos menos o jogo, só na aba Jogo.
        var aw1 = Win(false); var aw2 = Win(false); Pump(200); string me_ = Path.GetDirectoryName(Environment.ProcessPath); DockApp Da(string k, params Window[] w) => new() { Key = k, Name = k, Windows = w.Select(x => new System.Windows.Interop.WindowInteropHelper(x).Handle).ToList() };
        var some = new List<DockApp> { Da("Navegador", aw1, aw2), Da("Fechado"), Da("Música", aw2) }; pm.Choose(Mode.Jogo); sw.View.ShowApps(some); Is("apps abertos: só os que têm janela", sw.View.AppsShown, 2);
        pm.Choose(Mode.Livre); Is("no Livre a seção não aparece", sw.View.AppsShown, 0); pm.Choose(Mode.Jogo); Is("e volta na aba Jogo", sw.View.AppsShown, 2);
        some.RemoveAt(2); sw.View.ShowApps(some); Is("fechou, sai da lista", sw.View.AppsShown, 1);
        pm.See(new Game("Este", me_, "x", null, 0), "x", DateTime.UtcNow); sw.View.ShowApps(some); Is("o jogo aberto não entra", sw.View.AppsShown, 0); pm.See(null, null, DateTime.UtcNow.AddHours(7)); pm.See(null, null, DateTime.UtcNow.AddHours(8)); pm.Choose(Mode.Jogo);
        sw.View.ShowApps(Enumerable.Range(0, 15).Select(i => Da("App " + i, aw1)).ToList()); Full(Mode.Jogo, "Jogo com 15 apps abertos"); aw1.Close(); aw2.Close(); sw.View.ShowApps(new());
        Is("vigia: normal, travado, voltando do sono", (Guard.Stuck(TimeSpan.FromSeconds(.2), TimeSpan.FromSeconds(5)), Guard.Stuck(TimeSpan.FromSeconds(4.6), TimeSpan.FromSeconds(5)), Guard.Stuck(TimeSpan.FromSeconds(4), TimeSpan.FromHours(3))), (false, true, false));
        Is("início rápido respeita o desligado", (Startup.Wanted(true, null), Startup.Wanted(true, new byte[] { 2, 0 }), Startup.Wanted(true, new byte[] { 3, 0 }), Startup.Wanted(false, null)), (true, true, false, false));
        // Lista de jogos: tirar, trazer de volta e pôr os que não são reconhecidos.
        pm.Choose(Mode.Jogo); int had = sw.View.GamesShown; var off = Games.All.FirstOrDefault();
        if (off != null)
        {
            Games.Remove(off); Is("tirar um jogo da lista", (sw.View.GamesShown, Games.Hidden.Count()), (had - 1, 1)); Is("tirado, mas ainda liga o modo Jogo", Games.Of(Path.Combine(off.Folder, "bin", "x.exe"))?.Folder, off.Folder);
            var gp = new GamePanel(); gp.Open(960, 40, 0, 1920); Pump(150); Is("a janela de adicionar oferece trazer de volta", gp.Shown, 1); gp.Type("zzqq nada"); Is("nome que não existe não acha nada", gp.Shown, 0); gp.Shut();
            Games.Load(live.Index); Is("continua tirado depois de reler os jogos", Games.Recent.Any(g => g.Folder == off.Folder), false); Games.Restore(off); Is("trazer de volta", (sw.View.GamesShown, Games.Hidden.Count()), (had, 0));
        }
        string own = Path.Combine(A_("Emulador"), "emu.exe"), own2 = Path.Combine(A_("Emulador"), "XLauncher.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "charmap.exe"), own); File.Copy(own, own2);
        Games.AddFile(own); Games.AddFile(own); Games.AddFile(own2); Is("põe dois da mesma pasta, sem repetir", sw.View.GamesShown, had + 2);
        Is("o meu liga o modo Jogo; um iniciador não", (Games.Of(own)?.Name, Games.Of(own2)?.Name), ("emu", (string)null));
        string cut = Path.Combine(tmp, "Meu atalho.lnk"); dynamic wsh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var ln = wsh.CreateShortcut(cut); ln.TargetPath = own; ln.Save(); Games.AddFile(cut); Is("aceita atalho", (Games.Recent.First(g => g.Name == "Meu atalho").Exe?.ToLowerInvariant(), sw.View.GamesShown), (own.ToLowerInvariant(), had + 3));
        foreach (var g in Games.Recent.Where(g => g.Mine).ToList()) Games.Remove(g); Is("tira os meus", sw.View.GamesShown, had);
        if (live.Index.FirstOrDefault(e => e.Name == "XIVLauncher") is { } xl) { Games.Add(xl); Is("acha o XIVLauncher entre os programas, com ícone", Icons.Load(Games.Recent.First(g => g.Name == "XIVLauncher").IconFrom) != null, true); Games.Remove(Games.Recent.First(g => g.Mine)); }
        // Gravação segura e registro com limite.
        string sf = Path.Combine(tmp, "s.json"); Apps.Save(sf, "um"); Apps.Save(sf, "dois é"); Is("grava por cima, sem sobras", (File.ReadAllText(sf), File.Exists(sf + ".novo")), ("dois é", false));
        using (new FileStream(sf, FileMode.Open, FileAccess.Read, FileShare.Read)) Apps.Save(sf, "três"); Is("se não der para trocar, o antigo fica inteiro", (File.ReadAllText(sf), File.Exists(sf + ".novo")), ("dois é", false));
        string lf = Path.Combine(tmp, "e.log"); File.WriteAllText(lf, new string('x', 600_000)); Apps.Log("erro", lf); Is("registro de erros não cresce sem fim", (new FileInfo(lf).Length < 100, File.Exists(lf + ".antigo")), (true, true));
        var sp = Projects.Add(A_("Volta")); int seat = sp.Slot; Projects.Remove(sp); Is("projeto que volta retoma o seu endereço", Projects.Add(A_("Volta")).Slot, seat);
        try { Directory.Delete(tmp, true); } catch { }
        // A dock do monitor principal só tem os apps.
        var dk = new BarView(1000, Glass.Frost(Glass.Wallpaper(sr), 50), scr.h, live, true); Is("dock sem relógio nem bandeja", dk.Children.Count, 2);
        // Teclado: só o ABNT2 passa.
        Dictionary<string, string> Kb(params string[] v) => v.Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        var sub = Kb("d0010416=00010416", "d0020416=00020409");
        // Menu de um ícone que abriu no monitor vizinho vem para junto do mouse.
        Native.RECT Rc(int l, int tp, int r, int bt) => new() { Left = l, Top = tp, Right = r, Bottom = bt }; var at2 = new Native.POINT { X = 1980, Y = 1023 }; var wide = Rc(1920, 0, 4480, 1080);
        Is("menu no monitor errado volta; no certo, fica", (Tray.Beside(Rc(1673, 897, 1920, 1023), at2, wide), Tray.Beside(Rc(1990, 897, 2237, 1023), at2, wide)), (((int, int)?)(1980, 897), ((int, int)?)null));
        // Menu de ícone: o da Steam parece janela comum, mas é auxiliar.
        var mw = new Window { Title = "Menu", Width = 200, Height = 200, WindowStyle = WindowStyle.SingleBorderWindow, ShowActivated = false, ShowInTaskbar = false }; mw.Show(); var mh = new System.Windows.Interop.WindowInteropHelper(mw).Handle; var none = new HashSet<IntPtr>();
        bool plain = Tray.Opened(mh, none); Native.SetWindowLong(mh, -20, Native.GetWindowLong(mh, -20) | 0x80); Is("menu de ícone: janela comum não, auxiliar sim, a que já estava aberta não", (plain, Tray.Opened(mh, none), Tray.Opened(mh, new() { mh })), (false, true, false)); mw.Close();
        Is("menu longe do mouse, no mesmo monitor, vem para perto", Tray.Beside(Rc(3346, 986, 3603, 1080), at2, wide), ((int, int)?)(1980, 929));
        // O que a bandeja responde aos programas.
        Is("bandeja: aceita quem se registra; pede registro a quem só se atualiza, sem insistir para sempre", string.Join("", new[] { Tray.Answer(1, 1, 0, true), Tray.Answer(1, 1, 1, false), Tray.Answer(2, 1, 1, false), Tray.Answer(2, 1, 0, true), Tray.Answer(2, 1, 1, false), Tray.Answer(3, 1, 1, false), Tray.Answer(3, 1, 1, false), Tray.Answer(3, 1, 1, false), Tray.Answer(3, 1, 1, false) }), "110110001");
        // O GW2 carrega o teclado americano para traduzir as teclas; a trava do ABNT2 não pode tirá-lo.
        var us = LoadKeyboardLayout("00000409", 0x80); for (int i = 0; i < 3; i++) Layouts.Guard(); Is("teclado que um jogo carregou continua valendo", MapVirtualKeyEx(0x11, 1, us), 0x57);
        Is("teclado: os três de antes, só ABNT2, só internacional, vazio", (Layouts.Only(Kb("1=d0010416", "2=00000416", "3=d0020416"), sub), Layouts.Only(Kb("1=d0010416"), sub), Layouts.Only(Kb("1=d0020416"), sub), Layouts.Only(Kb(), sub)), (false, true, false, false));
        sw.View.Fold(); Pump(200); Is("recolher deixa só a alça", (open, Width_()), ((int)SideView.Wide, (int)SideView.Slim)); sw.View.Fold(); Pump(200); Is("e abre de novo", Width_(), (int)SideView.Wide);
        var pf = Win(true); for (int i = 0; i < 6; i++) { sw.Update(live.Refresh(), IntPtr.Zero, live.Order); Pump(100); } Is("painel some em tela cheia", Native.IsWindowVisible(sh), false);
        pf.Close(); for (int i = 0; i < 6; i++) { sw.Update(live.Refresh(), IntPtr.Zero, live.Order); Pump(100); } Is("painel volta depois", Native.IsWindowVisible(sh), true); sw.Close();
        File.WriteAllLines(file, o);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }
}

static class Startup
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Off = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    /// <summary>
    /// Aberto pelo Agendador, logo que você entra: espera só a barra do Windows existir e já a esconde.
    /// Falso se você desligou o "abrir com o Windows", aqui ou no Gerenciador de Tarefas.
    /// </summary>
    public static bool Early()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(Off)) if (!Wanted(On, k?.GetValue("Arquipelago") as byte[])) return false;
        for (int i = 0; i < 1200 && !Taskbar.Bars().Any(); i++) Thread.Sleep(25);
        Taskbar.Apply(); return true;
    }
    // O Gerenciador de Tarefas guarda "desativado" como um número ímpar no primeiro byte.
    public static bool Wanted(bool on, byte[] mark) => on && !(mark?.Length > 0 && (mark[0] & 1) == 1);

    public static bool On
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue("Arquipelago") != null; }
        set { using var k = Registry.CurrentUser.CreateSubKey(Run); if (value) k.SetValue("Arquipelago", $"\"{Environment.ProcessPath}\""); else k.DeleteValue("Arquipelago", false); }
    }
}
