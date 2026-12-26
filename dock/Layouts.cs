using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Arquipelago;

/// <summary>
/// Mantém só o teclado ABNT2, quando pedido por windows\teclado-abnt2.cmd. Outros programas e o próprio Windows
/// às vezes devolvem o "Estados Unidos - Internacional"; aqui ele sai de novo. Nenhuma tecla é lida.
/// </summary>
static class Layouts
{
    const string Abnt2 = "00010416";
    static readonly string Mark = Path.Combine(Apps.Dir, "teclado-abnt2");
    [DllImport("user32.dll")] static extern int GetKeyboardLayoutList(int n, IntPtr[] l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll")] static extern bool UnloadKeyboardLayout(IntPtr h);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(int a, int b, ref IntPtr h, int c);

    /// <summary>Verdadeiro quando a lista do Windows só tem o ABNT2.</summary>
    public static bool Only(IReadOnlyDictionary<string, string> preload, IReadOnlyDictionary<string, string> swaps) =>
        preload.Count == 1 && swaps.GetValueOrDefault(preload.Values.First(), preload.Values.First()) == Abnt2;

    static Dictionary<string, string> Read(string k)
    {
        using var r = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\" + k);
        return r?.GetValueNames().ToDictionary(n => n.ToLowerInvariant(), n => r.GetValue(n)?.ToString().ToLowerInvariant() ?? "") ?? new();
    }

    public static void Guard()
    {
        try
        {
            if (!File.Exists(Mark)) return;
            if (!Only(Read("Preload"), Read("Substitutes")))
            {
                using var p = Registry.CurrentUser.CreateSubKey(@"Keyboard Layout\Preload"); using var s = Registry.CurrentUser.CreateSubKey(@"Keyboard Layout\Substitutes");
                s.SetValue("d0010416", Abnt2); p.SetValue("1", "d0010416");
                foreach (var n in p.GetValueNames().Where(n => n != "1")) p.DeleteValue(n);
            }
            var all = new IntPtr[32]; int c = GetKeyboardLayoutList(all.Length, all);
            if (c <= 1) return;
            var good = LoadKeyboardLayout(Abnt2, 0x80); if (good == IntPtr.Zero) return;
            SystemParametersInfo(0x5A, 0, ref good, 0); // o padrão dos programas que abrirem daqui em diante
            foreach (var h in all.Take(c).Where(h => h != good)) UnloadKeyboardLayout(h);
        }
        catch { }
    }
}
