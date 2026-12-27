using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Arquipelago;

/// <summary>Conferência e fotos das ferramentas. Rodar numa área isolada: a conferência usa a área de transferência.</summary>
static class Proof
{
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    static T Wait<T>(Task<T> t) { for (int i = 0; i < 200 && !t.IsCompleted; i++) Pump(50); return t.Result; }

    static BitmapSource Page(string text, double w = 640, double size = 16)
    {
        var b = new Border { Background = Brushes.White, Padding = new Thickness(18), Child = new TextBlock { Text = text, FontSize = size, FontFamily = new FontFamily("Segoe UI"), Foreground = Brushes.Black, TextWrapping = TextWrapping.Wrap } };
        return Draw(b, w, 1);
    }

    static BitmapSource Draw(UIElement e, double w, double k, double h = double.PositiveInfinity)
    {
        e.Measure(new Size(w, h)); var s = new Size(w, double.IsInfinity(h) ? e.DesiredSize.Height : h);
        for (int i = 0; i < 2; i++) { e.Arrange(new Rect(s)); e.UpdateLayout(); Pump(30); }
        var o = new RenderTargetBitmap((int)(s.Width * k), (int)Math.Ceiling(s.Height * k), 96 * k, 96 * k, PixelFormats.Pbgra32); o.Render(e); o.Freeze(); return o;
    }

