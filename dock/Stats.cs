using System.Runtime.InteropServices;

namespace Arquipelago;

/// <summary>Processador, memória e bateria.</summary>
static class Stats
{
    static long idle0, total0;

    public static int Cpu()
    {
        GetSystemTimes(out long idle, out long kernel, out long user);
        long total = kernel + user, dt = total - total0, di = idle - idle0;
        total0 = total; idle0 = idle;
        return dt <= 0 ? 0 : (int)Math.Round(100.0 * (dt - di) / dt);
    }

    public static int Memory() { var m = new MEMORYSTATUSEX { len = Marshal.SizeOf<MEMORYSTATUSEX>() }; GlobalMemoryStatusEx(ref m); return m.load; }

    /// <summary>Nulo em PC sem bateria.</summary>
    public static (int level, bool charging)? Battery() => GetSystemPowerStatus(out var s) && (s.flag & 128) == 0 && s.percent <= 100 ? (s.percent, s.ac == 1) : null;

    [StructLayout(LayoutKind.Sequential)] struct MEMORYSTATUSEX { public int len, load; public long a, b, c, d, e, f, g; }
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, percent, saver; public int left, full; }
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long i, out long k, out long u);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);
}
