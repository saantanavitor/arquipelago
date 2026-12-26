using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Arquipelago;

/// <summary>
/// Abre o DeepSeek Harness num projeto. O link do app dele não aceita pasta; então usa o comando oficial "dsh web", que serve
/// a mesma tela só para este PC. Um servidor para todos os projetos (dois ao mesmo tempo apagam a lista um do outro), com um
/// endereço local por projeto: a tela lembra a última conversa por endereço, e por isso cada projeto retoma a sua.
/// </summary>
static class DeepSeek
{
    public const int Slots = 40;
    public static int Port = 38917;
    public static string Home;                        // só nos testes
    public static Action<string> Browse = Show;       // idem
    static Process server; static string token; static IntPtr job;
    static readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    static readonly Dictionary<Project, IntPtr> windows = new();
    static DateTime seen; static bool warned; static DispatcherTimer watch;

    /// <summary>O programa instalado, ou nulo.</summary>
    public static string Exe { get; private set; }
    static string Command => Path.Combine(Path.GetDirectoryName(Exe), @"resources\runtime\cli\bin\dsh.cmd");
    public static void Find(IReadOnlyList<Entry> index)
    {
        string e = index.FirstOrDefault(x => x.Name == "DeepSeek Harness")?.Target; if (!File.Exists(e)) e = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\DeepSeek Harness\DeepSeek Harness.exe");
        Exe = File.Exists(e) ? e : null; if (Exe != null && !File.Exists(Command)) Exe = null;
    }
    public static bool Running => server is { HasExited: false } && token != null;

    /// <summary>O app do DeepSeek aberto por fora (os servidores não têm janela).</summary>
    static bool AppOpen() { foreach (var p in Process.GetProcessesByName("DeepSeek Harness")) using (p) try { if (p.MainWindowHandle != IntPtr.Zero) return true; } catch { } return false; }

    /// <summary>Abre o projeto. Devolve o motivo quando não dá.</summary>
    public static async Task<string> Open(Project p)
    {
        if (Exe == null) return "O DeepSeek Harness não está instalado";
        if (windows.TryGetValue(p, out var w) && Running && Titled(w)) { if (Native.IsIconic(w)) ShowWindow(w, 9); Native.SetForegroundWindow(w); return null; }
        if (await Task.Run(AppOpen)) return "Feche o app do DeepSeek e clique de novo";
        try
        {
            if (!Running && !await Start()) return "O DeepSeek não abriu";
            string host = $"d{p.Slot}.localhost:{Port}", cookie = await Enter(host);
            var made = await Call(host, cookie, "workspace/create", new { path = p.Folder }); string id = made.GetProperty("workspace").GetProperty("workspaceId").GetString();
            if (made.GetProperty("created").GetBoolean()) try { await Call(host, cookie, "workspace/rename", new { workspaceId = id, title = p.Name }); } catch { }
            // Na primeira vez não há conversa para retomar: a tela abre no projeto da conversa mais nova, que passa a ser esta.
            if (!p.Started) { await Call(host, cookie, "session/create", new { workspaceId = id }); }
            var before = Windows(); Browse($"http://{host}/?token={token}"); if (!p.Started) { p.Started = true; Projects.Save(); }
            _ = Follow(p, before); return null;
        }
        catch (Exception e) { try { File.AppendAllText(Path.Combine(Apps.Dir, "erros.log"), $"{DateTime.Now} {e.Message}\n"); } catch { } return "O DeepSeek não respondeu"; }
    }