    public static void Check(string file)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var o = new List<string>();
        void Is(string what, object got, object want) => o.Add($"{(Equals(got, want) ? "ok   " : "FALHA")} {what}: {got}{(Equals(got, want) ? "" : $" (esperado {want})")}");
        void Try(string what, Action a) { try { a(); } catch (Exception e) { o.Add($"FALHA {what}: {e.GetType().Name} {e.Message} {e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("Arquipelago"))?.Trim()}"); } }
        Clips.ReadOnly = true; Clips.Fixed = new();
        var src = new HwndSource(new HwndSourceParameters("teste") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        int events = 0;
        src.AddHook((IntPtr _, int m, IntPtr _, IntPtr _, ref bool done) => { if (m == 0x31D) { events++; done = true; Clips.Changed(); } return IntPtr.Zero; });
        Clips.Listen(src.Handle);
        void Copy(string text, params (string name, byte[] v)[] marks) { var d = new DataObject(); d.SetText(text); foreach (var (n, v) in marks) d.SetData(n, new MemoryStream(v)); Clipboard.SetDataObject(d, true); Pump(250); }
        bool Has(string t) => Clips.Recent.Any(c => c.Text == t);

        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath).Equals("KeePassXC", StringComparison.OrdinalIgnoreCase))
        {
            Try("cofre", () => { Copy("senha-visivel-copiada-com-o-mouse"); Is("sem aviso, mas copiado de dentro do KeePassXC: não entra", (events > 0, Clips.Recent.Count), (true, 0)); });
            File.WriteAllLines(file, o); System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
        Try("cópias", () =>
        {
            Copy("texto comum"); Is("texto comum entra", (events > 0, Has("texto comum")), (true, true));
            int before = events;
            Copy("SENHA-FALSA-1", ("ExcludeClipboardContentFromMonitorProcessing", "1"u8.ToArray()), ("CanIncludeInClipboardHistory", new byte[4]), ("CanUploadToCloudClipboard", new byte[4]));
            Is("senha com os avisos do KeePassXC 2.8 não entra", (events > before, Has("SENHA-FALSA-1"), Clips.Recent.Count), (true, false, 1));
            Copy("SENHA-FALSA-2", ("ExcludeClipboardContentFromMonitorProcessing", "1"u8.ToArray())); Is("senha com o aviso do KeePassXC 2.7 não entra", Has("SENHA-FALSA-2"), false);
            Copy("SENHA-FALSA-3", ("CanIncludeInClipboardHistory", new byte[4])); Is("senha só com o aviso do Windows não entra", Has("SENHA-FALSA-3"), false);
            Copy("liberado", ("CanIncludeInClipboardHistory", new byte[] { 1, 0, 0, 0 })); Is("texto marcado como permitido entra", Has("liberado"), true);
            Copy("texto comum"); Is("repetido sobe, sem duplicar", (Clips.Recent[0].Text, Clips.Recent.Count), ("texto comum", 2));
            Clipboard.SetImage(Page("imagem")); Pump(500); Is("imagem entra", (Clips.Recent[0].Thumb != null, Clips.Recent[0].Png?.Length > 0), (true, true));
            var img = Clips.Recent[0]; Clips.Copy(Clips.Recent[1]); Pump(250); Is("copiar do histórico devolve o texto", Clipboard.GetText(), "texto comum"); Is("sem duplicar", Clips.Recent.Count, 3);
            Is("copiar a imagem de volta", (Clips.Copy(img), Clipboard.ContainsImage()), (true, true)); Pump(200);
            var c = Clips.Recent.First(x => x.Text == "liberado"); Clips.Toggle(c); c.Name = "chave pix"; Is("fixar tira dos recentes", (Clips.Fixed.Count, Has("liberado")), (1, false));
            // Copiado de um programa que travou: a tela não pode esperar por ele.
            var held = new Thread(() => { var d = new DataObject(); d.SetText("de um programa travado"); Clipboard.SetDataObject(d, false); Thread.Sleep(2500); var f = new DispatcherFrame(); var q = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; q.Tick += (_, _) => { q.Stop(); f.Continue = false; }; q.Start(); Dispatcher.PushFrame(f); }) { IsBackground = true }; held.SetApartmentState(ApartmentState.STA); held.Start();
            double worst = 0; bool early = false; var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < 1800) { double t0 = sw.Elapsed.TotalMilliseconds; Pump(20); worst = Math.Max(worst, sw.Elapsed.TotalMilliseconds - t0); early |= Has("de um programa travado"); }
            for (int i = 0; i < 60 && !Has("de um programa travado"); i++) Pump(50);
            Is($"quem copiou travou: a tela segue ({worst:0} ms) e o texto entra depois", (worst < 250, early, Has("de um programa travado")), (true, false, true));
            for (int i = 0; i < 80; i++) Clips.Add("n" + i); Is("limite de textos", Clips.Recent.Count(x => x.Text != null), 60);
            var s = new Search(new Apps(true).Index); s.SetText("pix"); Is("busca acha o texto pronto", s.Titles[0], "chave pix");
            foreach (var q in new[] { "metade", "janela", "copiados", "texto", "prateleira" }) { s.SetText(q); Is($"busca \"{q}\" acha a ferramenta", s.Titles.Any(t => Tools.All.Any(a => a.name == t)), true); }
            foreach (var q in new[] { "SENHA", "FALSA" }) { s.SetText(q); Is($"busca \"{q}\" não acha senha", s.Titles.Any(t => t.Contains("FALSA-")), false); }
        });
        Try("leitor", () =>
        {
            string r = Wait(Grab.Read(Page("Reunião amanhã às 15h30 na sala 204\nCódigo do pedido: 78451"))); o.Add("leitor: " + r?.Replace("\r\n", " / "));
            Is("lê texto pequeno em português", r != null && r.Contains("15h30") && r.Contains("78451") && r.Contains("Reunião"), true);
            var v = new GrabView(Page("abc")); Draw(v, 400, 1, 200); v.Select(new Rect(10, 10, 100, 50)); Is("recorte segue a escala", v.Part() != null, true); v.Select(new Rect(10, 10, 1, 1)); Is("clique sem arrastar não lê nada", v.Part() == null, true);
        });
        Try("encaixe", () =>
        {
            var w = new Window { Width = 600, Height = 400, Left = 100, Top = 100, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual }; w.Show(); Pump(200);
            var h = new WindowInteropHelper(w).Handle; var work = Native.Monitors().First(m => m.h == Native.MonitorFromWindow(h, 2)).i.Work;
            string At() { Pump(120); var s = Snap.Seen(h); return $"{s.Left},{s.Top},{s.Right},{s.Bottom}"; }
            string Want(string side, double p) { var a = Snap.Area(work, side, p); return $"{a.Left},{a.Top},{a.Right},{a.Bottom}"; }
            Snap.Cycle(h, "esquerda"); Is("metade esquerda", At(), Want("esquerda", .5)); Snap.Cycle(h, "esquerda"); Is("repetir: um terço", At(), Want("esquerda", 1 / 3.0)); Snap.Cycle(h, "esquerda"); Is("repetir: dois terços", At(), Want("esquerda", 2 / 3.0)); Snap.Cycle(h, "esquerda"); Is("repetir: volta à metade", At(), Want("esquerda", .5));
            Snap.Cycle(h, "direita"); Is("metade direita", At(), Want("direita", .5)); Snap.Do(h, "meio", 1 / 3.0); Is("terço do meio", At(), Want("meio", 1 / 3.0));
            Snap.Max(h); Pump(200); Is("maximiza", Native.IsZoomed(h), true); Snap.Do(h, "direita", 1 / 3.0); Is("encaixa vindo de maximizada", At(), Want("direita", 1 / 3.0));
            var first = Native.MonitorFromWindow(h, 2); int n = Native.Monitors().Count; Snap.Other(h); Pump(200); Is($"vai para a outra tela ({n} telas)", Native.MonitorFromWindow(h, 2) != first, n > 1); w.Close();
        });
        Try("som", () => { var a = Sound.Apps(); o.Add("programas com som: " + string.Join(" | ", a.Select(x => $"{x.Name} {x.Level}%"))); if (a.Count > 0) { Sound.SetApp(a[0].Path, a[0].Level); Is("volume por programa responde", Sound.Apps().First(x => x.Path == a[0].Path).Level, a[0].Level); } });
        Try("arquivos", () =>
        {
            string d = Path.Combine(Path.GetTempPath(), "arq-teste"); Directory.CreateDirectory(d);
            string txt = Path.Combine(d, "nota.txt"), png = Path.Combine(d, "foto.png"), pdf = Path.Combine(d, "doc.pdf"), zip = Path.Combine(d, "pacote.zip");
            File.WriteAllText(txt, "olá"); using (var f = File.Create(png)) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(Page("foto"))); e.Save(f); } File.WriteAllText(pdf, "x"); File.WriteAllText(zip, "x");
            Shelf.Add(new[] { txt, png, txt, Path.Combine(d, "nao-existe") }); Is("prateleira: sem repetir e sem inexistente", Shelf.Files.Count, 2);
            Shelf.Remove(png); Is("tirar da prateleira não apaga o arquivo", (Shelf.Files.Count, File.Exists(png)), (1, true)); Shelf.Clear();
            foreach (var f in new[] { txt, png, pdf, zip }) File.Delete(f); Directory.Delete(d);
        });
        Try("painéis", () =>
        {
            foreach (var (n, make) in new (string, Func<Panel>)[] { ("copiados", () => new ClipsPanel()), ("prateleira", () => new ShelfPanel()) })
            { var p = make(); Tools.Center(p); Pump(200); bool on = p.IsVisible; Panel.ShutAll(); Pump(350); Is($"painel {n} abre e fecha", (on, p.IsVisible), (true, false)); }
            Toast.Say("teste", "\uE8C8"); Pump(200);
        });
        File.WriteAllLines(file, o);
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    /// <summary>Uma imagem por ferramenta, com dados de mentira.</summary>
    public static void Photos(string dir, string[] icons)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        dir = Path.GetFullPath(dir); Clips.ReadOnly = true; var mon = Native.Monitors().First(m => (m.i.Flags & 1) != 0); var wall = Glass.Wallpaper(mon.i.Monitor);
        void Save(string name, double w, double h, params (BitmapSource img, double x, double y)[] parts)
        {
            var v = new DrawingVisual();
            using (var d = v.RenderOpen())
            {
                double k = Math.Max(w / wall.PixelWidth, h / wall.PixelHeight); d.DrawRectangle(new ImageBrush(wall) { Stretch = Stretch.UniformToFill }, null, new Rect(0, 0, w, h)); d.DrawRectangle(Look.B(8, 9, 16, 90), null, new Rect(0, 0, w, h));
                foreach (var (i, x, y) in parts) d.DrawImage(i, new Rect(double.IsNaN(x) ? (w - i.Width) / 2 : x, y, i.Width, i.Height));
            }
            var o = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32); o.Render(v);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(o)); using var f = File.Create(Path.Combine(dir, name)); e.Save(f);
        }
        BitmapSource Card(Panel p) => Draw(p.Detach(), p.Width, 2);
        double N = double.NaN;

        Clips.Fixed = new() { new Clip { Fixed = true, Name = "chave pix", Text = "exemplo@pix.com.br" }, new Clip { Fixed = true, Name = "endereço", Text = "Rua das Palmeiras, 120, ap 34, São Paulo" } };
        void Old(int min) => Clips.Recent[0].At = DateTime.Now.AddMinutes(-min);
        Clips.Add("npm run build && npm test"); Old(41); Clips.Add("Oi! Consegue me mandar o arquivo até as 18h?\nObrigado!"); Old(12); Clips.Add(wall); Old(6); Clips.Add("https://github.com/saantanavitor/arquipelago"); Old(1); Pump(300);
        var c = Card(new ClipsPanel()); Save("1-copiados.png", 600, c.Height + 30, (c, N, 10));

        var s1 = new Search(new Apps(true).Index); s1.SetText("pix"); var s2 = new Search(new Apps(true).Index); s2.SetText("janela"); var a = Card(s1); var b = Card(s2);
        Save("2-busca.png", 720, a.Height + b.Height + 10, (a, N, 5), (b, N, a.Height - 5));

        Media.Start(); Pump(1500);
        string demo = Path.Combine(dir, "demo"); Directory.CreateDirectory(demo); string pdf = Path.Combine(demo, "Contrato.pdf"), txt = Path.Combine(demo, "roteiro.txt"), png = Path.Combine(demo, "capa.png");
        File.WriteAllText(pdf, "x"); File.WriteAllText(txt, "Cena 1"); using (var f = File.Create(png)) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(wall)); e.Save(f); }
        Shelf.Add(new[] { pdf, txt, png });
        foreach (var i in icons) Tray.Icons.Add(new TrayIcon { Hwnd = (uint)Tray.Icons.Count, Exe = i, Right = i[0] == '>', Pinned = true, Image = BitmapFrame.Create(new Uri(Path.GetFullPath(i.TrimStart('>'))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad) });
        var cp = new ControlPanel(); cp.OpenMix(); Pump(600); var pc = Card(new Panel("b", cp, 320)); var sh = Card(new ShelfPanel());
        var apps = new Apps(true); var bar = new BarView(1920, Glass.Frost(wall, (int)BarView.H), mon.h, apps); bar.Row.Update(apps.Refresh(), IntPtr.Zero); var bi = Draw(bar, 1920, 2, BarView.H);
        var cut = new CroppedBitmap(bi, new Int32Rect(bi.PixelWidth - 1560, 0, 1560, bi.PixelHeight)); double H = pc.Height + 40;
        Save("3-painel-e-prateleira.png", 780, H, (cut, 0, H - 52), (pc, 780 - pc.Width + 12, H - 52 - pc.Height + 28), (sh, 0, H - 52 - sh.Height + 28));

        var page = Page("Receita da vovó\n\n500 g de farinha, 3 ovos, 1 xícara de leite.\nMisture tudo e asse por 40 minutos a 180 graus.", 760, 24); var gv = new GrabView(page); Draw(gv, 760, 1, page.Height); gv.Select(new Rect(14, 78, 600, 76)); var gi = Draw(gv, 760, 2, page.Height);
        string got = Wait(Grab.Read(gv.Part())); var tv = (FrameworkElement)Toast.View("Copiado: " + got.Replace("\r\n", " "), "\uE8C6"); tv.HorizontalAlignment = HorizontalAlignment.Center; var ti = Draw(tv, 620, 2);
        Save("4-ler-da-tela.png", 800, gi.Height + 120, (gi, 20, 20), (ti, N, gi.Height + 35));

        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }
}
