using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Barrinha de volume com ícone, nome e valor.</summary>
sealed class Slide : Grid
{
    readonly Border fill = new() { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(4), Background = Look.Accent, Height = 8 };
    readonly Grid rail = new() { Height = 20, Background = Brushes.Transparent };
    readonly TextBlock value = Look.Label("", 14, false, Look.Dim);
    readonly Action<int> set; int level; bool mute;

    public Slide(ImageSource icon, string glyph, string name, Action<int> set, Action<bool> silence)
    {
        this.set = set; Margin = new Thickness(0, 5, 0, 3);
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) }); ColumnDefinitions.Add(new ColumnDefinition());
        FrameworkElement pic = icon != null ? new Image { Source = icon, Width = 34, Height = 34 } : new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Look.Hover, Child = Look.Glyph(glyph, 16) };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        var b = Look.Button(pic, () => { mute = !mute; silence(mute); Draw(); }, new Thickness(2)); b.HorizontalAlignment = HorizontalAlignment.Left; b.VerticalAlignment = VerticalAlignment.Center; b.ToolTip = "Mudo";
        var n = Look.Label(name, 15); n.TextTrimming = TextTrimming.CharacterEllipsis; n.Margin = new Thickness(0, 0, 40, 0); value.HorizontalAlignment = HorizontalAlignment.Right;
        rail.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = Look.Hover, Height = 8 }); rail.Children.Add(fill);
        var s = new StackPanel { Children = { new Grid { Children = { n, value } }, rail } }; SetColumn(s, 1);
        Children.Add(b); Children.Add(s);
        void Go(int v) { level = Math.Clamp(v, 0, 100); if (level > 0) mute = false; set(level); Draw(); }
        void Drag(MouseEventArgs e) => Go((int)Math.Round(e.GetPosition(rail).X / rail.ActualWidth * 100));
        rail.MouseLeftButtonDown += (_, e) => { rail.CaptureMouse(); Drag(e); }; rail.MouseMove += (_, e) => { if (rail.IsMouseCaptured) Drag(e); }; rail.MouseLeftButtonUp += (_, _) => rail.ReleaseMouseCapture();
        MouseWheel += (_, e) => { Go(level + (e.Delta > 0 ? 4 : -4)); e.Handled = true; }; rail.SizeChanged += (_, _) => Draw();
    }
    public void Show(int l, bool m) { if (rail.IsMouseCaptured) return; level = l; mute = m; Draw(); }
    void Draw() { fill.Width = Math.Max(0, rail.ActualWidth * level / 100); rail.Opacity = mute ? .35 : 1; value.Text = mute ? "mudo" : level.ToString(); }
}

/// <summary>O painel lateral: modos, relógio, jogo, volumes, música e programas.</summary>
sealed class SideView : Grid
{
    public const double Wide = 452, Slim = 48;
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    readonly IntPtr monitor; readonly Modes modes;
    readonly ImageBrush frost;
    readonly TextBlock clock = Look.Label("", 62), date = Look.Label("", 15, false, Look.Dim), battery = Look.Label("", 15, false, Look.Dim);
    readonly TextBlock title = Look.Label("", 16.5), artist = Look.Label("", 14, false, Look.Dim), play = Look.Glyph("\uE768", 20), outName = Look.Label("", 14, true, Look.Dim), shelf = Look.Label("", 15.5);
    readonly Border musicCard, listCard, shelfRow, trayCard, volumeCard, projectCard, clipCard, dealCard;
    readonly StackPanel projects = new(), clips = new(), deals = new(); readonly ScrollViewer scroll; readonly double high;
    /// <summary>Um botão por aparelho de som: os ícones do TrocaFone ou, sem ele, as saídas do Windows.</summary>
    readonly WrapPanel phones = new() { Margin = new Thickness(-7, 0, 0, -3) };
    readonly StackPanel volumes = new(); readonly Grid tabs = new(); readonly WrapPanel tray = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly System.Windows.Controls.Primitives.UniformGrid games = new() { Columns = 6 }; readonly TextBlock listHead = Look.Label("", 14, true, Look.Dim);
    readonly Dictionary<string, Slide> rows = new(StringComparer.OrdinalIgnoreCase);
    readonly Grid full, slim;
    public Action<Panel, FrameworkElement> OpenPanel = (_, _) => { };
    public Action Fold = () => { };
    public ImageSource Frost { set => frost.ImageSource = value; }

