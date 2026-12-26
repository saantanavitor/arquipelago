using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Arquipelago;

/// <summary>Prateleira: guarda o caminho dos arquivos soltos nas ilhas. Não move, copia nem apaga nada.</summary>
static class Shelf
{
    public static readonly List<string> Files = new();
    public static event Action Changed;
    public static void Add(IEnumerable<string> f) { foreach (var p in f) if ((File.Exists(p) || Directory.Exists(p)) && !Files.Contains(p, StringComparer.OrdinalIgnoreCase)) Files.Add(p); Changed?.Invoke(); }
    public static void Remove(string p) { Files.Remove(p); Changed?.Invoke(); }
    public static void Clear() { Files.Clear(); Changed?.Invoke(); }

    static string Bytes(long n) => n < 1024 ? n + " bytes" : n < 1 << 20 ? $"{n / 1024.0:0} KB" : n < 1 << 30 ? $"{n / 1048576.0:0.0} MB" : $"{n / 1073741824.0:0.00} GB";
    public static string Describe(string p)
    {
        try { return Directory.Exists(p) ? "Pasta" : $"{Path.GetExtension(p).TrimStart('.').ToUpperInvariant()} · {Bytes(new FileInfo(p).Length)}".TrimStart(' ', '·'); } catch { return ""; }
    }

    public static void Accept(UIElement e)
    {
        e.AllowDrop = true;
        void Over(object s, DragEventArgs a) { a.Effects = !a.Data.GetDataPresent(DataFormats.FileDrop) || dragging ? DragDropEffects.None : (a.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy; a.Handled = true; }
        e.DragEnter += Over; e.DragOver += Over;
        e.Drop += (_, a) =>
        {
            a.Handled = true;
            if (dragging || a.Data.GetData(DataFormats.FileDrop) is not string[] f) return;
            // Nunca "mover": senão quem soltou apagaria o original.
            a.Effects = (a.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
            Add(f);
        };
    }

    static bool dragging;
    public static void DragOut(UIElement from, IEnumerable<string> files)
    {
        var list = new StringCollection(); list.AddRange(files.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray());
        if (list.Count == 0) return;
        var d = new DataObject(); d.SetFileDropList(list);
        dragging = true;
        try { DragDrop.DoDragDrop(from, d, DragDropEffects.Copy | DragDropEffects.Link); } catch { } finally { dragging = false; }
    }
}

sealed class ShelfPanel : Panel
{
    readonly StackPanel list = new();
    public ShelfPanel() : base("prateleira", new StackPanel(), 380)
    {
        var root = (StackPanel)Card.Child;
        var top = new DockPanel { LastChildFill = false, Margin = new Thickness(6, 0, 0, 6) };
        var clear = Look.Button(Look.Label("Esvaziar", 12, true, Look.Dim), () => { Shelf.Clear(); Fill(); }); DockPanel.SetDock(clear, Dock.Right);
        var all = Look.Button(Look.Label("Arrastar todos", 12, true, Look.Accent), null); DockPanel.SetDock(all, Dock.Right); Drag(all, () => Shelf.Files);
        top.Children.Add(Look.Label("Prateleira", 14)); top.Children.Add(clear); top.Children.Add(all);
        root.Children.Add(top);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, MaxHeight = 380, Focusable = false });
        Shelf.Accept(Card);
        Shelf.Changed += Fill; Closed += (_, _) => Shelf.Changed -= Fill;
        Fill();
    }

    void Drag(UIElement e, Func<IEnumerable<string>> files)
    {
        Point? from = null;
        e.PreviewMouseLeftButtonDown += (_, a) => from = a.GetPosition(e);
        e.PreviewMouseLeftButtonUp += (_, _) => from = null;
        e.PreviewMouseMove += (_, a) =>
        {
            if (from is not { } f || a.LeftButton != MouseButtonState.Pressed || (a.GetPosition(e) - f).Length < 5) return;
            from = null; Hold = true;
            try { Shelf.DragOut(e, files().ToList()); } finally { Hold = false; }
            if (!IsActive) Shut();
        };
    }

    void Fill()
    {
        list.Children.Clear();
        if (Shelf.Files.Count == 0) { var none = Look.Label("Arraste um arquivo e solte em cima de qualquer ilha.\nEle fica aqui até você usar.", 13, false, Look.Dim); none.Margin = new Thickness(6, 6, 0, 8); list.Children.Add(none); return; }
        foreach (var p in Shelf.Files.ToList())
        {
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var pic = new Image { Source = Icons.Load(p), Width = 30, Height = 30, HorizontalAlignment = HorizontalAlignment.Left }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
            var name = Look.Label(Path.GetFileName(p.TrimEnd('\\')), 13); name.TextTrimming = TextTrimming.CharacterEllipsis;
            var sub = Look.Label(Shelf.Describe(p), 11.5, false, Look.Dim); sub.TextTrimming = TextTrimming.CharacterEllipsis;
            var tx = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; tx.Children.Add(name); tx.Children.Add(sub); Grid.SetColumn(tx, 1);
            var no = Look.Button(Look.Glyph("\uE711", 12, Look.Dim), () => Shelf.Remove(p), new Thickness(7), 8); no.ToolTip = "Tirar da prateleira. O arquivo continua onde está";
            Grid.SetColumn(no, 2);
            g.Children.Add(pic); g.Children.Add(tx); g.Children.Add(no);
            var row = Look.Button(g, null, new Thickness(8, 6, 4, 6), 12); Drag(tx, () => new[] { p }); Drag(pic, () => new[] { p }); tx.Background = Brushes.Transparent;
            list.Children.Add(row);
        }
    }
}
