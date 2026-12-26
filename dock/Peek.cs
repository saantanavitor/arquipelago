using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Espiar um arquivo sem abrir o programa dele.</summary>
static class Peek
{
    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServices { [PreserveSig] int QueryService(ref Guid sid, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("00000114-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IOleWindow { [PreserveSig] int GetWindow(out IntPtr h); }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);

    /// <summary>Arquivo selecionado no Explorador (na aba à vista) ou na área de trabalho.</summary>
    public static string Selected()
    {
        try
        {
            var front = Native.GetForegroundWindow();
            dynamic all = ((dynamic)Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"))).Windows();
            if (Native.Class(front) is "Progman" or "WorkerW") return First(all.Item((uint)8));
            var tab = FindWindowEx(front, IntPtr.Zero, "ShellTabWindowClass", null);
            foreach (dynamic w in all)
            {
                if (w == null || (long)w.HWND != (long)front) continue;
                if (tab != IntPtr.Zero && (object)w is IServices s)
                {
                    Guid sid = new("4C96BE40-915C-11CF-99D3-00AA004AE837"), iid = new("000214E2-0000-0000-C000-000000000046");
                    if (s.QueryService(ref sid, ref iid, out var b) == 0 && b is IOleWindow o && o.GetWindow(out var h) == 0 && h != tab) continue;
                }
                return First(w);
            }
        }
        catch { }
        return null;
    }
    static string First(dynamic w) { foreach (dynamic i in w.Document.SelectedItems()) return (string)i.Path is { } p && (File.Exists(p) || Directory.Exists(p)) ? p : null; return null; }

    static string Bytes(long n) => n < 1024 ? n + " bytes" : n < 1 << 20 ? $"{n / 1024.0:0} KB" : n < 1 << 30 ? $"{n / 1048576.0:0.0} MB" : $"{n / 1073741824.0:0.00} GB";
    public static string Describe(string p)
    {
        try { return Directory.Exists(p) ? "Pasta" : $"{Path.GetExtension(p).TrimStart('.').ToUpperInvariant()} · {Bytes(new FileInfo(p).Length)}".TrimStart(' ', '·'); } catch { return ""; }
    }

    static readonly string[] Pics = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico", ".tif", ".tiff", ".webp", ".heic", ".avif", ".jfif" }, Films = { ".mp4", ".mov", ".mkv", ".avi", ".webm", ".wmv", ".m4v" }, Songs = { ".mp3", ".wav", ".flac", ".m4a", ".wma", ".ogg", ".aac" },
        Texts = { ".txt", ".md", ".log", ".json", ".xml", ".csv", ".srt", ".vtt", ".ini", ".cfg", ".yml", ".yaml", ".toml", ".html", ".css", ".js", ".ts", ".tsx", ".jsx", ".py", ".cs", ".cpp", ".c", ".h", ".rs", ".go", ".java", ".php", ".sql", ".sh", ".bat", ".cmd", ".ps1", ".lua", ".svg", ".gitignore" };

    /// <summary>Conteúdo do arquivo, ou nulo quando só dá para mostrar a ficha.</summary>
    public static UIElement View(string p, double w, double h)
    {
        try
        {
            if (Directory.Exists(p)) return null;
            // Arquivo que só existe na nuvem: ler faria o download.
            if (((int)File.GetAttributes(p) & 0x441000) != 0) return null;
            string x = Path.GetExtension(p).ToLowerInvariant();
            if (Pics.Contains(x))
            {
                using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var fr = BitmapDecoder.Create(f, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0]; int pw = fr.PixelWidth;
                int turn = 0; try { turn = (fr.Metadata as BitmapMetadata)?.GetQuery("/app1/ifd/{ushort=274}") is ushort o ? o switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 } : 0; } catch { }
                f.Position = 0;
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = f; b.Rotation = (Rotation)(turn / 90); if (pw > 2400) b.DecodePixelWidth = 2400; b.EndInit(); b.Freeze();
                return new Image { Source = b, MaxWidth = w, MaxHeight = h, StretchDirection = StretchDirection.DownOnly };
            }
            if (Texts.Contains(x))
            {
                using var f = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var buf = new char[60_000]; int n = new StreamReader(f, Encoding.UTF8, true).ReadBlock(buf, 0, buf.Length);
                var t = Look.Input(13); t.Text = new string(buf, 0, n) + (n == buf.Length ? "\n…" : ""); t.IsReadOnly = true; t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.FontFamily = new FontFamily("Cascadia Mono, Consolas"); t.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden; t.MaxHeight = h; t.Width = w; t.Padding = new Thickness(8);
                return t;
            }
            if (Films.Contains(x) || Songs.Contains(x))
            {
                var m = new MediaElement { Source = new Uri(p), LoadedBehavior = MediaState.Manual, MaxWidth = w, MaxHeight = h, Volume = .5, StretchDirection = StretchDirection.DownOnly };
                bool on = true; m.Loaded += (_, _) => m.Play(); m.Unloaded += (_, _) => m.Close();
                var g = new Grid { MinHeight = 90, Background = Brushes.Transparent }; g.Children.Add(m);
                var tip = Look.Label(Songs.Contains(x) ? "Tocando. Clique para pausar" : "", 13, false, Look.Dim); tip.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(tip);
                m.MediaFailed += (_, _) => tip.Text = "O Windows não consegue tocar este formato aqui";
                g.MouseLeftButtonUp += (_, _) => { on = !on; if (on) m.Play(); else m.Pause(); if (Songs.Contains(x)) tip.Text = on ? "Tocando. Clique para pausar" : "Pausado. Clique para tocar"; };
                return g;
            }
            if (x == ".pdf")
            {
                var pages = new StackPanel(); _ = Pdf(p, pages, w);
                return new ScrollViewer { Content = pages, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Height = h, Width = w };
            }
        }
        catch { }
        return null;
    }

    public static Exception Fault; // só para a conferência
    public static async Task Pdf(string p, StackPanel to, double w)
    {
        try
        {
            var doc = await global::Windows.Data.Pdf.PdfDocument.LoadFromFileAsync(await global::Windows.Storage.StorageFile.GetFileFromPathAsync(p));
            for (uint i = 0; i < Math.Min(doc.PageCount, 12); i++)
            {
                using var page = doc.GetPage(i); using var m = new global::Windows.Storage.Streams.InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(m, new global::Windows.Data.Pdf.PdfPageRenderOptions { DestinationWidth = (uint)(w * 1.5) });
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = m.AsStream(); b.EndInit(); b.Freeze();
                to.Children.Add(new Image { Source = b, Width = w, Margin = new Thickness(0, 0, 0, 10) });
            }
            if (doc.PageCount > 12) to.Children.Add(Look.Label($"Mais {doc.PageCount - 12} páginas. Enter abre o arquivo", 13, false, Look.Dim));
        }
        catch (Exception e) { Fault = e; to.Children.Add(Look.Label("Não deu para mostrar este PDF. Enter abre o arquivo", 13, false, Look.Dim)); }
    }
}

sealed class PeekPanel : Panel
{
    public PeekPanel(string p) : this(p, Tools.Here()) { }
    PeekPanel(string p, (IntPtr h, Native.RECT r, double k) at) : base("espiar", new StackPanel(), Math.Min(860, at.r.Width / at.k - 80))
    {
        var root = (StackPanel)Card.Child;
        var top = new DockPanel { LastChildFill = true, Margin = new Thickness(6, 0, 0, 10) };
        void Go() { Shut(); BarView.Run(p); }
        var go = Look.Button(Look.Label("Abrir", 12.5, true, Look.Accent), Go); DockPanel.SetDock(go, Dock.Right);
        var name = Look.Label(Path.GetFileName(p.TrimEnd('\\')), 14); name.TextTrimming = TextTrimming.CharacterEllipsis;
        var info = Look.Label(Peek.Describe(p), 12, false, Look.Dim); info.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(info, Dock.Right);
        top.Children.Add(go); top.Children.Add(info); top.Children.Add(name); root.Children.Add(top);
        double w = Width - 48 - 30, h = at.r.Height / at.k * .88 - 160;
        var v = Peek.View(p, w, h);
        if (v == null)
        {
            string when = ""; try { when = "Modificado em " + File.GetLastWriteTime(p).ToString("dd/MM/yyyy HH:mm"); } catch { }
            var pic = new Image { Source = Icons.Load(p), Width = 72, Height = 72, Margin = new Thickness(0, 24, 0, 12) };
            var s = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; s.Children.Add(pic); var l = Look.Label(when, 12.5, false, Look.Dim); l.Margin = new Thickness(0, 0, 0, 24); s.Children.Add(l); v = s;
        }
        root.Children.Add(new Border { Child = v, CornerRadius = new CornerRadius(12), Background = Look.B(0, 0, 0, 60), ClipToBounds = true });
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } else if (e.Key == Key.Space) { e.Handled = true; Shut(); } };
    }
}