    static Border Card(UIElement c, string head = null)
    {
        var s = new StackPanel(); if (head != null) { var h = Look.Label(head, 14, true, Look.Dim); h.Margin = new Thickness(0, 0, 0, 5); s.Children.Add(h); }
        s.Children.Add(c);
        return new() { Child = s, CornerRadius = new CornerRadius(18), Background = Look.B(255, 255, 255, 17), Padding = new Thickness(15, 11, 15, 11), Margin = new Thickness(0, 10, 0, 0) };
    }
    static Grid Line(FrameworkElement left, FrameworkElement mid, FrameworkElement right)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        mid.Margin = new Thickness(13, 0, 8, 0); SetColumn(mid, 1); SetColumn(right, 2); g.Children.Add(left); g.Children.Add(mid); g.Children.Add(right); return g;
    }
    static StackPanel Two(TextBlock a, TextBlock b) { a.TextTrimming = b.TextTrimming = TextTrimming.CharacterEllipsis; return new() { VerticalAlignment = VerticalAlignment.Center, Children = { a, b } }; }

    public SideView(double monWidth, double height, BitmapSource glass, IntPtr monitor, Modes modes)
    {
        this.monitor = monitor; this.modes = modes; Height = high = height; Background = null;
        // O vidro mostra o pedaço do papel de parede que está mesmo atrás do painel.
        frost = new ImageBrush(glass) { ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill, Viewport = new Rect(-10, -10, monWidth, height) };

        // Topo: modos, relógio e botões.
        int n = 0; foreach (var (m, icon, name) in new[] { (Mode.Jogo, "\uE7FC", "Jogo"), (Mode.Trabalho, "\uE821", "Trabalho"), (Mode.Livre, "\uE708", "Livre") })
        {
            var l = Look.Label(name, 15); l.Margin = new Thickness(8, 0, 0, 0); var r = Look.Row(Look.Glyph(icon, 17), l); r.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Tag = m, CornerRadius = new CornerRadius(12), Child = Look.Button(r, () => modes.Choose(m), new Thickness(4, 8, 4, 8), 12) };
            tabs.ColumnDefinitions.Add(new ColumnDefinition()); SetColumn(b, n++); tabs.Children.Add(b);
        }
        clock.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); clock.LineHeight = 66; clock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; clock.Margin = new Thickness(-3, 0, 0, 0);
        Border time = null, more = null;
        time = Look.Button(new StackPanel { Children = { clock, Look.Row(date, battery) } }, () => OpenPanel(new Panel("relogio" + monitor, new Calendar(), 292), time), new Thickness(8, 0, 12, 6), 14); time.HorizontalAlignment = HorizontalAlignment.Left; time.Margin = new Thickness(-4, 6, 0, 0); battery.Margin = new Thickness(12, 0, 0, 0);
        Border Key(string g, string tip, Action go, double size = 17) { var b = Look.Button(Look.Glyph(g, size), go, new Thickness(10), 11); b.ToolTip = tip; return b; }
        more = Key("\uE712", "Som, ferramentas e energia", () => OpenPanel(new Panel("controles" + monitor, new ControlPanel(), 320), more));
        var keys = Look.Row(Key("\uE721", "Buscar", () => BarView.Search()), more, Key("\uE76B", "Recolher o painel", () => Fold(), 21)); keys.HorizontalAlignment = HorizontalAlignment.Right; keys.VerticalAlignment = VerticalAlignment.Top; keys.Margin = new Thickness(0, 14, 0, 0);

        var cover = new Border { Width = 50, Height = 50, CornerRadius = new CornerRadius(13), Background = new LinearGradientBrush(Color.FromRgb(255, 122, 69), Color.FromRgb(138, 63, 252), 45), Child = Look.Glyph("\uEC4F", 23) };
        musicCard = Card(Line(cover, Two(title, artist), Look.Row(Key("\uE892", "Anterior", () => Media.Do(Media.Previous)), Look.Button(play, () => Media.Do(Media.Toggle), new Thickness(9), 11), Key("\uE893", "Próxima", () => Media.Do(Media.Next)))));

        outName.Margin = new Thickness(0, 0, 0, 3); outName.TextTrimming = TextTrimming.CharacterEllipsis;
        shelfRow = Look.Button(Line(Look.Glyph("\uE8B7", 19, Look.Accent), shelf, Look.Label("abrir", 14, false, Look.Dim)), () => OpenPanel(new ShelfPanel(), shelfRow), new Thickness(7, 9, 7, 9), 18); shelfRow.Margin = new Thickness(0, 10, 0, 0);
        listCard = Card(new StackPanel { Children = { listHead, new ScrollViewer { Content = games, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden } } });
        deals.Margin = new Thickness(-7, 0, -7, -5); dealCard = Card(deals); dealCard.Visibility = Visibility.Collapsed; listHead.Margin = new Thickness(0, 0, 0, 5);

        trayCard = Card(tray); volumeCard = Card(volumes, "Volumes");

        var addText = Look.Label("Adicionar projeto", 14.5, false, Look.Dim);
        var add = Look.Button(Line(Look.Glyph("\uE710", 14, Look.Dim), addText, new Border()), Projects.Pick, new Thickness(9, 8, 8, 8), 13); add.Margin = new Thickness(-7, 2, -7, -5); add.ToolTip = "Escolher a pasta de um projeto";
        projectCard = Card(new StackPanel { Children = { new ScrollViewer { Content = projects, MaxHeight = 322, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new Thickness(-7, 0, -7, 0) }, add } }, "Projetos");
        clips.Margin = new Thickness(-7, 0, -7, -4); clipCard = Card(clips, "Últimos copiados");

        var top = new StackPanel { Children = { new Border { CornerRadius = new CornerRadius(16), Background = Look.B(255, 255, 255, 18), Padding = new Thickness(5), Child = tabs }, new Grid { Children = { time, keys } }, Card(new StackPanel { Children = { outName, phones } }), projectCard, clipCard, volumeCard, musicCard, shelfRow, listCard, dealCard } };
        var body = new DockPanel(); DockPanel.SetDock(trayCard, Dock.Bottom); body.Children.Add(trayCard);
        scroll = new ScrollViewer { Content = top, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; body.Children.Add(scroll);

        full = Glassy(body, 26, new Thickness(18)); full.Margin = new Thickness(10, 10, 10, 10); full.Width = Wide - 20;
        // A tira inteira é clicável, de cima a baixo.
        var back = Look.Button(Look.Glyph("\uE76C", 22), () => Fold(), new Thickness(0), 13); back.ToolTip = "Abrir o painel";
        slim = Glassy(back, 14, new Thickness(0)); slim.Margin = new Thickness(5, 10, 3, 10); slim.Visibility = Visibility.Collapsed;
        Children.Add(full); Children.Add(slim);
        Shelf.Accept(full); Shelf.Accept(slim);
        LayoutUpdated += (_, _) => BarView.Report(tray.Children.Cast<Border>().Concat(phones.Children.Cast<Border>().Where(b => b.Tag is TrayIcon)), monitor, this);
        ShowMode(); ShowClock(true); ShowMedia(); ShowTray(); ShowTools();
    }

    Grid Glassy(UIElement c, double radius, Thickness pad)
    {
        var r = new CornerRadius(radius);
        return new Grid { Children = {
            new Border { CornerRadius = r, Background = Look.B(8, 9, 14), Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = .38 } },
            new Border { CornerRadius = r, Background = frost },
            new Border { CornerRadius = r, Background = new LinearGradientBrush(Color.FromArgb(205, 26, 28, 40), Color.FromArgb(225, 16, 17, 26), 90) },
            new Border { CornerRadius = r, BorderThickness = new Thickness(1), BorderBrush = new LinearGradientBrush(Color.FromArgb(95, 255, 255, 255), Color.FromArgb(24, 255, 255, 255), 90), Padding = pad, Child = c } } };
    }

    public bool Folded { set { full.Visibility = value ? Visibility.Collapsed : Visibility.Visible; slim.Visibility = value ? Visibility.Visible : Visibility.Collapsed; } }
    /// <summary>Altura que o conteúdo pede, para conferir se cabe na tela.</summary>
    public double Needs { get { var body = (DockPanel)((Border)full.Children[3]).Child; double sum = 58;
        // Sem isto a medida vem guardada de antes, porque uma mudança lá dentro só sobe na próxima passada da tela.
        foreach (var inner in new UIElement[] { projects, clips, deals, volumes, games, phones, tray }) for (DependencyObject e = inner; e != null && e != this; e = VisualTreeHelper.GetParent(e) ?? LogicalTreeHelper.GetParent(e)) (e as UIElement)?.InvalidateMeasure();
        foreach (FrameworkElement e in body.Children) { e.Measure(new Size(Wide - 58, double.PositiveInfinity)); sum += e.DesiredSize.Height; } body.InvalidateMeasure(); return sum; } }
    public string ListShown => listCard.Visibility == Visibility.Visible ? listHead.Text : null;
    public int GamesShown => games.Children.Count;

    void Games_()
    {
        games.Children.Clear();
        foreach (var g in Games.Recent.Where(g => g.Folder != modes.Playing?.Folder).Take(24))
        {
            var i = new Image { Source = Icons.Load(g.IconFrom) ?? Icons.Launcher(), Width = 46, Height = 46 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            var b = Look.Button(i, () => { Memory.Play(g.Folder); BarView.Run(g.Launch); }, new Thickness(5), 13); b.ToolTip = g.Name; b.HorizontalAlignment = HorizontalAlignment.Center; games.Children.Add(b);
        }
    }

    public int DealsShown => dealCard.Visibility == Visibility.Visible ? deals.Children.Cast<UIElement>().Count(e => e.Visibility == Visibility.Visible) - 1 : 0;
    public void ShowDeals()
    {
        deals.Children.Clear();
        var head = Look.Label("Promoções na Steam", 14, true, Look.Dim); head.VerticalAlignment = VerticalAlignment.Center; var line = Line(new Border(), head, Look.Button(Look.Label("ver todas", 13.5, false, Look.Dim), Deals.OpenAll, new Thickness(7, 2, 7, 3), 8)); head.Margin = new Thickness(7, 0, 0, 0); line.Margin = new Thickness(0, -3, 0, 3); deals.Children.Add(line);
        foreach (var d in Deals.Now.Take(6))
        {
            var pic = new Border { Width = 107, Height = 40, CornerRadius = new CornerRadius(7), Background = d.Image == null ? Look.Hover : new ImageBrush(d.Image) { Stretch = Stretch.UniformToFill } }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            var was = Look.Label(d.Was, 12.5, false, Look.Dim); was.TextDecorations = TextDecorations.Strikethrough; was.Margin = new Thickness(7, 0, 0, 0); was.VerticalAlignment = VerticalAlignment.Center;
            var name = Look.Label(d.Name, 14); name.TextTrimming = TextTrimming.CharacterEllipsis;
            var off = new Border { CornerRadius = new CornerRadius(7), Background = Look.B(76, 175, 80, 70), Padding = new Thickness(7, 3, 7, 4), VerticalAlignment = VerticalAlignment.Center, Child = Look.Label($"-{d.Off}%", 13.5, true, Look.B(150, 235, 150)) };
            var b = Look.Button(Line(pic, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, Look.Row(Look.Label(d.Price, 13.5, false), was) } }, off), () => Deals.Open(d), new Thickness(7, 4, 7, 4), 11); b.ToolTip = d.Name; deals.Children.Add(b);
        }
        Trim();
    }

    /// <summary>Sem jogo aberto, o modo Jogo deixa só o volume geral e mostra quantas promoções couberem sem rolar.</summary>
    void Trim()
    {
        if (dealCard == null) return;
        bool idle = modes.Now == Mode.Jogo && modes.Playing == null;
        foreach (var r in volumes.Children.Cast<UIElement>().Skip(1)) r.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
        dealCard.Visibility = idle && deals.Children.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (dealCard.Visibility != Visibility.Visible) return;
        var rows = deals.Children.Cast<UIElement>().Skip(1).ToList(); foreach (var r in rows) r.Visibility = Visibility.Visible;
        for (int i = rows.Count - 1; i >= 1 && Needs > high; i--) rows[i].Visibility = Visibility.Collapsed;
    }

    public void ShowMode()
    {
        foreach (Border b in tabs.Children) b.Background = (Mode)b.Tag == modes.Now ? Look.B(116, 126, 255, 215) : Brushes.Transparent;
        bool play = modes.Now == Mode.Jogo, work = modes.Now == Mode.Trabalho;
        projectCard.Visibility = clipCard.Visibility = work ? Visibility.Visible : Visibility.Collapsed; volumeCard.Visibility = work ? Visibility.Collapsed : Visibility.Visible;
        ShowProjects(); clipSeen = null; ShowClips();
        Games_(); listHead.Text = modes.Playing == null ? "Seus jogos" : "Outros jogos";
        listCard.Visibility = play && games.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Trim();
    }

    public int ProjectsShown => projects.Children.Count;
    public int ClipsShown => clips.Children.Count;

    public void ShowProjects()
    {
        if (modes.Now != Mode.Trabalho) return;
        projects.Children.Clear();
        if (Projects.All.Count == 0) { var none = Look.Label("Adicione a pasta de um projeto.\nDepois, um clique abre o Claude ou o DeepSeek nela.", 14, false, Look.Dim); none.Margin = new Thickness(7, 2, 0, 6); projects.Children.Add(none); }
        foreach (var p in Projects.All)
        {
            Border row = null, more = null;
            Border Go(ImageSource pic, string tip, Action go) { var i = new Image { Source = pic ?? Icons.Launcher(), Width = 30, Height = 30 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); var b = Look.Button(i, go, new Thickness(5), 11); b.ToolTip = tip; return b; }
            void Menu() => OpenPanel(new Panel("menu" + p.Folder, ProjectMenu(p, row), 270), row);
            more = Look.Button(Look.Glyph("\uE712", 13, Look.Dim), Menu, new Thickness(7), 9); more.ToolTip = "Mais opções"; more.VerticalAlignment = VerticalAlignment.Center;
            var keys = Look.Row(Go(ClaudeIcon, $"{p.Name} no Claude", () => Projects.OpenClaude(p))); if (DeepSeek.Exe != null) keys.Children.Add(Go(Icons.Load(DeepSeek.Exe), $"{p.Name} no DeepSeek", () => Projects.OpenDeepSeek(p))); keys.Children.Add(more);
            var name = Look.Label(p.Name, 16); name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center;
            row = new Border { Child = Line(new Border(), name, keys), Background = Brushes.Transparent, CornerRadius = new CornerRadius(13), Padding = new Thickness(0, 2, 2, 2), ToolTip = p.Folder }; row.MouseRightButtonUp += (_, _) => Menu();
            projects.Children.Add(row);
        }
    }
    /// <summary>Ícone do app do Claude, achado na lista de programas.</summary>
    public static ImageSource ClaudeIcon;

    UIElement ProjectMenu(Project p, Border from)
    {
        var s = new StackPanel();
        void Add(string icon, string text, Brush color, Action go) { var l = Look.Label(text, 13.5, true, color); l.Margin = new Thickness(12, 0, 0, 0); s.Children.Add(Look.Button(Look.Row(Look.Glyph(icon, 14, color), l), () => { Panel.ShutAll(); go(); }, new Thickness(10, 9, 10, 9))); }
        Add("\uE8B7", "Abrir a pasta", Look.Fg, () => BarView.Run(p.Folder));
        Add("\uE70F", "Trocar o nome", Look.Fg, () => OpenPanel(new RenamePanel(p), from));
        Add("\uE738", "Tirar da lista", Look.Warn, () => Projects.Remove(p));
        return s;
    }

    string clipSeen;
    /// <summary>Os três últimos copiados. As senhas marcadas pelos gerenciadores nunca chegam aqui.</summary>
    public void ShowClips()
    {
        if (modes.Now != Mode.Trabalho) return;
        var on = Clips.Recent.Take(3).ToList(); string now = string.Join("|", on.Select(c => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c))); if (now == clipSeen) return; clipSeen = now;
        clips.Children.Clear();
        foreach (var c in on)
        {
            FrameworkElement view;
            if (c.Text != null) { string line = string.Join("  ", c.Text.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).Take(2)); var l = Look.Label(line.Length > 120 ? line[..120] : line, 14.5, false); l.TextTrimming = TextTrimming.CharacterEllipsis; view = l; }
            else view = Line(Look.Glyph("\uEB9F", 16, Look.Dim), Look.Label("Imagem " + c.Size, 14.5, false), new Border());
            var b = Look.Button(view, () => { bool ok = Clips.Copy(c); Toast.Say(ok ? "Copiado. É só colar com Ctrl + V" : "Não deu para copiar. Tente de novo", "\uE8C8"); }, new Thickness(8, 6, 8, 6)); b.ToolTip = "Copiar de novo"; clips.Children.Add(b);
        }
        if (on.Count == 0) { var none = Look.Label("O que você copiar aparece aqui", 14, false, Look.Dim); none.Margin = new Thickness(7, 2, 0, 4); clips.Children.Add(none); }
        else clips.Children.Add(Look.Button(Look.Label("Ver todos", 13.5, false, Look.Dim), () => Tools.Center(new ClipsPanel()), new Thickness(8, 5, 8, 5)));
    }


    public void ShowClock(bool slow)
    {
        var n = DateTime.Now; clock.Text = n.ToString("HH:mm"); date.Text = n.ToString("dddd, d 'de' MMMM", Pt);
        if (slow) battery.Text = Stats.Battery() is { } b ? $"{b.level}%{(b.charging ? " carregando" : "")}" : "";
    }

    public void ShowMedia()
    {
        var t = Media.Now; musicCard.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; if (t == null) return;
        title.Text = t.Title; artist.Text = t.Artist; artist.Visibility = t.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed; play.Text = t.Playing ? "\uE769" : "\uE768";
    }

    /// <summary>Geral, jogo, conversa e os outros programas com som: quatro no máximo.</summary>
    public void ShowSound((int level, bool mute)? all, List<Sound.App> apps, List<Sound.Output> outs)
    {
        string dir = modes.Playing?.Folder;
        int Rank(Sound.App a) => dir != null && a.Path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) ? 0 : a.Path.EndsWith("\\Discord.exe", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        var pick = apps.Where(a => a.Path != "").OrderBy(Rank).ThenBy(a => a.Name).Take(3).ToList();
        var want = new List<string> { "geral" }; want.AddRange(pick.Select(a => Rank(a) + a.Path));
        foreach (var gone in rows.Keys.Except(want, StringComparer.OrdinalIgnoreCase).ToList()) { volumes.Children.Remove(rows[gone]); rows.Remove(gone); }
        if (!rows.ContainsKey("geral")) rows["geral"] = new Slide(null, "\uE995", "Geral", Sound.Set, _ => Sound.ToggleMute());
        foreach (var a in pick)
        {
            string k = Rank(a) + a.Path;
            if (!rows.ContainsKey(k)) rows[k] = new Slide(Icons.Load(a.Path), "\uE7F5", Rank(a) switch { 0 => "Jogo", 1 => "Conversa", _ => a.Name }, v => Sound.SetApp(a.Path, v), m => Sound.MuteApp(a.Path, m));
            rows[k].Show(a.Level, a.Mute);
        }
        if (all is { } v) rows["geral"].Show(v.level, v.mute);
        for (int i = 0; i < want.Count; i++) { var r = rows[want[i]]; if (volumes.Children.IndexOf(r) != i) { volumes.Children.Remove(r); volumes.Children.Insert(i, r); } }
        outName.Text = outs.FirstOrDefault(o => o.InUse)?.Name ?? "Sem saída de som"; this.outs = outs;
        if (!Phones.Any()) ShowOutputs();
        Trim();
    }
    List<Sound.Output> outs = new();
    static IEnumerable<TrayIcon> Phones => Tray.Icons.Where(i => i.Right && i.Pinned && !i.Hidden && i.Image != null);
    public int PhonesShown => phones.Children.Count;

    // Sem o TrocaFone: um botão por saída do Windows, a em uso acesa.
    void ShowOutputs()
    {
        phones.Children.Clear();
        foreach (var o in outs.OrderBy(o => o.Name))
        {
            string glyph = System.Text.RegularExpressions.Regex.IsMatch(o.Name, "fone|head|ear", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "\uE7F6" : "\uE7F5";
            var b = Look.Button(Look.Glyph(glyph, 24, o.InUse ? Look.Accent : Look.Dim), () => { Sound.Choose(o.Id); outs = outs.Select(x => x with { InUse = x.Id == o.Id }).ToList(); outName.Text = o.Name; ShowOutputs(); }, new Thickness(10, 9, 10, 9), 13);
            b.ToolTip = o.Name; phones.Children.Add(b);
        }
    }
    public List<string> VolumeKeys => volumes.Children.Cast<Slide>().Select(s => rows.First(r => r.Value == s).Key).ToList();

    public void ShowTray()
    {
        BarView.Fill(tray, Tray.Icons.Where(i => !i.Right && i.Pinned && !i.Hidden && i.Image != null).ToList()); trayCard.Visibility = tray.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var on = Phones.ToList(); if (on.Count == 0) { ShowOutputs(); return; }
        if (phones.Children.Cast<Border>().Any(b => b.Tag is not TrayIcon)) phones.Children.Clear();
        BarView.Fill(phones, on, 28, 9);
    }

    public void ShowTools()
    {
        int n = Shelf.Files.Count; shelfRow.Visibility = n > 0 ? Visibility.Visible : Visibility.Collapsed; shelf.Text = n == 1 ? "1 arquivo na prateleira" : $"{n} arquivos na prateleira";
    }
}

