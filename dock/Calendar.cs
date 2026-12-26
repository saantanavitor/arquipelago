using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Arquipelago;

/// <summary>Calendário do mês, com os feriados nacionais.</summary>
sealed class Calendar : StackPanel
{
    static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    DateTime month = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public Calendar() { MouseWheel += (_, e) => Move(e.Delta > 0 ? -1 : 1); Build(); }
    void Move(int n) { month = month.AddMonths(n); Build(); }

    public static Dictionary<DateTime, string> Holidays(int y)
    {
        int a = y % 19, b = y / 100, c = y % 100, d = b / 4, e = b % 4, f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30, i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        var easter = new DateTime(y, (h + l - 7 * m + 114) / 31, (h + l - 7 * m + 114) % 31 + 1);
        return new()
        {
            [new(y, 1, 1)] = "Confraternização Universal", [easter.AddDays(-47)] = "Carnaval", [easter.AddDays(-2)] = "Sexta-feira Santa", [new(y, 4, 21)] = "Tiradentes",
            [new(y, 5, 1)] = "Dia do Trabalho", [easter.AddDays(60)] = "Corpus Christi", [new(y, 9, 7)] = "Independência", [new(y, 10, 12)] = "Nossa Senhora Aparecida",
            [new(y, 11, 2)] = "Finados", [new(y, 11, 15)] = "Proclamação da República", [new(y, 11, 20)] = "Consciência Negra", [new(y, 12, 25)] = "Natal",
        };
    }

    void Build()
    {
        Children.Clear();
        string name = month.ToString("MMMM yyyy", Pt);
        var head = new Grid { Margin = new Thickness(6, 0, 0, 8) };
        head.Children.Add(Look.Label(char.ToUpper(name[0]) + name[1..], 15));
        var nav = Look.Row(Look.Button(Look.Glyph("\uE76B", 11), () => Move(-1), new(9, 7, 9, 7)), Look.Button(Look.Glyph("\uE915", 6), () => { month = new(DateTime.Today.Year, DateTime.Today.Month, 1); Build(); }, new(9, 9, 9, 9)), Look.Button(Look.Glyph("\uE76C", 11), () => Move(1), new(9, 7, 9, 7)));
        nav.HorizontalAlignment = HorizontalAlignment.Right;
        head.Children.Add(nav);
        Children.Add(head);
        var grid = new UniformGrid { Columns = 7 };
        foreach (var d in new[] { "D", "S", "T", "Q", "Q", "S", "S" }) { var t = Look.Label(d, 11, true, Look.Dim); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 2, 0, 6); grid.Children.Add(t); }
        var days = Holidays(month.Year);
        var first = month.AddDays(-(int)month.DayOfWeek);
        for (int i = 0; i < 42; i++)
        {
            var day = first.AddDays(i);
            bool here = day.Month == month.Month, today = day == DateTime.Today, off = here && days.ContainsKey(day);
            var t = Look.Label(day.Day.ToString(), 13, today || off, off && !today ? Look.Accent : Look.Fg);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Opacity = here ? 1 : .3;
            grid.Children.Add(new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = today ? Look.B(104, 112, 245) : null, Child = t, Margin = new Thickness(2, 1, 2, 1) });
        }
        Children.Add(grid);
        foreach (var (d, n) in days.Where(x => x.Key.Month == month.Month).OrderBy(x => x.Key))
        {
            var r = Look.Row(Look.Label(d.Day.ToString(), 12.5, true, Look.Accent), Look.Label("  " + n, 12.5, false));
            r.Margin = new Thickness(10, 7, 0, 0);
            Children.Add(r);
        }
    }
}
