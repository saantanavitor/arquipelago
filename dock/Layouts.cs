using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Arquipelago;

/// <summary>
/// Mantém só o teclado ABNT2, quando pedido por windows\teclado-abnt2.cmd. Outros programas e o próprio Windows
/// às vezes devolvem o "Estados Unidos - Internacional"; aqui ele sai de novo. Nenhuma tecla é lida.
/// Um teclado que não está na lista do Windows foi carregado por um programa para uso dele e NÃO pode ser descarregado:
/// o Guild Wars 2 traduz as teclas pelo americano e, sem ele, para de responder.
/// </summary>
static class Layouts
{
    const string Abnt2 = "00010416";
    static readonly string Mark = Path.Combine(Apps.Dir, "teclado-abnt2");
    static IntPtr good; static IntPtr Good => good != IntPtr.Zero ? good : good = LoadKeyboardLayout(Abnt2, 0x80);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(int thread);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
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
            var had = Read("Preload"); var swaps = Read("Substitutes");
            if (!Only(had, swaps))
            {
                using var p = Registry.CurrentUser.CreateSubKey(@"Keyboard Layout\Preload"); using var s = Registry.CurrentUser.CreateSubKey(@"Keyboard Layout\Substitutes");
                s.SetValue("d0010416", Abnt2); p.SetValue("1", "d0010416");
                foreach (var n in p.GetValueNames().Where(n => n != "1")) p.DeleteValue(n);
                if (Good == IntPtr.Zero) return;
                var g = Good; SystemParametersInfo(0x5A, 0, ref g, 0); // o padrão dos programas que abrirem daqui em diante
                // Sai só o que estava na lista do Windows, e nunca o americano comum, que os jogos usam.
                foreach (var id in had.Values.Select(v => swaps.GetValueOrDefault(v, v)).Where(v => v != Abnt2 && v != "00000409").Distinct())
                    if (LoadKeyboardLayout(id, 0x80) is var h && h != IntPtr.Zero && h != Good) UnloadKeyboardLayout(h);
            }
            // Se a janela em uso foi parar em outro teclado, volta. Jogo aberto não é tocado.
            var front = Native.GetForegroundWindow(); if (front == IntPtr.Zero || Good == IntPtr.Zero || Games.Of(Native.ExeOf(front)) != null) return;
            var now = GetKeyboardLayout(Native.GetWindowThreadProcessId(front, out _));
            if (now != IntPtr.Zero && now != Good) PostMessage(front, 0x50, IntPtr.Zero, Good);
        }
        catch { }
    }
}
