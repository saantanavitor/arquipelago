using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Arquipelago;

/// <summary>Espaço dos discos do PC, em barrinhas: letra, quanto está cheio e quanto sobra. Um clique abre o disco.</summary>
sealed class Disks : StackPanel
{
    public sealed record Disk(string Letter, string Name, long Free, long Total) { public double Used => 1 - (double)Free / Total; }
    const double Bar = 62;

    /// <summary>Só os discos fixos: pendrive, rede e o Google Drive, que se passa por disco, ficam de fora. Pode demorar se um disco estiver dormindo: chamar fora da tela.</summary>
    public static List<Disk> Read()
    {
        var o = new List<Disk>();
        try { foreach (var d in DriveInfo.GetDrives()) try { if (d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0 && !d.VolumeLabel.Contains("Google Drive", StringComparison.OrdinalIgnoreCase)) o.Add(new(d.Name[..1], d.VolumeLabel, d.AvailableFreeSpace, d.TotalSize)); } catch { } } catch { }
        return o.OrderBy(d => d.Letter).Take(3).ToList();
    }
    public static string Size(long n) { double g = n / 1073741824.0; return g >= 1000 ? $"{g / 1024:0.0} TB" : $"{g:0} GB"; }

    string seen;
    public void Show(List<Disk> all)
    {
        string now = string.Join("|", all.Select(d => $"{d.Letter}{d.Name}{Size(d.Free)}{d.Used:P0}")); if (now == seen) return; seen = now;
        Children.Clear();
        foreach (var d in all)
        {
            bool tight = d.Used >= .9; // quase cheio: vermelho
            var letter = Look.Label(d.Letter + ":", 12, true, Look.Dim); letter.Width = 19;
            var pct = Look.Label($"{d.Used * 100:0}%", 10); pct.HorizontalAlignment = HorizontalAlignment.Center;
            var bar = new Grid { Width = Bar, Height = 14, VerticalAlignment = VerticalAlignment.Center, Clip = new RectangleGeometry(new Rect(0, 0, Bar, 14), 5, 5), Children = {
                new Border { Background = Look.B(255, 255, 255, 34) }, new Border { Width = Bar * d.Used, HorizontalAlignment = HorizontalAlignment.Left, Background = tight ? Look.B(205, 62, 84) : Look.B(92, 104, 236) }, pct } };
            var left = Look.Label(Size(d.Free) + " livres", 11.5, false, tight ? Look.Warn : Look.Dim); left.Margin = new Thickness(7, 0, 0, 0);
            var b = Look.Button(Look.Row(letter, bar, left), () => BarView.Run(d.Letter + @":\"), new Thickness(5, 1, 5, 1), 6);
            b.ToolTip = $"{(string.IsNullOrWhiteSpace(d.Name) ? "Disco" : d.Name)} ({d.Letter}:)\n{Size(d.Free)} livres de {Size(d.Total)}\nClique abre o disco"; Children.Add(b);
        }
    }
}
