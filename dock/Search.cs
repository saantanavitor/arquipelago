using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Arquipelago;

/// <summary>Busca: apps, contas, arquivos, configurações e comandos. Só a última opção (Google) usa a internet, e só se escolhida.</summary>
sealed class Search : Panel
{
    sealed class Hit { public string Title, Sub, Glyph, IconPath, Use; public double Score; public Action Go; public bool Ask; }

    static readonly string UseFile = Path.Combine(Apps.Dir, "usados.json");
    static Dictionary<string, int> uses = Load();
    static readonly Dictionary<string, ImageSource> icons = new();
    static readonly (string name, string uri)[] Settings =
    {
        ("Som", "sound"), ("Tela", "display"), ("Bluetooth e dispositivos", "bluetooth"), ("Wi-Fi", "network-wifi"), ("Rede e internet", "network"), ("Notificações", "notifications"),
        ("Papel de parede", "personalization-background"), ("Cores e tema", "colors"), ("Aplicativos instalados", "appsfeatures"), ("Aplicativos padrão", "defaultapps"), ("Inicializar com o Windows", "startupapps"),
        ("Armazenamento", "storagesense"), ("Energia e bateria", "powersleep"), ("Windows Update", "windowsupdate"), ("Mouse", "mousetouchpad"), ("Teclado", "keyboard"), ("Idioma e região", "regionlanguage"),
        ("Data e hora", "dateandtime"), ("Conta e senha", "signinoptions"), ("Privacidade", "privacy"), ("Impressoras", "printers"), ("Sobre o PC", "about"), ("Luz noturna", "nightlight"), ("Modo de jogo", "gaming-gamemode"), ("VPN", "network-vpn"),
    };

    readonly TextBox box = Look.Input(20);
    readonly TextBlock hint = Look.Label("Buscar apps, arquivos, contas…", 20, false, Look.B(255, 255, 255, 90));
    readonly StackPanel list = new() { Margin = new Thickness(0, 8, 0, 0) };
    readonly DispatcherTimer files = new() { Interval = TimeSpan.FromMilliseconds(180) };
    readonly IReadOnlyList<Entry> index;
    List<Hit> hits = new(), found = new();
    int at; bool sure;