    static async Task<bool> Start()
    {
        Stop();
        var i = new ProcessStartInfo(Command) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) };
        foreach (var a in new[] { "web", "--no-open", "--port", Port.ToString() }) i.ArgumentList.Add(a);
        for (int n = 0; n < Slots; n++) { i.ArgumentList.Add("--trusted-host"); i.ArgumentList.Add($"d{n}.localhost:{Port}"); }
        if (Home != null) i.Environment["DSH_HOME"] = Home;
        var got = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var s = new Process { StartInfo = i, EnableRaisingEvents = true };
        s.OutputDataReceived += (_, e) => { if (e.Data != null && Regex.Match(e.Data, @"[?&]token=([\w-]+)") is { Success: true } m) got.TrySetResult(m.Groups[1].Value); };
        s.ErrorDataReceived += (_, _) => { }; s.Exited += (_, _) => got.TrySetResult(null);
        s.Start(); Leash(s); s.BeginOutputReadLine(); s.BeginErrorReadLine(); server = s;
        token = await Task.WhenAny(got.Task, Task.Delay(25000)) == got.Task ? got.Task.Result : null;
        if (token == null) { Stop(); return false; }
        seen = DateTime.UtcNow; warned = false; Watch(); return true;
    }

    public static void Stop() { var s = server; server = null; token = null; windows.Clear(); watch?.Stop(); if (s != null) try { if (!s.HasExited) s.Kill(true); } catch { } }

    static async Task<string> Enter(string host)
    {
        var q = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{Port}/?token={token}"); q.Headers.Host = host;
        using var r = await http.SendAsync(q); return r.Headers.TryGetValues("Set-Cookie", out var c) ? c.First().Split(';')[0] : throw new InvalidOperationException("DeepSeek: sem entrada " + (int)r.StatusCode);
    }
    static async Task<JsonElement> Call(string host, string cookie, string method, object request)
    {
        var q = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{Port}/api/{method}") { Content = new StringContent(JsonSerializer.Serialize(new { type = "client-request", rpcId = Guid.NewGuid().ToString(), method, payload = new { args = new { request } } }), Encoding.UTF8, "application/json") };
        q.Headers.Host = host; q.Headers.Add("Origin", "http://" + host); q.Headers.Add("Cookie", cookie);
        using var r = await http.SendAsync(q); var o = JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("result");
        return o.GetProperty("ok").GetBoolean() ? o.GetProperty("value") : throw new InvalidOperationException($"DeepSeek: {method} {o.GetProperty("error").GetProperty("code")}");
    }

    /// <summary>Navegador padrão da família do Chrome abre como janela própria, sem abas; os outros, como página comum.</summary>
    static void Show(string url)
    {
        string exe = null;
        try
        {
            using var c = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\http\UserChoice");
            using var k = Registry.ClassesRoot.OpenSubKey(c?.GetValue("ProgId") + @"\shell\open\command"); exe = Regex.Match(k?.GetValue(null) as string ?? "", "^\"([^\"]+)\"").Groups[1].Value;
        }
        catch { }
        if (File.Exists(exe) && Regex.IsMatch(exe, @"\\(brave|chrome|msedge|vivaldi)\.exe$", RegexOptions.IgnoreCase)) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, ArgumentList = { "--app=" + url } });
        else BarView.Run(url);
    }

    static bool Titled(IntPtr h) => Native.IsWindow(h) && Native.Title(h).Contains("DeepSeek Harness");
    static List<IntPtr> Windows() { Watched.Refresh(); return Watched.Order.Where(Titled).ToList(); }
    static readonly Apps Watched = new(true);
    static async Task Follow(Project p, List<IntPtr> before)
    {
        for (int i = 0; i < 40; i++) { await Task.Delay(300); if (Windows().Except(before).FirstOrDefault() is var h && h != IntPtr.Zero) { windows[p] = h; return; } }
    }

    // Meia hora sem nenhuma janela aberta: fecha o servidor, que ocupa uns 250 MB.
    static void Watch()
    {
        if (watch == null)
        {
            watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
            watch.Tick += async (_, _) =>
            {
                if (!Running) { Stop(); return; }
                if (Windows().Count > 0) seen = DateTime.UtcNow; else if (DateTime.UtcNow - seen > TimeSpan.FromMinutes(30)) { Stop(); return; }
                if (!warned && await Task.Run(AppOpen)) { warned = true; Toast.Say("Use só um DeepSeek por vez: o app ou o painel", "\uE783"); }
            };
        }
        watch.Start();
    }

    // O servidor fica preso ao Arquipélago: se ele fechar, por qualquer motivo, o servidor fecha junto.
    static void Leash(Process s)
    {
        if (job == IntPtr.Zero)
        {
            job = CreateJobObject(IntPtr.Zero, null); int size = IntPtr.Size == 8 ? 144 : 112; var mem = Marshal.AllocHGlobal(size);
            for (int i = 0; i < size; i++) Marshal.WriteByte(mem, i, 0); Marshal.WriteInt32(mem, 16, 0x2000); SetInformationJobObject(job, 9, mem, size); Marshal.FreeHGlobal(mem);
        }
        AssignProcessToJobObject(job, s.Handle);
    }
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string n);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr j, int c, IntPtr i, int s);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr j, IntPtr p);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
}
