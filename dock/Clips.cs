using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Arquipelago;

sealed class Clip
{
    public string Name { get; set; }
    public string Text { get; set; }
    internal bool Fixed; internal byte[] Png; internal BitmapSource Thumb; internal string Size, Print; internal DateTime At = DateTime.Now;
}

/// <summary>
/// Histórico do que foi copiado. Fica só na memória; vai para o disco (textos.json) apenas o que a pessoa fixar.
/// O que um gerenciador de senhas copia nunca é lido: os avisos são conferidos antes de abrir o conteúdo.
/// </summary>
static class Clips
{
    const int MaxTexts = 60, MaxImages = 10, MaxChars = 200_000;
    static readonly string FilePath = Path.Combine(Apps.Dir, "textos.json");
    static readonly string[] Vaults = { "keepassxc", "keepassxc-proxy", "keepass", "bitwarden", "1password", "lastpass", "dashlane", "protonpass", "enpass", "nordpass", "keeper", "keeperpasswordmanager" };
    public static readonly List<Clip> Recent = new();
    static List<Clip> fixedOnes;
    public static List<Clip> Fixed { get { if (fixedOnes == null) { try { fixedOnes = JsonSerializer.Deserialize<List<Clip>>(File.ReadAllText(FilePath)); } catch { } fixedOnes ??= new(); foreach (var c in fixedOnes) c.Fixed = true; } return fixedOnes; } set => fixedOnes = value; }
    public static bool Paused { get => Prefs.Get("copiados-pausado"); set => Prefs.Set("copiados-pausado", value); }

    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")] static extern IntPtr GetClipboardOwner();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterClipboardFormat(string s);
    [DllImport("user32.dll")] static extern bool IsClipboardFormatAvailable(uint f);

    static readonly uint exclude = RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing"), ignore = RegisterClipboardFormat("Clipboard Viewer Ignore"), history = RegisterClipboardFormat("CanIncludeInClipboardHistory");

    public static void Listen(IntPtr h) => AddClipboardFormatListener(h);

    static bool Vault(IntPtr h) => h != IntPtr.Zero && Native.ExeOf(h) is { } p && Vaults.Contains(Path.GetFileNameWithoutExtension(p).ToLowerInvariant());

    /// <summary>Quem copiou pediu para não guardar, ou é um gerenciador de senhas. Na dúvida, é segredo.</summary>
    static bool Secret()
    {
        if (IsClipboardFormatAvailable(exclude) || IsClipboardFormatAvailable(ignore)) return true;
        // Presente com valor 0 = não guardar. Só quem se importa com privacidade usa este aviso: presente, com qualquer valor diferente de 1, vale como não.
        if (IsClipboardFormatAvailable(history) && !(Clipboard.GetData("CanIncludeInClipboardHistory") is MemoryStream m && m.Length >= 1 && m.ReadByte() == 1)) return true;
        return Vault(GetClipboardOwner()) || Vault(Native.GetForegroundWindow());
    }

