using System.Diagnostics;
using System.IO;

namespace Arquipelago;

/// <summary>
/// Um segundo processo, bem leve, que só espera. Se o programa cair ou for encerrado à força, ele abre de novo;
/// se cair várias vezes seguidas, devolve a barra do Windows. Sair pelo menu encerra os dois.
/// </summary>
static class Guard
{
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

    public static void Watch(string[] a)
    {
        bool test = a.Contains("--teste"); int falls = int.Parse(a[2]); var born = DateTime.UtcNow;
        using var stop = new EventWaitHandle(false, EventResetMode.ManualReset, "Arquipelago.Fechar" + Suffix(test));
        try
        {
            using var p = Process.GetProcessById(int.Parse(a[1])); using var end = new ManualResetEvent(false) { SafeWaitHandle = new(p.SafeHandle.DangerousGetHandle(), false) };
            if (WaitHandle.WaitAny(new WaitHandle[] { stop, end }) == 0) return; // saiu porque você pediu
        }
        catch (ArgumentException) { } // já tinha caído
        if (stop.WaitOne(300)) return;
        falls = DateTime.UtcNow - born > TimeSpan.FromMinutes(2) ? 1 : falls + 1;
        if (falls > 3) { if (!test) Taskbar.Restore(); return; }
        var i = new ProcessStartInfo(a[3]) { UseShellExecute = false }; i.ArgumentList.Add("--voltou"); i.ArgumentList.Add(falls.ToString());
        if (test) { i.ArgumentList.Add("--teste"); i.ArgumentList.Add("--com-vigia"); }
        try { Process.Start(i)?.Dispose(); } catch { if (!test) Taskbar.Restore(); }
    }
}
