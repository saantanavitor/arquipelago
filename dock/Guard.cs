using System.Diagnostics;
using System.IO;

namespace Arquipelago;

/// <summary>
/// Um segundo processo, bem leve, que só espera. Se o programa cair, travar (girando em falso ou congelado) ou for encerrado à força, ele abre de novo;
/// se cair várias vezes seguidas, devolve a barra do Windows. Sair pelo menu encerra os dois.
/// </summary>
static class Guard
{
    /// <summary>O programa dá um sinal a cada meio segundo; sem sinal, ele congelou.</summary>
    public static EventWaitHandle Beat(int pid) => new(false, EventResetMode.AutoReset, "Arquipelago.Vivo." + pid);
    static string Suffix(bool test) => test ? ".Teste" : "";

    /// <summary>Chamado pelo programa ao abrir. O vigia tem outro nome de arquivo para não ser encerrado junto.</summary>
    public static void Start(int falls, bool test)
    {
        try
        {
            string me = Environment.ProcessPath, exe = Path.Combine(Path.GetDirectoryName(me), "ArquipelagoVigia.exe");
            if (!File.Exists(exe) || File.GetLastWriteTimeUtc(exe) != File.GetLastWriteTimeUtc(me)) try { File.Copy(me, exe, true); } catch when (File.Exists(exe)) { }
            var i = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(me) };
            foreach (var a in new[] { "--vigia", Environment.ProcessId.ToString(), falls.ToString(), me }) i.ArgumentList.Add(a);
            if (test) i.ArgumentList.Add("--teste");
            Process.Start(i)?.Dispose();
        }
        catch { }
    }

    // Depois de o PC dormir, o intervalo vem enorme e a conta dá baixo: não confunde.
    public static bool Stuck(TimeSpan used, TimeSpan passed) => passed.TotalSeconds >= 4 && used.TotalSeconds / passed.TotalSeconds > .8;

    public static void Watch(string[] a)
    {
        bool test = a.Contains("--teste"); int falls = int.Parse(a[2]); var born = DateTime.UtcNow;
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar" + Suffix(test));
        try
        {
            using var p = Process.GetProcessById(int.Parse(a[1])); using var end = new ManualResetEvent(false) { SafeWaitHandle = new(p.SafeHandle.DangerousGetHandle(), false) };
            // Normalmente o programa usa perto de nada. Três medidas seguidas com um núcleo quase cheio: travou (já houve, com o driver de vídeo reiniciando).
            var used = p.TotalProcessorTime; var clock = Stopwatch.StartNew(); int hot = 0, quiet = 0; bool known = false; using var beat = Beat(p.Id);
            for (int r; (r = WaitHandle.WaitAny(new WaitHandle[] { stop, end }, 5000)) != 1;)
            {
                if (r == 0) return; // saiu porque você pediu
                p.Refresh(); var now = p.TotalProcessorTime; hot = Stuck(now - used, clock.Elapsed) ? hot + 1 : 0; used = now; clock.Restart();
                // Só conta depois do primeiro sinal, para não confundir com a abertura. Seis medidas em silêncio: 30 segundos congelado.
                if (beat.WaitOne(0)) { known = true; quiet = 0; } else if (known) quiet++;
                if (hot == 3 || quiet == 6) { if (!test) Apps.Log(hot == 3 ? "O vigia reabriu: travado, gastando processador" : "O vigia reabriu: congelado"); try { p.Kill(); p.WaitForExit(3000); } catch { } break; }
            }
        }
        catch (ArgumentException) { } // já tinha caído
        catch (InvalidOperationException) { } // caiu durante a medida
        if (stop.WaitOne(300)) return;
        falls = DateTime.UtcNow - born > TimeSpan.FromMinutes(2) ? 1 : falls + 1;
        if (falls > 3) { if (!test) Taskbar.Restore(); return; }
        var i = new ProcessStartInfo(a[3]) { UseShellExecute = false }; i.ArgumentList.Add("--voltou"); i.ArgumentList.Add(falls.ToString());
        if (test) { i.ArgumentList.Add("--teste"); i.ArgumentList.Add("--com-vigia"); }
        try { Process.Start(i)?.Dispose(); } catch { if (!test) Taskbar.Restore(); }
    }
}
