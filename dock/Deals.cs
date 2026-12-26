using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Arquipelago;

sealed record Deal(int Id, string Name, int Off, string Price, string Was, string Picture) { public ImageSource Image; }

/// <summary>Ofertas em destaque na Steam. Lê a página pública da loja, sem conta; só com o modo Jogo na tela e nenhum jogo aberto.</summary>
static class Deals
{
    public static List<Deal> Now { get; private set; } = new();
    public static event Action Changed;
    public static bool Off; // testes
    static DateTime next; static bool busy;
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 4 << 20 };

    static string Money(long cents, string currency)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR"); return (currency == "BRL" ? "R$ " : currency + " ") + (cents / 100m).ToString("N2", pt);
    }

    /// <summary>As ofertas da resposta da loja, sem repetidas e sem os jogos que já estão instalados.</summary>
    public static List<Deal> Read(string json, Func<int, bool> have)
    {
        var o = new List<Deal>();
        using var d = JsonDocument.Parse(json);
        foreach (var i in d.RootElement.GetProperty("specials").GetProperty("items").EnumerateArray())
            try
            {
                int id = i.GetProperty("id").GetInt32(), off = i.GetProperty("discount_percent").GetInt32(); string pic = i.GetProperty("small_capsule_image").GetString();
                // type 0 é jogo avulso; pacotes têm outro endereço na loja.
                if (i.GetProperty("type").GetInt32() != 0 || off <= 0 || have(id) || o.Any(x => x.Id == id)) continue;
                if (!Uri.TryCreate(pic, UriKind.Absolute, out var u) || u.Scheme != "https" || !u.Host.EndsWith(".steamstatic.com")) pic = null;
                string c = i.GetProperty("currency").GetString(); o.Add(new Deal(id, i.GetProperty("name").GetString().Trim(), off, Money(i.GetProperty("final_price").GetInt64(), c), Money(i.GetProperty("original_price").GetInt64(), c), pic));
            }
            catch { }
        return o;
    }

    public static async void Refresh()
    {
        if (Off || busy || DateTime.UtcNow < next) return;
        busy = true; next = DateTime.UtcNow.AddMinutes(10); // sem internet, tenta de novo daqui a pouco
        try
        {
            string cc = RegionInfo.CurrentRegion.TwoLetterISORegionName.ToLowerInvariant();
            var list = Read(await http.GetStringAsync($"https://store.steampowered.com/api/featuredcategories/?cc={cc}&l=brazilian"), id => Games.All.Any(g => g.Launch == "steam://rungameid/" + id));
            await Task.WhenAll(list.Select(async x => { try { if (x.Picture != null) x.Image = Picture(await http.GetByteArrayAsync(x.Picture)); } catch { } }));
            Now = list; next = DateTime.UtcNow.AddHours(3); Changed?.Invoke();
        }
        catch { }
        finally { busy = false; }
    }

    static BitmapSource Picture(byte[] b) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return i; }
    public static void Set(List<Deal> d) { Now = d; Changed?.Invoke(); }
    public static void Open(Deal d) => BarView.Run("steam://store/" + d.Id);
    public static void OpenAll() => BarView.Run("steam://openurl/https://store.steampowered.com/specials");
}
