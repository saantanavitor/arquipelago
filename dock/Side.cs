using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Volume de um programa: só o ícone e o número. A rodinha muda, o clique silencia.</summary>
sealed class Knob : Border
{
    readonly TextBlock value = Look.Label("", 12.5, false, Look.Dim); readonly FrameworkElement pic;
    readonly Action<int> set; readonly Action<bool> silence; readonly string name; int level; bool mute; DateTime touched;
    public string Text => value.Text;

    public Knob(ImageSource icon, string glyph, string name, Action<int> set, Action<bool> silence)
    {
        this.set = set; this.silence = silence; this.name = name; Margin = new Thickness(0, 0, 4, 0);
        pic = icon != null ? new Image { Source = icon, Width = 34, Height = 34 } : new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = Look.Hover, Child = Look.Glyph(glyph, 16) };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
        value.HorizontalAlignment = HorizontalAlignment.Center; value.Margin = new Thickness(0, 3, 0, 0);
        Child = Look.Button(new StackPanel { Width = 38, Children = { pic, value } }, () => { touched = DateTime.UtcNow; mute = !mute; silence(mute); Draw(); }, new Thickness(6, 6, 6, 4), 12);
        ToolTipService.SetInitialShowDelay(this, 350);
        MouseWheel += (_, e) => { Turn(e.Delta > 0 ? 1 : -1); e.Handled = true; };
    }
    /// <summary>Um passo da rodinha: 5 para cima ou para baixo.</summary>
    public void Turn(int way)
    {
        if (mute && way < 0) return; // baixar o que está mudo não pode fazer o som voltar
        touched = DateTime.UtcNow; level = Math.Clamp(way > 0 ? (level / 5 + 1) * 5 : (level - 1) / 5 * 5, 0, 100);
        if (mute) { mute = false; silence(false); }
        set(level); Draw();
    }
    // Logo depois de mexer, a leitura do Windows ainda pode ser a antiga.
    public void Show(int l, bool m) { if ((DateTime.UtcNow - touched).TotalSeconds < 2) return; level = l; mute = m; Draw(); }
    void Draw() { pic.Opacity = mute ? .35 : 1; value.Text = mute ? "mudo" : level.ToString(); ToolTip = name + "\nRodinha muda o volume, clique silencia"; }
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
    readonly Border musicCard, listCard, shelfRow, trayCard, volumeCard, projectCard, clipCard, openCard;
    readonly Border cover; Media.Art shown;
    readonly StackPanel projects = new(), clips = new(); readonly ScrollViewer scroll;
    /// <summary>Um botão por aparelho de som: os ícones do TrocaFone ou, sem ele, as saídas do Windows.</summary>
    readonly WrapPanel phones = new() { Margin = new Thickness(-7, 0, 0, -3) };
    readonly StackPanel volumes = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-7, 0, 0, 0) }; readonly Grid tabs = new(); readonly WrapPanel tray = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly System.Windows.Controls.Primitives.UniformGrid games = new() { Columns = 6 }, opened = new() { Columns = 6 }; readonly TextBlock listHead = Look.Label("", 14, true, Look.Dim);
    readonly Dictionary<string, Knob> rows = new(StringComparer.OrdinalIgnoreCase);
    readonly Grid full, slim;
    public readonly Disks Drives = new(); readonly StackPanel topKeys;
    /// <summary>Folga entre os botões de cima e os discos.</summary>
    public double DriveGap => Drives.TranslatePoint(default, this).Y - topKeys.TranslatePoint(new Point(0, topKeys.ActualHeight - 8), this).Y;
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
        this.monitor = monitor; this.modes = modes; Height = height; Background = null;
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
        var keys = Look.Row(Key("\uE721", "Buscar", () => BarView.Search()), more, Key("\uE76B", "Recolher o painel", () => Fold(), 21)); keys.HorizontalAlignment = HorizontalAlignment.Right; keys.VerticalAlignment = VerticalAlignment.Top; keys.Margin = new Thickness(0, 5, 0, 0);

        cover = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(12) }; RenderOptions.SetBitmapScalingMode(cover, BitmapScalingMode.HighQuality);
        musicCard = Card(Line(cover, Two(title, artist), Look.Row(Key("\uE892", "Anterior", () => Media.Do(Media.Previous)), Look.Button(play, () => Media.Do(Media.Toggle), new Thickness(9), 11), Key("\uE893", "Próxima", () => Media.Do(Media.Next)))));
        musicCard.Padding = new Thickness(10, 10, 8, 10); musicCard.ClipToBounds = true; RenderOptions.SetBitmapScalingMode(musicCard, BitmapScalingMode.HighQuality); Art(null);

        outName.Margin = new Thickness(0, 0, 0, 3); outName.TextTrimming = TextTrimming.CharacterEllipsis;
        shelfRow = Look.Button(Line(Look.Glyph("\uE8B7", 19, Look.Accent), shelf, Look.Label("abrir", 14, false, Look.Dim)), () => OpenPanel(new ShelfPanel(), shelfRow), new Thickness(7, 9, 7, 9), 18); shelfRow.Margin = new Thickness(0, 10, 0, 0);
        Border plus = null; var plusText = Look.Label("adicionar", 13.5, false, Look.Dim); plusText.Margin = new Thickness(5, 0, 0, 0);
        plus = Look.Button(Look.Row(Look.Glyph("\uE710", 11, Look.Dim), plusText), () => OpenPanel(new GamePanel(), plus), new Thickness(7, 2, 7, 3), 8); plus.HorizontalAlignment = HorizontalAlignment.Right; plus.Margin = new Thickness(0, -3, -7, 2); plus.ToolTip = "Pôr um jogo na lista";
        listCard = Card(new StackPanel { Children = { new Grid { Children = { listHead, plus } }, new ScrollViewer { Content = games, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden } } });

        openCard = Card(new ScrollViewer { Content = opened, MaxHeight = 64, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden }, "Apps abertos"); openCard.Visibility = Visibility.Collapsed;
        trayCard = Card(tray); volumeCard = Card(volumes); volumeCard.Padding = new Thickness(15, 7, 15, 6);

        var addText = Look.Label("Adicionar projeto", 14.5, false, Look.Dim);
        var add = Look.Button(Line(Look.Glyph("\uE710", 14, Look.Dim), addText, new Border()), Projects.Pick, new Thickness(9, 8, 8, 8), 13); add.Margin = new Thickness(-7, 2, -7, -5); add.ToolTip = "Escolher a pasta de um projeto";
        projectCard = Card(new StackPanel { Children = { new ScrollViewer { Content = projects, MaxHeight = 308, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new Thickness(-7, 0, -7, 0) }, add } }, "Projetos");
        clips.Margin = new Thickness(-7, 0, -7, -4); clipCard = Card(clips, "Últimos copiados");

        // Discos no espaço livre ao lado da data. Com bateria, a linha da data é mais comprida: eles descem para uma linha própria.
        bool below = Stats.Battery() != null; Drives.HorizontalAlignment = below ? HorizontalAlignment.Left : HorizontalAlignment.Right; Drives.VerticalAlignment = VerticalAlignment.Bottom; Drives.Margin = below ? new Thickness(-1, 0, 0, 0) : new Thickness(0, 0, -5, 5);
        topKeys = keys; var head = new Grid { Children = { time, keys } }; if (!below) head.Children.Insert(1, Drives);
        var top = new StackPanel { Children = { new Border { CornerRadius = new CornerRadius(16), Background = Look.B(255, 255, 255, 18), Padding = new Thickness(5), Child = tabs }, head, Card(new StackPanel { Children = { outName, phones } }), projectCard, volumeCard, clipCard, musicCard, shelfRow, listCard, openCard } };
        var body = new DockPanel(); DockPanel.SetDock(trayCard, Dock.Bottom); body.Children.Add(trayCard);
        scroll = new ScrollViewer { Content = top, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false }; body.Children.Add(scroll);

        if (below) top.Children.Insert(2, Drives);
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
        foreach (var inner in new UIElement[] { projects, clips, volumes, games, opened, phones, tray }) for (DependencyObject e = inner; e != null && e != this; e = VisualTreeHelper.GetParent(e) ?? LogicalTreeHelper.GetParent(e)) (e as UIElement)?.InvalidateMeasure();
        foreach (FrameworkElement e in body.Children) { e.Measure(new Size(Wide - 58, double.PositiveInfinity)); sum += e.DesiredSize.Height; } body.InvalidateMeasure(); return sum; } }
    public string ListShown => listCard.Visibility == Visibility.Visible ? listHead.Text : null;
    public int GamesShown => games.Children.Count;

    void Games_()
    {
        games.Children.Clear(); if (modes.Now != Mode.Jogo) return; // a lista só aparece no Jogo
        foreach (var g in Games.Recent.Where(g => g.Id != modes.Playing?.Id).Take(24))
        {
            var i = new Image { Source = Icons.Load(g.IconFrom) ?? Icons.Launcher(), Width = 46, Height = 46 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            var b = Look.Button(i, () => { Memory.Play(g.Id); BarView.Run(g.Launch); }, new Thickness(5), 13); b.ToolTip = g.Name + "\nBotão direito para tirar da lista"; b.MouseRightButtonUp += (_, _) => OpenPanel(new Panel("jogo" + g.Id, GameMenu(g), 260), b); b.HorizontalAlignment = HorizontalAlignment.Center; games.Children.Add(b);
        }
    }

    List<DockApp> apps = new(); string appSeen;
    public int AppsShown => openCard.Visibility == Visibility.Visible ? opened.Children.Count : 0;

    /// <summary>O que está aberto além do jogo, para voltar com um clique. Só refaz quando algo abre ou fecha.</summary>
    public void ShowApps(List<DockApp> list)
    {
        apps = list; string dir = modes.Playing?.Folder;
        bool Playing(DockApp a) => dir != null && a.Windows.Any(h => Native.ExeOf(h)?.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) == true);
        string now = modes.Now + dir + string.Join("|", list.Where(a => a.Windows.Count > 0).Select(a => a.Key + string.Join(",", a.Windows))); if (now == appSeen) return; appSeen = now;
        var on = modes.Now != Mode.Jogo ? new() : list.Where(a => a.Windows.Count > 0 && !Playing(a)).ToList();
        openCard.Visibility = on.Count > 0 ? Visibility.Visible : Visibility.Collapsed; opened.Children.Clear();
        bool many = on.Count > 6; opened.Columns = many ? 8 : 6; double size = many ? 28 : 34; // muitos: menores, oito por fileira; a segunda aparece pela metade e rola
        foreach (var a in on)
        {
            var i = new Image { Source = a.Icon ?? Icons.Launcher(), Width = size, Height = size }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            // Um ponto por janela, como na dock.
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            for (int n = 0; n < Math.Min(a.Windows.Count, 4); n++) dots.Children.Add(new Border { Width = 4, Height = 3, CornerRadius = new CornerRadius(1.5), Background = Look.Dim, Margin = new Thickness(1.5, 0, 1.5, 0) });
            Border b = null; void List() => OpenPanel(new Panel("app" + a.Key, AppMenu(a), 320), b);
            b = Look.Button(new StackPanel { Children = { i, dots } }, () => { if (a.Windows.Count == 1) AppRow.Show(a.Windows[0]); else if (a.Windows.Count > 1) List(); }, new Thickness(8, 5, 8, 3), 13);
            b.ToolTip = a.Name + "\nBotão direito para fechar"; b.MouseRightButtonUp += (_, _) => List(); b.HorizontalAlignment = HorizontalAlignment.Center; opened.Children.Add(b);
        }
    }

    /// <summary>As janelas do app, cada uma pelo título, e o fechar.</summary>
    static UIElement AppMenu(DockApp a)
    {
        var s = new StackPanel(); var all = a.Windows.ToList();
        void Add(string icon, string text, Brush color, Action go) { var l = Look.Label(text, 13.5, true, color); l.TextTrimming = TextTrimming.CharacterEllipsis; s.Children.Add(Look.Button(Line(Look.Glyph(icon, 14, color), l, new Border()), () => { Panel.ShutAll(); go(); }, new Thickness(10, 9, 4, 9))); }
        foreach (var h in all.Take(8)) Add("\uE737", Native.Title(h), Look.Fg, () => AppRow.Show(h));
        Add("\uE8BB", all.Count > 1 ? $"Fechar as {all.Count} janelas" : "Fechar " + a.Name, Look.Warn, () => { foreach (var h in all) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); });
        return s;
    }

    static UIElement GameMenu(Game g)
    {
        var name = Look.Label(g.Name, 14); name.TextTrimming = TextTrimming.CharacterEllipsis; name.Margin = new Thickness(10, 2, 10, 6); var l = Look.Label("Tirar da lista", 13.5, true, Look.Warn); l.Margin = new Thickness(12, 0, 0, 0);
        return new StackPanel { Children = { name, Look.Button(Look.Row(Look.Glyph("\uE738", 14, Look.Warn), l), () => { Panel.ShutAll(); Games.Remove(g); }, new Thickness(10, 9, 10, 9)) } };
    }

    public void ShowMode()
    {
        foreach (Border b in tabs.Children) b.Background = (Mode)b.Tag == modes.Now ? Look.B(116, 126, 255, 215) : Brushes.Transparent;
        bool play = modes.Now == Mode.Jogo, work = modes.Now == Mode.Trabalho;
        projectCard.Visibility = work ? Visibility.Visible : Visibility.Collapsed; volumeCard.Visibility = work ? Visibility.Collapsed : Visibility.Visible;
        ShowProjects(); clipSeen = null; ShowClips();
        Games_(); listHead.Text = modes.Playing == null ? "Seus jogos" : "Outros jogos";
        listCard.Visibility = play ? Visibility.Visible : Visibility.Collapsed; ShowApps(apps);
    }

    public int ProjectsShown => projects.Children.Count;
    public int ClipsShown => clipCard.Visibility == Visibility.Visible ? clips.Children.Count : 0;
    public string FirstClip => ((clips.Children[0] as Border)?.Child as TextBlock)?.Text;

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

    void Art(Media.Art a)
    {
        if (a != null && a == shown) return; shown = a;
        cover.Child = a == null ? Look.Glyph("\uEC4F", 28) : null;
        cover.Background = a == null ? new LinearGradientBrush(Color.FromRgb(255, 122, 69), Color.FromRgb(138, 63, 252), 45) : new ImageBrush(a.Image) { Stretch = Stretch.UniformToFill };
        // O cartão pega as cores da capa.
        musicCard.Background = a == null ? Look.B(255, 255, 255, 17) : new ImageBrush(a.Tint) { Stretch = Stretch.Fill, Opacity = .3 };
    }
    // Há títulos com quebra de linha, que esticariam o cartão.
    static string OneLine(string s) => string.Join(" ", (s ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
    public string TitleShown => title.Text;
    public bool HasCover => shown != null;

    public void ShowMedia()
    {
        Art(Media.Cover);
        var t = Media.Now; musicCard.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible; if (t == null) return;
        title.Text = OneLine(t.Title); artist.Text = OneLine(t.Artist); artist.Visibility = t.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed; play.Text = t.Playing ? "\uE769" : "\uE768";
    }

    /// <summary>Geral, jogo, conversa e os outros programas com som: seis no máximo.</summary>
    public void ShowSound((int level, bool mute)? all, List<Sound.App> apps, List<Sound.Output> outs)
    {
        string dir = modes.Playing?.Folder;
        int Rank(Sound.App a) => dir != null && a.Path.StartsWith(dir + "\\", StringComparison.OrdinalIgnoreCase) ? 0 : a.Path.EndsWith("\\Discord.exe", StringComparison.OrdinalIgnoreCase) ? 1 : 2;
        var pick = apps.Where(a => a.Path != "").OrderBy(Rank).ThenBy(a => a.Name).Take(5).ToList();
        var want = new List<string> { "geral" }; want.AddRange(pick.Select(a => Rank(a) + a.Path));
        foreach (var gone in rows.Keys.Except(want, StringComparer.OrdinalIgnoreCase).ToList()) { volumes.Children.Remove(rows[gone]); rows.Remove(gone); }
        if (!rows.ContainsKey("geral")) rows["geral"] = new Knob(null, "\uE995", "Geral", Sound.Set, Sound.Mute);
        foreach (var a in pick)
        {
            string k = Rank(a) + a.Path;
            if (!rows.ContainsKey(k)) rows[k] = new Knob(Icons.Load(a.Path), "\uE7F5", Rank(a) switch { 0 => "Jogo", 1 => "Conversa", _ => a.Name }, v => Sound.SetApp(a.Path, v), m => Sound.MuteApp(a.Path, m));
            rows[k].Show(a.Level, a.Mute);
        }
        if (all is { } v) rows["geral"].Show(v.level, v.mute);
        for (int i = 0; i < want.Count; i++) { var r = rows[want[i]]; if (volumes.Children.IndexOf(r) != i) { volumes.Children.Remove(r); volumes.Children.Insert(i, r); } }
        outName.Text = outs.FirstOrDefault(o => o.InUse)?.Name ?? "Sem saída de som"; this.outs = outs;
        if (!Phones.Any()) ShowOutputs();
    }
    List<Sound.Output> outs = new();
    static IEnumerable<TrayIcon> Phones => Tray.Icons.Where(i => i.Right && i.Pinned && !i.Hidden && i.Image != null);
    public int PhonesShown => phones.Children.Count;

    // Sem o TrocaFone: um botão por saída do Windows, a em uso acesa.
    string outSeen;
    void ShowOutputs()
    {
        string now = string.Join("|", outs.Select(o => o.Id + o.Name + o.InUse)); if (now == outSeen && !phones.Children.Cast<Border>().Any(b => b.Tag is TrayIcon)) return; outSeen = now;
        phones.Children.Clear();
        foreach (var o in outs.OrderBy(o => o.Name))
        {
            string glyph = System.Text.RegularExpressions.Regex.IsMatch(o.Name, "fone|head|ear", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "\uE7F6" : "\uE7F5";
            var b = Look.Button(Look.Glyph(glyph, 24, o.InUse ? Look.Accent : Look.Dim), () => { Sound.Choose(o.Id); outs = outs.Select(x => x with { InUse = x.Id == o.Id }).ToList(); outName.Text = o.Name; ShowOutputs(); }, new Thickness(10, 9, 10, 9), 13);
            b.ToolTip = o.Name; phones.Children.Add(b);
        }
    }
    public List<string> VolumeKeys => volumes.Children.Cast<Knob>().Select(s => rows.First(r => r.Value == s).Key).ToList();

    public void ShowTray()
    {
        BarView.Fill(tray, Tray.Icons.Where(i => !i.Right && i.Pinned && !i.Hidden && i.Image != null).ToList()); trayCard.Visibility = tray.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var on = Phones.ToList(); if (on.Count == 0) { ShowOutputs(); return; }
        if (phones.Children.Cast<Border>().Any(b => b.Tag is not TrayIcon)) phones.Children.Clear(); outSeen = null;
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
        modes.Changed += Turn; Media.Changed += Song; Projects.Changed += View.ShowProjects; Games.Changed += View.ShowMode;
    }
    void Fit() { var s = Spot; Left = s.Left / scale; Top = s.Top / scale; Width = s.Width / scale; Height = s.Height / scale; }
    BitmapSource Frosted() => Glass.Frost(Glass.Wallpaper(mon), mon.Height);
    void Turn() => View.ShowMode();
    void Song() => Dispatcher.BeginInvoke(View.ShowMedia);
    protected override void Leave() { modes.Changed -= Turn; Media.Changed -= Song; Projects.Changed -= View.ShowProjects; Games.Changed -= View.ShowMode; }

    public override void Repaint() => View.Frost = Frosted();
    bool busy, reading; DateTime disks;
    public override void Pulse(bool slow)
    {
        View.ShowClock(slow); View.ShowClips();
        if (folded || !Native.IsWindowVisible(hwnd)) return; // recolhido ou escondido por um jogo: nada a mostrar, e o disco não é acordado
        if (!reading && DateTime.UtcNow - disks > TimeSpan.FromMinutes(1))
        {
            reading = true; disks = DateTime.UtcNow;
            Task.Run(Disks.Read).ContinueWith(t => Dispatcher.BeginInvoke(() => { reading = false; if (t.IsCompletedSuccessfully) View.Drives.Show(t.Result); }));
        }
        if (busy || !slow) return;
        busy = true; // a lista de programas com som pode demorar: fora da tela, para nada engasgar
        Task.Run(() => (Sound.Read(), Sound.Apps(), Sound.Outputs())).ContinueWith(t => Dispatcher.BeginInvoke(() => { busy = false; if (t.IsCompletedSuccessfully) View.ShowSound(t.Result.Item1, t.Result.Item2, t.Result.Item3); }));
    }
    public override void Update(List<DockApp> list, IntPtr front, List<IntPtr> order) { base.Update(list, front, order); View.ShowApps(list); }
    public override void ShowTray() => View.ShowTray();
    public override void ShowTools() => View.ShowTools();
}