    public Search(IReadOnlyList<Entry> index) : base("busca", new StackPanel(), 640)
    {
        this.index = index;
        var top = new Grid { Height = 40, Margin = new Thickness(8, 0, 8, 0) };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) }); top.ColumnDefinitions.Add(new ColumnDefinition());
        var g = Look.Glyph("\uE721", 18, Look.Dim); g.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetColumn(hint, 1); Grid.SetColumn(box, 1); hint.Margin = new Thickness(3, 0, 0, 0); hint.IsHitTestVisible = false;
        top.Children.Add(g); top.Children.Add(hint); top.Children.Add(box);
        var root = (StackPanel)Card.Child;
        root.Children.Add(top); root.Children.Add(list);
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; found.Clear(); at = 0; files.Stop(); if (box.Text.Trim().Length >= 3) files.Start(); Update(); };
        files.Tick += (_, _) => { files.Stop(); FindFiles(box.Text.Trim()); };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Down && hits.Count > 0) { at = (at + 1) % hits.Count; Paint(); e.Handled = true; }
            else if (e.Key == Key.Up && hits.Count > 0) { at = (at + hits.Count - 1) % hits.Count; Paint(); e.Handled = true; }
            else if (e.Key == Key.Enter && hits.Count > 0) { Go(at); e.Handled = true; }
        };
        Loaded += (_, _) => box.Focus();
        Apps.Renewed += Update; Closed += (_, _) => Apps.Renewed -= Update;
        Update();
    }

    // Só para fotos e testes.
    public List<string> Titles => hits.Select(h => h.Title).ToList();
    public void SetText(string s) { box.Text = s; files.Stop(); }

    static Dictionary<string, int> Load() { try { if (File.Exists(UseFile)) return JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(UseFile)); } catch { } return new(); }

    public static string Plain(string s)
    {
        var b = new StringBuilder();
        foreach (char c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD)) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(c);
        return b.ToString();
    }

    static double Match(string name, string q)
    {
        name = Plain(name);
        if (name == q) return 120;
        if (name.StartsWith(q)) return 100 - name.Length * .1;
        if ((" " + name.Replace('-', ' ')).Contains(" " + q)) return 80 - name.Length * .1;
        if (q.Length >= 2 && string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w[0])).StartsWith(q)) return 65; // "fp" acha File Pilot
        return q.Length >= 3 && name.Contains(q) ? 50 - name.Length * .1 : 0;
    }

    static readonly string[] Noise = { "uninstall", "desinstalar", "readme", "release notes", "documentation", "website" };

    void Update()
    {
        string text = box.Text.Trim(), q = Plain(text);
        sure = false;
        hits = new();
        if (q.Length == 0)
        {
            foreach (var u in uses.OrderByDescending(u => u.Value).Select(u => index.FirstOrDefault(e => e.Id == u.Key)).Where(e => e != null).Take(6)) hits.Add(App(u, 0));
        }
        else
        {
            if (Calc.Try(text, out double v))
            {
                string r = v.ToString("#,##0.##########", CultureInfo.GetCultureInfo("pt-BR"));
                hits.Add(new Hit { Title = r, Sub = "Enter copia o resultado", Glyph = "\uE8EF", Score = 500, Go = () => { try { Clipboard.SetText(r); } catch { } } });
            }
            foreach (var e in index)
            {
                double s = Match(e.Name, q);
                if (s <= 0) continue;
                if (Noise.Any(n => e.Name.Contains(n, StringComparison.OrdinalIgnoreCase)) || e.Id.StartsWith("http")) s -= 45;
                if (s > 0) hits.Add(App(e, s + Math.Min(25, uses.GetValueOrDefault(e.Id) * 3)));
            }
            foreach (var (name, uri) in Settings) if (Match(name, q) is > 0 and var s) hits.Add(new Hit { Title = name, Sub = "Configurações do Windows", Glyph = "\uE713", Score = s - 12, Go = () => BarView.Run("ms-settings:" + uri) });
            foreach (var o in PowerPanel.All) if (Match(o.name, q) is > 0 and var s) hits.Add(new Hit { Title = o.name, Sub = o.ask ? "Pede confirmação" : "Comando", Glyph = o.icon, Score = s - 14, Ask = o.ask, Go = () => PowerPanel.Do(o.file, o.args) });
            foreach (var o in Tools.All) if (Match(o.name, q) is > 0 and var s) hits.Add(new Hit { Title = o.name, Sub = o.sub, Glyph = o.icon, Score = Math.Floor(s / 10) * 10 - 6 /* notas iguais mantêm a ordem da lista */, Go = o.go });
            foreach (var c in Clips.Fixed)
            {
                double s = c.Name != null ? Match(c.Name, q) + 10 : q.Length >= 3 && Plain(c.Text).Contains(q) ? 45 : 0;
                if (s > 10) hits.Add(new Hit { Title = c.Name ?? c.Text.Trim().Split('\n')[0].Trim(), Sub = "Texto pronto · Enter copia", Glyph = "\uE8C8", Score = s, Go = () => { if (Clips.Copy(c)) Toast.Say("Copiado. É só colar com Ctrl + V", "\uE8C8"); } });
            }
            hits = hits.OrderByDescending(h => h.Score).Take(7).Concat(found).ToList();
            hits.Add(new Hit { Title = $"Pesquisar “{text}” no Google", Sub = "Abre no navegador", Glyph = "\uE774", Go = () => BarView.Run("https://www.google.com/search?q=" + Uri.EscapeDataString(text)) });
        }
        at = Math.Clamp(at, 0, Math.Max(0, hits.Count - 1));
        Paint();
    }

    static Hit App(Entry e, double s) => new() { Title = e.Name, Sub = "App", IconPath = @"shell:AppsFolder\" + e.Id, Use = e.Id, Score = s, Go = () => { try { Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + e.Id) { UseShellExecute = true }); } catch { } } };

    // Índice de arquivos do próprio Windows.
    void FindFiles(string text)
    {
        string safe = new(text.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.').ToArray());
        if (safe.Trim().Length < 3) return;
        var t = new Thread(() =>
        {
            var o = new List<Hit>();
            try
            {
                dynamic cn = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection"));
                cn.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
                dynamic rs = cn.Execute($"SELECT TOP 5 System.ItemNameDisplay, System.ItemPathDisplay FROM SystemIndex WHERE scope='file:' AND CONTAINS(System.FileName, '\"{safe}*\"') ORDER BY System.DateModified DESC");
                while (!rs.EOF)
                {
                    string name = rs.Fields[0].Value as string, path = rs.Fields[1].Value as string;
                    if (name != null && path != null) o.Add(new Hit { Title = name, Sub = Path.GetDirectoryName(path), IconPath = path, Go = () => BarView.Run(path) });
                    rs.MoveNext();
                }
                cn.Close();
            }
            catch { }
            Dispatcher.BeginInvoke(() => { if (box.Text.Trim() == text) { found = o; Update(); } });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    static ImageSource IconFor(string path)
    {
        if (icons.TryGetValue(path, out var i)) return i;
        return icons[path] = Icons.Load(path);
    }

    void Paint()
    {
        list.Children.Clear();
        for (int n = 0; n < hits.Count; n++)
        {
            int k = n; var h = hits[n];
            var g = new Grid { Height = 36 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            FrameworkElement pic = h.Glyph?.StartsWith("snap:") == true && h.Glyph.Split(':') is var z ? Look.Slot(double.Parse(z[1], CultureInfo.InvariantCulture), double.Parse(z[2], CultureInfo.InvariantCulture)) : h.Glyph != null ? Look.Glyph(h.Glyph, 18, Look.Accent) : new Image { Source = IconFor(h.IconPath), Width = 32, Height = 32 };
            if (pic is Image) RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            pic.HorizontalAlignment = HorizontalAlignment.Left; if (h.Glyph != null) pic.Margin = new Thickness(h.Glyph.Length > 1 ? 4 : 7, 0, 0, 0);
            var title = Look.Label(k == at && sure ? "Enter de novo para confirmar: " + h.Title : h.Title, 14, true, k == at && sure ? Look.Warn : null); title.TextTrimming = TextTrimming.CharacterEllipsis;
            var sub = Look.Label(h.Sub, 11.5, false, Look.Dim); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; tx.Children.Add(title); tx.Children.Add(sub); Grid.SetColumn(tx, 1);
            g.Children.Add(pic); g.Children.Add(tx);
            var row = new Border { Child = g, CornerRadius = new CornerRadius(12), Padding = new Thickness(9, 6, 9, 6), Background = k == at ? Look.B(116, 126, 255, 70) : Brushes.Transparent };
            row.MouseLeftButtonUp += (_, _) => Go(k);
            list.Children.Add(row);
        }
        list.Visibility = hits.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    void Go(int i)
    {
        var h = hits[i];
        if (h.Ask && !(sure && at == i)) { at = i; sure = true; Paint(); return; }
        if (h.Use != null)
        {
            uses[h.Use] = uses.GetValueOrDefault(h.Use) + 1;
            Apps.Save(UseFile, JsonSerializer.Serialize(uses));
        }
        Shut();
        h.Go();
    }
}

/// <summary>Calculadora: + - * / ^ % e parênteses, com vírgula ou ponto.</summary>
static class Calc
{
    public static bool Try(string s, out double v)
    {
        v = 0;
        s = s.TrimStart('=').Replace(" ", "").Replace('x', '*').Replace('×', '*').Replace('÷', '/');
        if (s.Contains(',')) s = s.Replace(".", "").Replace(',', '.');
        if (!s.Any(char.IsDigit) || !s.Any(c => "+-*/^%(".Contains(c)) || s.Any(c => !"0123456789.+-*/^%()".Contains(c)) || s.All(c => char.IsDigit(c) || c is '-' or '.') && s.LastIndexOf('-') <= 0) return false;
        int i = 0;
        try { v = Sum(s, ref i); return i == s.Length && double.IsFinite(v); } catch { return false; }
    }
    static double Sum(string s, ref int i) { double a = Mul(s, ref i); while (i < s.Length && s[i] is '+' or '-') { char o = s[i++]; int from = i; double b = Mul(s, ref i); if (i > from && s[i - 1] == '%' && !s[from..(i - 1)].Any(c => "*/".Contains(c))) b *= a; a = o == '+' ? a + b : a - b; } return a; }
    static double Mul(string s, ref int i) { double a = Neg(s, ref i); while (i < s.Length && s[i] is '*' or '/') { char o = s[i++]; double b = Neg(s, ref i); a = o == '*' ? a * b : a / b; } return a; }
    static double Neg(string s, ref int i) { if (s[i] == '-') { i++; return -Neg(s, ref i); } double a = Atom(s, ref i); if (i < s.Length && s[i] == '^') { i++; a = Math.Pow(a, Neg(s, ref i)); } return a; }
    static double Atom(string s, ref int i)
    {
        double a;
        if (s[i] == '(') { i++; a = Sum(s, ref i); if (s[i++] != ')') throw new FormatException(); }
        else { int f = i; while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++; a = double.Parse(s[f..i], CultureInfo.InvariantCulture); }
        if (i < s.Length && s[i] == '%') { i++; a /= 100; }
        return a;
    }
}
