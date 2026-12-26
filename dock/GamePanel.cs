using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Arquipelago;

/// <summary>Pôr na lista um jogo que o programa não reconhece, ou trazer de volta um que foi tirado.</summary>
sealed class GamePanel : Panel
{
    readonly TextBox box = Look.Input(15); readonly StackPanel list = new(); Action first;
    public int Shown => list.Children.OfType<Border>().Count();

    public GamePanel() : base("jogos", new StackPanel(), 340)
    {
        var root = (StackPanel)Card.Child; var head = Look.Label("Adicionar jogo", 15); head.Margin = new Thickness(3, 0, 0, 9); root.Children.Add(head);
        var hint = Look.Label("Nome do jogo ou programa", 15, false, Look.Dim); hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
        root.Children.Add(new Border { Background = Look.B(255, 255, 255, 16), CornerRadius = new CornerRadius(11), Padding = new Thickness(9, 8, 9, 8), Margin = new Thickness(0, 0, 0, 6), Child = new Grid { Children = { hint, box } } });
        root.Children.Add(list);
        var l = Look.Label("Procurar no computador…", 13.5, false, Look.Dim); l.Margin = new Thickness(11, 0, 0, 0);
        root.Children.Add(Look.Button(Look.Row(Look.Glyph("\uE8B7", 15, Look.Dim), l), Browse, new Thickness(10, 9, 10, 9)));
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; Fill(); };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter && first != null) { e.Handled = true; first(); } };
        Loaded += (_, _) => box.Focus(); Fill();
        Apps.Renewed += Fill; Closed += (_, _) => Apps.Renewed -= Fill; Apps.Freshen();
    }
    public void Type(string s) => box.Text = s;

    void Fill()
    {
        list.Children.Clear(); first = null; string q = Search.Plain(box.Text.Trim());
        void Row(ImageSource pic, string name, string sub, Action go)
        {
            var i = new Image { Source = pic ?? Icons.Launcher(), Width = 28, Height = 28 }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            var a = Look.Label(name, 14); a.TextTrimming = TextTrimming.CharacterEllipsis; a.VerticalAlignment = VerticalAlignment.Center; a.Margin = new Thickness(11, 0, 8, 0); var b = Look.Label(sub, 12.5, false, Look.Dim); b.VerticalAlignment = VerticalAlignment.Center;
            var g = new DockPanel(); DockPanel.SetDock(i, Dock.Left); DockPanel.SetDock(b, Dock.Right); g.Children.Add(i); g.Children.Add(b); g.Children.Add(a);
            void Do() { Shut(); go(); } first ??= Do; list.Children.Add(Look.Button(g, Do, new Thickness(8, 6, 8, 6)));
        }
        var gone = Games.Hidden.Where(g => Search.Plain(g.Name).Contains(q)).Take(6).ToList();
        foreach (var g in gone) Row(Icons.Load(g.IconFrom), g.Name, "trazer de volta", () => Games.Restore(g));
        if (q.Length == 0) { first = null; return; }
        foreach (var e in Games.Index.Where(e => Search.Plain(e.Name).Contains(q) && !gone.Any(g => g.Name == e.Name)).OrderBy(e => !Search.Plain(e.Name).StartsWith(q)).ThenBy(e => e.Name.Length).Take(6 - gone.Count))
            Row(Icons.Load(@"shell:AppsFolder\" + e.Id), e.Name, "adicionar", () => Games.Add(e));
        if (list.Children.Count == 0) { var no = Look.Label("Nada com esse nome", 13, false, Look.Dim); no.Margin = new Thickness(10, 4, 0, 6); list.Children.Add(no); }
    }

    void Browse()
    {
        Hold = true; var d = new Microsoft.Win32.OpenFileDialog { Title = "Escolha o jogo", Filter = "Jogos e atalhos|*.exe;*.lnk;*.url", DereferenceLinks = false, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) };
        bool ok = d.ShowDialog(this) == true; Hold = false; Shut(); if (ok) Games.AddFile(d.FileName);
    }
}