    static volatile uint own;
    static Dispatcher reader;
    // O conteúdo copiado é entregue pelo programa de onde veio. Se ele travar, só esta leitura espera; a barra e o painel seguem.
    static Dispatcher Reader()
    {
        if (reader != null) return reader;
        using var ready = new ManualResetEventSlim();
        var t = new Thread(() => { reader = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); }) { IsBackground = true, Name = "copiados" };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait(); return reader;
    }
    public static void Changed()
    {
        // Quem estava na frente é visto já, antes que a pessoa troque de janela.
        if (Paused || Vault(Native.GetForegroundWindow())) return;
        var ui = Dispatcher.CurrentDispatcher; Reader().BeginInvoke(() => Read(ui, 0));
    }
    static void Read(Dispatcher ui, int tries)
    {
        uint seq = GetClipboardSequenceNumber();
        if (seq == own) return;
        try
        {
            if (Secret()) return;
            string text = Clipboard.ContainsText() ? Clipboard.GetText() : null;
            BitmapSource img = text == null && Clipboard.ContainsImage() ? Clipboard.GetImage() : null;
            // Se algo novo foi copiado durante a leitura, o conteúdo pode não ser o que foi conferido: descarta.
            if (GetClipboardSequenceNumber() != seq) return;
            if (!string.IsNullOrWhiteSpace(text)) { if (text.Length <= MaxChars) ui.BeginInvoke(() => Add(text)); } else if (img != null && Make(img) is var (c, full)) ui.BeginInvoke(() => Put(c, full));
        }
        catch (COMException) when (tries < 5) // outro programa está com a área de transferência aberta
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
            t.Tick += (_, _) => { t.Stop(); if (GetClipboardSequenceNumber() == seq) Read(ui, tries + 1); };
            t.Start();
        }
        catch { } // roda sozinha: um erro aqui não pode derrubar o programa
    }

    public static void Add(string text)
    {
        if (text.Length > MaxChars || Fixed.Any(c => c.Text == text)) return;
        Recent.RemoveAll(c => c.Text == text);
        Recent.Insert(0, new Clip { Text = text });
        foreach (var c in Recent.Where(c => c.Text != null).Skip(MaxTexts).ToList()) Recent.Remove(c);
        Trim();
    }

    /// <summary>Além da quantidade, um teto de memória: uns 8 MB de textos e 40 MB de imagens. Saem os mais antigos, nunca o último.</summary>
    public static void Trim(long texts = 4_000_000, long images = 40 << 20)
    {
        long t = 0, i = 0;
        foreach (var c in Recent.ToList()) if (c.Text != null ? (t += c.Text.Length) > texts && t > c.Text.Length : (i += c.Png?.Length ?? 0) > images && i > c.Png.Length) Recent.Remove(c);
    }

    public static void Add(BitmapSource img) { if (Make(img) is var (c, full)) Put(c, full); }

    static (Clip, BitmapSource)? Make(BitmapSource img)
    {
        if ((long)img.PixelWidth * img.PixelHeight > 40_000_000) return null;
        var solid = new FormatConvertedBitmap(img, PixelFormats.Bgr24, null, 0); // sem isso, algumas cópias ficam transparentes
        double k = Math.Min(1, Math.Min(400.0 / img.PixelWidth, 120.0 / img.PixelHeight));
        var thumb = new WriteableBitmap(new TransformedBitmap(solid, new ScaleTransform(k, k))); thumb.Freeze();
        // Um mesmo print costuma avisar mais de uma vez: a impressão digital evita repetir.
        var px = new byte[thumb.BackBufferStride * thumb.PixelHeight]; thumb.CopyPixels(px, thumb.BackBufferStride, 0);
        string print = $"{img.PixelWidth}x{img.PixelHeight} {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(px))}";
        var full = new WriteableBitmap(solid); full.Freeze();
        return (new Clip { Thumb = thumb, Print = print, Size = $"{img.PixelWidth} × {img.PixelHeight}" }, full);
    }

    static void Put(Clip c, BitmapSource full)
    {
        if (Recent.FirstOrDefault(x => x.Print == c.Print) is { } same) { same.At = DateTime.Now; Recent.Remove(same); Recent.Insert(0, same); return; }
        Recent.Insert(0, c);
        foreach (var x in Recent.Where(x => x.Text == null).Skip(MaxImages).ToList()) Recent.Remove(x);
        var ui = Dispatcher.CurrentDispatcher;
        Task.Run(() => { Pack(c, full); ui.BeginInvoke(() => Trim()); }).ContinueWith(_ => Apps.Tidy()); // a imagem inteira ocupa dezenas de MB: devolve já
    }

    static void Pack(Clip c, BitmapSource full) { var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(full)); using var m = new MemoryStream(); e.Save(m); c.Png = m.ToArray(); }

    public static bool Copy(Clip c)
    {
        try
        {
            if (c.Text != null) Clipboard.SetText(c.Text);
            else if (c.Png != null) Clipboard.SetImage(BitmapFrame.Create(new MemoryStream(c.Png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad));
            else return false;
            own = GetClipboardSequenceNumber();
            if (Recent.Remove(c)) { c.At = DateTime.Now; Recent.Insert(0, c); }
            return true;
        }
        catch { return false; }
    }

    public static void Toggle(Clip c)
    {
        if (c.Text == null) return;
        c.Fixed = !c.Fixed;
        if (c.Fixed) { Recent.Remove(c); Fixed.Insert(0, c); } else { Fixed.Remove(c); c.Name = null; c.At = DateTime.Now; Recent.Insert(0, c); }
        Save();
    }
    public static void Remove(Clip c) { if (c.Fixed) { Fixed.Remove(c); Save(); } else Recent.Remove(c); }
    public static bool ReadOnly; // testes e fotos não tocam no arquivo
    public static void Save() { if (ReadOnly) return; Apps.Save(FilePath, JsonSerializer.Serialize(Fixed)); }
}

