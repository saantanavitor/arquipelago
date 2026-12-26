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
    public const double Wide = 452, Slim = 30;
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    readonly IntPtr monitor; readonly Modes modes;
    readonly ImageBrush frost;
    public readonly AppRow Row;
    readonly TextBlock clock = Look.Label("", 62), date = Look.Label("", 15, false, Look.Dim), battery = Look.Label("", 15, false, Look.Dim);
    readonly TextBlock gameName = Look.Label("", 18), gameTime = Look.Label("", 14.5, false, Look.Dim), title = Look.Label("", 16.5), artist = Look.Label("", 14, false, Look.Dim), play = Look.Glyph("\uE768", 20), outName = Look.Label("", 15.5), awake = Look.Label("", 15.5), awakeKey = Look.Label("", 14, false, Look.Dim), shelf = Look.Label("", 15.5);
    readonly Image gameIcon = new() { Width = 62, Height = 62 };
    readonly Border gameCard, musicCard, listCard, shelfRow;
    readonly StackPanel volumes = new(); readonly Grid tabs = new(); readonly WrapPanel tray = new() { HorizontalAlignment = HorizontalAlignment.Center };
    readonly UniformRow games = new(); readonly TextBlock listHead = Look.Label("", 14, true, Look.Dim);
    readonly Dictionary<string, Slide> rows = new(StringComparer.OrdinalIgnoreCase);
    readonly Grid full, slim;
    public Action<Panel, FrameworkElement> OpenPanel = (_, _) => { };
    public Action Fold = () => { };
    public ImageSource Frost { set => frost.ImageSource = value; }

    sealed class UniformRow : System.Windows.Controls.Primitives.UniformGrid { public UniformRow() { Rows = 1; } }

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

    public SideView(double monWidth, double height, BitmapSource glass, IntPtr monitor, Apps apps, Modes modes)
    {
        this.monitor = monitor; this.modes = modes; Height = height; Background = null;
        // O vidro mostra o pedaço do papel de parede que está mesmo atrás do painel.
        frost = new ImageBrush(glass) { ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill, Viewport = new Rect(-10, -10, monWidth, height) };

        // Topo: modos, relógio e botões.
        int n = 0; foreach (var (m, icon, name) in new[] { (Mode.Jogo, "\uE7FC", "Jogo"), (Mode.Livre, "\uE708", "Livre") })
        {
            var l = Look.Label(name, 15); l.Margin = new Thickness(8, 0, 0, 0); var r = Look.Row(Look.Glyph(icon, 17), l); r.HorizontalAlignment = HorizontalAlignment.Center;
            var b = new Border { Tag = m, CornerRadius = new CornerRadius(12), Child = Look.Button(r, () => modes.Choose(m), new Thickness(8, 8, 8, 8), 12) };
            tabs.ColumnDefinitions.Add(new ColumnDefinition()); SetColumn(b, n++); tabs.Children.Add(b);
        }
        clock.FontFamily = new FontFamily("Segoe UI Variable Display, Segoe UI"); clock.LineHeight = 66; clock.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; clock.Margin = new Thickness(-3, 0, 0, 0);
        Border time = null, more = null;
        time = Look.Button(new StackPanel { Children = { clock, Look.Row(date, battery) } }, () => OpenPanel(new Panel("relogio" + monitor, new Calendar(), 292), time), new Thickness(8, 0, 12, 6), 14); time.HorizontalAlignment = HorizontalAlignment.Left; time.Margin = new Thickness(-4, 6, 0, 0); battery.Margin = new Thickness(12, 0, 0, 0);
        Border Key(string g, string tip, Action go) { var b = Look.Button(Look.Glyph(g, 17), go, new Thickness(10), 11); b.ToolTip = tip; return b; }
        more = Key("\uE712", "Som, ferramentas e energia", () => OpenPanel(new Panel("controles" + monitor, new ControlPanel(), 320), more));
        var keys = Look.Row(Key("\uE721", "Buscar", () => BarView.Search()), more, Key("\uE76B", "Recolher o painel", () => Fold())); keys.HorizontalAlignment = HorizontalAlignment.Right; keys.VerticalAlignment = VerticalAlignment.Top; keys.Margin = new Thickness(0, 14, 0, 0);

        RenderOptions.SetBitmapScalingMode(gameIcon, BitmapScalingMode.HighQuality);
        gameCard = Card(Line(gameIcon, Two(gameName, gameTime), new Border()));
        var cover = new Border { Width = 50, Height = 50, CornerRadius = new CornerRadius(13), Background = new LinearGradientBrush(Color.FromRgb(255, 122, 69), Color.FromRgb(138, 63, 252), 45), Child = Look.Glyph("\uEC4F", 23) };
        musicCard = Card(Line(cover, Two(title, artist), Look.Row(Key("\uE892", "Anterior", () => Media.Do(Media.Previous)), Look.Button(play, () => Media.Do(Media.Toggle), new Thickness(9), 11), Key("\uE893", "Próxima", () => Media.Do(Media.Next)))));

        Border outRow = null;
        outName.TextTrimming = TextTrimming.CharacterEllipsis;
        outRow = Look.Button(Line(Look.Glyph("\uE7F6", 19, Look.Accent), outName, Look.Label("trocar", 14, false, Look.Dim)), () => OpenPanel(new Panel("saida" + monitor, Outputs(), 300), outRow), new Thickness(7, 6, 7, 6));
        var stay = Look.Button(Line(Look.Glyph("\uEC32", 19, Look.Accent), awake, awakeKey), () => Awake.On = !Awake.On, new Thickness(7, 6, 7, 6));
        shelfRow = Look.Button(Line(Look.Glyph("\uE8B7", 19, Look.Accent), shelf, Look.Label("abrir", 14, false, Look.Dim)), () => OpenPanel(new ShelfPanel(), shelfRow), new Thickness(7, 6, 7, 6));
        var state = new StackPanel { Margin = new Thickness(-7, -4, -7, -4), Children = { outRow, stay, shelfRow } };
        listCard = Card(new StackPanel { Children = { listHead, games } }); listHead.Margin = new Thickness(0, 0, 0, 5);

        Row = new AppRow(apps);
        var open = Card(new StackPanel { Children = { new Viewbox { Child = Row, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, Height = 40 }, new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 7, 0, 5) }, tray } });

        var top = new StackPanel { Children = { new Border { CornerRadius = new CornerRadius(16), Background = Look.B(255, 255, 255, 18), Padding = new Thickness(5), Child = tabs }, new Grid { Children = { time, keys } }, gameCard, Card(volumes, "Volumes"), musicCard, Card(state), listCard } };
        var body = new DockPanel { LastChildFill = false }; DockPanel.SetDock(open, Dock.Bottom); DockPanel.SetDock(top, Dock.Top); body.Children.Add(open); body.Children.Add(top);

        full = Glassy(body, 26, new Thickness(18)); full.Margin = new Thickness(10, 10, 10, 10); full.Width = Wide - 20;
        var back = Look.Button(Look.Glyph("\uE76C", 13), () => Fold(), new Thickness(2, 20, 2, 20), 9); back.VerticalAlignment = VerticalAlignment.Center; back.ToolTip = "Abrir o painel";
        slim = Glassy(back, 11, new Thickness(0)); slim.Margin = new Thickness(5, 10, 3, 10); slim.Visibility = Visibility.Collapsed;
        Children.Add(full); Children.Add(slim);
        Shelf.Accept(full); Shelf.Accept(slim);
        LayoutUpdated += (_, _) => BarView.Report(tray.Children.Cast<Border>(), monitor, this);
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
    public double Needs { get { var body = (DockPanel)((Border)full.Children[3]).Child; return body.Children.Cast<FrameworkElement>().Sum(e => e.DesiredSize.Height) + 36 + 20 + 2; } }
    public string GameShown => gameCard.Visibility == Visibility.Visible ? gameName.Text : null;
    public int GamesShown => games.Children.Count;

    void Games_()
    {
        games.Children.Clear();
        foreach (var g in Games.Recent.Where(g => g.Folder != modes.Playing?.Folder).Take(6))
        {
            var i = new Image { Source = Icons.Load(g.IconFrom) ?? Icons.Launcher(), Width = 46, Height = 46 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            var b = Look.Button(i, () => { Memory.Play(g.Folder); BarView.Run(g.Launch); }, new Thickness(5), 13); b.ToolTip = g.Name; b.HorizontalAlignment = HorizontalAlignment.Center; games.Children.Add(b);
        }
    }

    public void ShowMode()
    {
        foreach (Border b in tabs.Children) b.Background = (Mode)b.Tag == modes.Now ? Look.B(116, 126, 255, 215) : Brushes.Transparent;
        bool play = modes.Now == Mode.Jogo;
        Games_(); listHead.Text = modes.Playing == null ? "Seus jogos" : "Outros jogos";
        gameCard.Visibility = play ? Visibility.Visible : Visibility.Collapsed;
        listCard.Visibility = play && games.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        gameIcon.Source = modes.Playing is { } g ? Icons.Load(g.IconFrom) ?? Icons.Load(modes.Exe) ?? Icons.Launcher() : null;
        gameIcon.Visibility = modes.Playing == null ? Visibility.Collapsed : Visibility.Visible;
        gameName.Text = modes.Playing?.Name ?? "Nenhum jogo aberto"; ShowTime();
    }

    public static string Spent(TimeSpan t) => t.TotalMinutes < 1 ? "Começou agora" : t.TotalHours < 1 ? $"Jogando há {(int)t.TotalMinutes} min" : $"Jogando há {(int)t.TotalHours}h{t.Minutes:00}";
    void ShowTime() => gameTime.Text = modes.Playing == null ? "Escolha um aqui embaixo" : Spent(DateTime.UtcNow - modes.Since);

    public void ShowClock(bool slow)
    {
        var n = DateTime.Now; clock.Text = n.ToString("HH:mm"); date.Text = n.ToString("dddd, d 'de' MMMM", Pt); ShowTime();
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
        outName.Text = outs.FirstOrDefault(o => o.InUse)?.Name ?? "Sem saída de som";
    }
    public List<string> VolumeKeys => volumes.Children.Cast<Slide>().Select(s => rows.First(r => r.Value == s).Key).ToList();

    UIElement Outputs()
    {
        var s = new StackPanel();
        foreach (var o in Sound.Outputs().OrderBy(o => o.Name))
        {
            var n = Look.Label(o.Name, 13.5, o.InUse); n.TextTrimming = TextTrimming.CharacterEllipsis;
            s.Children.Add(Look.Button(Line(Look.Glyph(o.InUse ? "\uE73E" : "\uE7F5", 14, o.InUse ? Look.Accent : Look.Dim), n, new Border()), () => { Sound.Choose(o.Id); if (modes.Now == Mode.Jogo) Memory.Output = o.Id; outName.Text = o.Name; Panel.ShutAll(); }, new Thickness(9, 9, 9, 9)));
        }
        if (modes.Now == Mode.Jogo) { var t = Look.Label("O modo Jogo vai lembrar desta escolha", 11.5, false, Look.Dim); t.Margin = new Thickness(9, 7, 0, 2); s.Children.Add(t); }
        return s;
    }

    public void ShowTray() => BarView.Fill(tray, Tray.Icons.Where(i => i.Pinned && !i.Hidden && i.Image != null).OrderBy(i => i.Right).ToList());

    public void ShowTools()
    {
        awake.Text = Awake.On ? "O PC não vai dormir" : "O PC pode dormir"; awakeKey.Text = Awake.On ? "desligar" : "impedir";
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
    public override AppRow Row => View.Row;

    /// <summary>O monitor mais largo; durante um jogo, um que não seja o dele.</summary>
    public static (IntPtr h, Native.MONITORINFOEX i) Pick(List<(IntPtr h, Native.MONITORINFOEX i)> all, IntPtr game) =>
        all.OrderBy(m => all.Count > 1 && m.h == game).ThenByDescending(m => m.i.Monitor.Width).ThenBy(m => m.i.Flags & 1).First();

    public SideWindow(IntPtr monitor, Native.RECT mon, double scale, Apps apps, Modes modes, int offset) : base(monitor, mon, scale, offset)
    {
        this.modes = modes; Title = "Arquipelago painel lateral";
        double high = mon.Height / scale; zoom = Math.Clamp(high / 1080, .6, 1.25); folded = offset == 0 && Prefs.Get("recolhido");
        Content = View = new SideView(mon.Width / scale / zoom, high / zoom, Frosted(), monitor, apps, modes) { LayoutTransform = new ScaleTransform(zoom, zoom), Folded = folded, HorizontalAlignment = HorizontalAlignment.Left };
        View.Fold = () => { folded = !folded; if (offset == 0) Prefs.Set("recolhido", folded); View.Folded = folded; Fit(); Put(); Reserve(); };
        View.OpenPanel = (p, from) =>
        {
            var at = from.TranslatePoint(default, this); double x = Left + ActualWidth - 24;
            p.ContentRendered += (_, _) => p.Top = Math.Max(Top, Math.Min(p.Top, Top + Height - p.ActualHeight));
            p.Open(x + p.Width / 2, Top + at.Y - 12, x, mon.Right / scale);
        };
        Fit();
        LayoutUpdated += (_, _) => { if (View.Row.IsLoaded && PresentationSource.FromVisual(View.Row) != null) View.Row.Place = (Left, Top + View.Row.TranslatePoint(default, this).Y, mon.Width / scale, scale); };
        modes.Changed += Turn; Media.Changed += Song;
    }
    void Fit() { var s = Spot; Left = s.Left / scale; Top = s.Top / scale; Width = s.Width / scale; Height = s.Height / scale; }
    BitmapSource Frosted() => Glass.Frost(Glass.Wallpaper(mon), mon.Height);
    void Turn() => View.ShowMode();
    void Song() => Dispatcher.BeginInvoke(View.ShowMedia);
    protected override void Leave() { modes.Changed -= Turn; Media.Changed -= Song; View.Row.Stop(); }

    public override void Repaint() => View.Frost = Frosted();
    bool busy;
    public override void Pulse(bool slow)
    {
        View.ShowClock(slow);
        if (busy || !slow) return;
        busy = true; // a lista de programas com som pode demorar: fora da tela, para nada engasgar
        Task.Run(() => (Sound.Read(), Sound.Apps(), Sound.Outputs())).ContinueWith(t => Dispatcher.BeginInvoke(() => { busy = false; if (t.IsCompletedSuccessfully) View.ShowSound(t.Result.Item1, t.Result.Item2, t.Result.Item3); }));
    }
    public override void ShowTray() => View.ShowTray();
    public override void ShowTools() => View.ShowTools();
}
