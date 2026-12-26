using System.Runtime.InteropServices;

namespace Arquipelago;

static class Stats
{
    /// <summary>Nulo em PC sem bateria.</summary>
    public static (int level, bool charging)? Battery() => GetSystemPowerStatus(out var s) && (s.flag & 128) == 0 && s.percent <= 100 ? (s.percent, s.ac == 1) : null;

    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, percent, saver; public int left, full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);
}