/// <summary>Lista do que foi copiado, com busca, itens fixados e textos prontos.</summary>
sealed class ClipsPanel : Panel
{
    readonly TextBox box = Look.Input(17);
    readonly TextBlock hint = Look.Label("Procurar no que você copiou…", 17, false, Look.B(255, 255, 255, 90));
    readonly StackPanel list = new();
    readonly ScrollViewer scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxHeight = 430, Focusable = false, Margin = new Thickness(0, 8, 0, 0) };
    readonly TextBlock pause = Look.Label("", 12, true, Look.Dim);
    List<Clip> shown = new();
    int at; Clip naming;

    public ClipsPanel() : base("copiados", new StackPanel(), 520)
    {
        var top = new Grid { Height = 36, Margin = new Thickness(8, 0, 8, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) }); top.ColumnDefinitions.Add(new ColumnDefinition());
        var g = Look.Glyph("\uE8C8", 17, Look.Dim); g.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(hint, 1); Grid.SetColumn(box, 1); hint.Margin = new Thickness(3, 0, 0, 0); hint.IsHitTestVisible = false;
        top.Children.Add(g); top.Children.Add(hint); top.Children.Add(box);
        scroll.Content = list;
        var foot = new DockPanel { Margin = new Thickness(2, 8, 2, 0), LastChildFill = false };
        var p = Look.Button(pause, () => { Clips.Paused = !Clips.Paused; Paint(); }); var clear = Look.Button(Look.Label("Apagar tudo", 12, true, Look.Dim), () => { Clips.Recent.Clear(); Fill(); });
        clear.ToolTip = "Apaga o histórico. Os fixados ficam.";
        DockPanel.SetDock(clear, Dock.Right); foot.Children.Add(p); foot.Children.Add(clear);
        var root = (StackPanel)Card.Child;
        root.Children.Add(top); root.Children.Add(scroll); root.Children.Add(foot);
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; at = 0; Fill(); };
        PreviewKeyDown += (_, e) =>
        {
            if (naming != null) return;
            if (e.Key == Key.Down && shown.Count > 0) { at = (at + 1) % shown.Count; Paint(); e.Handled = true; }
            else if (e.Key == Key.Up && shown.Count > 0) { at = (at + shown.Count - 1) % shown.Count; Paint(); e.Handled = true; }
            else if (e.Key == Key.Enter && shown.Count > 0) { Pick(shown[at]); e.Handled = true; }
        };
        Loaded += (_, _) => box.Focus();
        Fill();
    }

    public List<string> Titles => shown.Select(c => c.Name ?? c.Text ?? "Imagem").ToList();

    void Fill()
    {
        string q = Search.Plain(box.Text.Trim());
        shown = Clips.Fixed.Concat(Clips.Recent).Where(c => q.Length == 0 || Search.Plain((c.Name ?? "") + " " + (c.Text ?? "imagem")).Contains(q)).ToList();
        at = Math.Clamp(at, 0, Math.Max(0, shown.Count - 1));
        Paint();
    }

    void Pick(Clip c) { bool ok = Clips.Copy(c); Shut(); Toast.Say(ok ? "Copiado. É só colar com Ctrl + V" : "Não deu para copiar. Tente de novo", "\uE8C8"); }

    static string Ago(DateTime t) => (DateTime.Now - t).TotalMinutes switch { < 1 => "agora", < 60 and var m => $"há {(int)m} min", _ => t.Date == DateTime.Today ? t.ToString("HH:mm") : t.ToString("dd/MM HH:mm") };

    void Paint()
    {
        pause.Text = Clips.Paused ? "Voltar a guardar" : "Pausar"; pause.Foreground = Clips.Paused ? Look.Warn : Look.Dim;
        list.Children.Clear();
        if (shown.Count == 0)
        {
            var none = Look.Label(box.Text.Length > 0 ? "Nada encontrado" : Clips.Paused ? "Pausado: nada do que você copiar é guardado" : "O que você copiar aparece aqui", 13, false, Look.Dim);
            none.Margin = new Thickness(10, 12, 0, 12); list.Children.Add(none); return;
        }
        bool any = shown[0].Fixed;
        for (int n = 0; n < shown.Count; n++)
        {
            int k = n; var c = shown[n];
            if (any && (n == 0 || !c.Fixed && shown[n - 1].Fixed)) { var h = Look.Label(c.Fixed ? "Fixados" : "Recentes", 11.5, true, Look.Dim); h.Margin = new Thickness(10, n == 0 ? 2 : 10, 0, 4); list.Children.Add(h); }
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (naming == c)
            {
                var name = Look.Input(13.5); name.Text = c.Name ?? "";
                name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; c.Name = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim(); naming = null; Clips.Save(); Fill(); box.Focus(); } };
                name.Loaded += (_, _) => { name.Focus(); name.SelectAll(); };
                tx.Children.Add(name); tx.Children.Add(Look.Label("Digite um nome e tecle Enter. Depois é só buscar por ele", 11.5, false, Look.Accent));
            }
            else if (c.Text != null)
            {
                string line = string.Join("  ", c.Text.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).Take(3)); if (line.Length > 200) line = line[..200];
                var a = Look.Label(c.Name ?? line, 13.5); a.TextTrimming = TextTrimming.CharacterEllipsis; tx.Children.Add(a);
                int rows = c.Text.Count(x => x == '\n') + 1;
                var b = Look.Label(c.Name != null ? line : (c.Fixed ? "Fixado" : Ago(c.At)) + (rows > 1 ? $" · {rows} linhas" : ""), 11.5, false, Look.Dim); b.TextTrimming = TextTrimming.CharacterEllipsis; tx.Children.Add(b);
            }
            else
            {
                tx.Children.Add(new Border { Width = c.Thumb.PixelWidth * .5, Height = c.Thumb.PixelHeight * .5, CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left, Background = new ImageBrush(c.Thumb) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(0, 1, 0, 4) });
                tx.Children.Add(Look.Label($"{Ago(c.At)} · imagem {c.Size}", 11.5, false, Look.Dim));
            }
            var keys = Look.Row(); Grid.SetColumn(keys, 1); keys.Margin = new Thickness(8, 0, 0, 0);
            Border Btn(string icon, string tip, Action a, Brush color = null) { var b = Look.Button(Look.Glyph(icon, 13, color ?? Look.Dim), a, new Thickness(7), 8); b.ToolTip = tip; return b; }
            if (c.Fixed) keys.Children.Add(Btn("\uE70F", "Dar um nome, para achar pela busca", () => { naming = c; Paint(); }));
            if (c.Text != null) keys.Children.Add(Btn(c.Fixed ? "\uE735" : "\uE734", c.Fixed ? "Desafixar" : "Fixar: fica gravado no PC", () => { Clips.Toggle(c); Fill(); }, c.Fixed ? Look.Accent : null));
            keys.Children.Add(Btn("\uE711", "Apagar", () => { Clips.Remove(c); Fill(); }));
            g.Children.Add(tx); g.Children.Add(keys);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 7, 6, 7), Background = k == at ? Look.B(116, 126, 255, 70) : Brushes.Transparent };
            row.MouseLeftButtonUp += (_, _) => { if (naming != c) Pick(c); };
            list.Children.Add(row);
            if (k == at) row.Loaded += (_, _) => row.BringIntoView();
        }
    }
}