/// <summary>A janela do painel, presa na borda esquerda do monitor.</summary>
sealed class SideWindow : Docked
{
    public readonly SideView View;
    /// <summary>Painel no lugar da barra. Guardado em opcoes.json.</summary>
    public static bool On { get => Force || Prefs.Get("painel"); set { Prefs.Set("painel", value); Changed?.Invoke(); } }
    public static event Action Changed;
    public static bool Force; // só nos testes

    readonly Modes modes; readonly double zoom; bool folded;
    protected override int Edge => 0;
    protected override int Thick => (int)Math.Round((folded ? SideView.Slim : SideView.Wide) * zoom * scale);

    /// <summary>O monitor mais largo; durante um jogo, um que não seja o dele.</summary>
    public static (IntPtr h, Native.MONITORINFOEX i) Pick(List<(IntPtr h, Native.MONITORINFOEX i)> all, IntPtr game) =>
        all.OrderBy(m => all.Count > 1 && m.h == game).ThenByDescending(m => m.i.Monitor.Width).ThenBy(m => m.i.Flags & 1).First();

    public SideWindow(IntPtr monitor, Native.RECT mon, double scale, Modes modes, int offset) : base(monitor, mon, scale, offset)
    {
        this.modes = modes; Title = "Arquipelago painel lateral";
        double high = mon.Height / scale; zoom = Math.Clamp(high / 1080, .6, 1.25); folded = offset == 0 && Prefs.Get("recolhido");
        Content = View = new SideView(mon.Width / scale / zoom, high / zoom, Frosted(), monitor, modes) { LayoutTransform = new ScaleTransform(zoom, zoom), Folded = folded, HorizontalAlignment = HorizontalAlignment.Left };
        View.Fold = () => { folded = !folded; if (offset == 0) Prefs.Set("recolhido", folded); View.Folded = folded; Fit(); Put(); Reserve(); };
        View.OpenPanel = (p, from) =>
        {
            var at = from.TranslatePoint(default, this); double x = Left + ActualWidth - 24;
            p.ContentRendered += (_, _) => p.Top = Math.Max(Top, Math.Min(p.Top, Top + Height - p.ActualHeight));
            p.Open(x + p.Width / 2, Top + at.Y - 12, x, mon.Right / scale);
        };
        Fit();
        modes.Changed += Turn; Media.Changed += Song; Projects.Changed += View.ShowProjects; Deals.Changed += View.ShowDeals; View.ShowDeals();
    }
    void Fit() { var s = Spot; Left = s.Left / scale; Top = s.Top / scale; Width = s.Width / scale; Height = s.Height / scale; }
    BitmapSource Frosted() => Glass.Frost(Glass.Wallpaper(mon), mon.Height);
    void Turn() => View.ShowMode();
    void Song() => Dispatcher.BeginInvoke(View.ShowMedia);
    protected override void Leave() { modes.Changed -= Turn; Media.Changed -= Song; Projects.Changed -= View.ShowProjects; Deals.Changed -= View.ShowDeals; }

    public override void Repaint() => View.Frost = Frosted();
    bool busy;
    public override void Pulse(bool slow)
    {
        View.ShowClock(slow); View.ShowClips();
        if (slow && !folded && modes.Now == Mode.Jogo && modes.Playing == null) Deals.Refresh();
        if (busy || !slow) return;
        busy = true; // a lista de programas com som pode demorar: fora da tela, para nada engasgar
        Task.Run(() => (Sound.Read(), Sound.Apps(), Sound.Outputs())).ContinueWith(t => Dispatcher.BeginInvoke(() => { busy = false; if (t.IsCompletedSuccessfully) View.ShowSound(t.Result.Item1, t.Result.Item2, t.Result.Item3); }));
    }
    public override void ShowTray() => View.ShowTray();
    public override void ShowTools() => View.ShowTools();
}
