using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Arquipelago;

sealed class TrayIcon
{
    public uint Hwnd, Id, Callback, Version;
    public string Exe, Tip; public bool Hidden, Pinned, Right;
    public BitmapSource Image;
    public string Key => $"{Hwnd}:{Id}";
}

/// <summary>
/// Bandeja. Os programas mandam os ícones para a janela "Shell_TrayWnd"; aqui há uma com esse nome,
/// que lê cada aviso e o repassa à verdadeira. Nada é injetado em outros programas.
/// </summary>
static class Tray
{
    public static readonly List<TrayIcon> Icons = new(); // só na thread da interface
    public static event Action Changed;
    /// <summary>Onde cada ícone está na tela, para quem pergunta ao Windows (ex.: rodinha do mouse sobre o ícone).</summary>
    public static readonly ConcurrentDictionary<(string key, IntPtr monitor), Native.RECT> Rects = new();

    static readonly string PinFile = Path.Combine(Apps.Dir, "bandeja.json");
    static readonly string RightFile = Path.Combine(Apps.Dir, "bandeja-direita.json");
    static HashSet<string> right = new(StringComparer.OrdinalIgnoreCase); // programas ao lado do som; os demais ficam à esquerda
    static Dictionary<string, bool> pins = new(StringComparer.OrdinalIgnoreCase);
    static Dispatcher ui;
    static IntPtr hwnd, real;
    static WndProc proc; // referência viva: o Windows guarda só o ponteiro
    delegate IntPtr WndProc(IntPtr h, int m, IntPtr w, IntPtr l);

    public static void Start(Dispatcher d)
    {
        ui = d;
        try { if (File.Exists(PinFile)) pins = new(JsonSerializer.Deserialize<Dictionary<string, bool>>(File.ReadAllText(PinFile)), StringComparer.OrdinalIgnoreCase); } catch { }
        try { if (File.Exists(RightFile)) right = new(JsonSerializer.Deserialize<string[]>(File.ReadAllText(RightFile)), StringComparer.OrdinalIgnoreCase); } catch { }
        var t = new Thread(Loop) { IsBackground = true, Name = "bandeja" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        // Programa que fechou sem avisar deixa o ícone para trás.
        var clean = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        clean.Tick += (_, _) => { if (Icons.RemoveAll(i => !Native.IsWindow((IntPtr)i.Hwnd)) > 0) Changed?.Invoke(); };
        clean.Start();
    }

    static void Loop()
    {
        proc = Proc;
        var c = new WNDCLASS { lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = GetModuleHandle(null), lpszClassName = "Shell_TrayWnd" };
        RegisterClass(ref c);
        hwnd = CreateWindowEx(0x88 /* topmost, tool */, "Shell_TrayWnd", null, unchecked((int)0x80000000), 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, c.hInstance, IntPtr.Zero);
        Front();
        SetTimer(hwnd, (IntPtr)1, 200, IntPtr.Zero);
        Ask();
        while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
    }

    // Precisa ser a primeira com esse nome para receber os avisos.
    /// <summary>Pede os ícones de novo a todos os programas. Preciso depois de Aside: avisos dados naquele instante não passam por aqui.</summary>
    public static void Ask()
    {
        Call(); int mine = Interlocked.Increment(ref asked);
        // Um programa ocupado naquele instante (a Steam, por exemplo) ficava sem ícone: repete uma vez.
        Task.Delay(6000).ContinueWith(_ => { if (mine == asked) Call(); });
    }
    static volatile int asked;
    static void Call() { if (hwnd != IntPtr.Zero) SendNotifyMessage((IntPtr)0xFFFF, Taskbar.Created, IntPtr.Zero, IntPtr.Zero); }

    static volatile bool aside;
    static void Front() { if (!aside) Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x13); }

    /// <summary>Tira a nossa janela da frente por um instante, para o pedido chegar direto à barra verdadeira.</summary>
    public static void Aside(Action a)
    {
        if (hwnd == IntPtr.Zero) { a(); return; }
        aside = true;
        try { Native.SetWindowPos(hwnd, new IntPtr(1), 0, 0, 0, 0, 0x13); a(); }
        finally { aside = false; Front(); }
    }

    static IntPtr Proc(IntPtr h, int m, IntPtr w, IntPtr l)
    {
        try
        {
            if (m == 0x113) { Front(); return IntPtr.Zero; }
            if (m == Taskbar.Created) return IntPtr.Zero;
            if (m == 0x4A && l != IntPtr.Zero)
            {
                var cd = Marshal.PtrToStructure<COPYDATA>(l);
                if (cd.dwData == 1 && cd.cbData >= 288) { var say = Read(cd.lpData, cd.cbData); var res = Forward(m, w, l); return say is { } s ? (IntPtr)s : res; }
                if (cd.dwData == 3 && cd.cbData >= 24 && Where(cd.lpData) is { } r) return r;
                return Forward(m, w, l);
            }
            if (m is 0x1C or 0x111 || m >= 0x400) return Forward(m, w, l);
        }
        catch { }
        return DefWindowProc(h, m, w, l);
    }

    static IntPtr Forward(int m, IntPtr w, IntPtr l)
    {
        if (real == IntPtr.Zero || !Native.IsWindow(real)) real = Taskbar.Bars().FirstOrDefault();
        if (real == IntPtr.Zero) return IntPtr.Zero;
        if (m == 0x400 + 372) { Native.PostMessage(real, m, w, l); return IntPtr.Zero; }
        SendMessageTimeout(real, m, w, l, 2, 4000, out var res);
        return res;
    }

    // Formato interno do Windows (campos de 32 bits, mesmo em 64 bits).
    /// <summary>
    /// Devolve o que responder ao programa, ou nulo para valer a resposta da barra verdadeira. Quando os ícones são pedidos de novo, ela
    /// recusa os que já tem, e o programa, achando que falhou, deixa de dizer que formato de clique usa. Aqui ele entrou: a resposta é sim.
    /// </summary>
    static int? Read(IntPtr p, int size)
    {
        uint U(int o) => (uint)Marshal.ReadInt32(p, o);
        uint msg = U(4), owner = U(12), id = U(16), flags = U(20);
        if (msg == 2) { ui.BeginInvoke(() => { if (Icons.RemoveAll(i => i.Hwnd == owner && i.Id == id) > 0) Changed?.Invoke(); }); heard.Remove((owner, id)); return null; }
        if (msg is not (0 or 1 or 4)) return null;
        string exe = Native.ExeOf((IntPtr)owner);
        if (exe == null || exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return null; // volume, rede etc. do próprio Windows
        uint cb = U(24), icon = U(28), state = U(288), mask = size >= 296 ? U(292) : 0, ver = size >= 812 ? U(808) : 0;
        string tip = (flags & 4) != 0 ? Marshal.PtrToStringUni(p + 32, 128).Split('\0')[0].Trim() : null;
        BitmapSource img = null;
        if ((flags & 2) != 0 && icon != 0)
            try { img = Imaging.CreateBitmapSourceFromHIcon((IntPtr)icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); img.Freeze(); } catch { }
        ui.BeginInvoke(() =>
        {
            var i = Icons.FirstOrDefault(x => x.Hwnd == owner && x.Id == id);
            if (i == null)
            {
                if (msg == 4) return;
                Icons.Add(i = new TrayIcon { Hwnd = owner, Id = id, Exe = exe });
                i.Right = right.Contains(Path.GetFileName(exe));
                i.Pinned = !pins.TryGetValue(exe, out bool b) || b; // todos à vista, menos os que o usuário tirou
            }
            if (msg == 4) { i.Version = ver; return; }
            if ((flags & 1) != 0) i.Callback = cb;
            if (img != null) i.Image = img;
            if (tip != null) i.Tip = tip;
            if ((flags & 8) != 0 && (mask & 1) != 0) i.Hidden = (state & 1) != 0;
            Changed?.Invoke();
        });
        return Answer(owner, id, msg, (flags & 1) != 0);
    }

    static readonly Dictionary<(uint, uint), int> heard = new(); // só na thread da bandeja: -1 já disse por onde avisar; senão, quantas vezes foi recusado
    /// <summary>Ícone que só se atualiza, sem ter dito por onde quer saber dos cliques: recusa, para ele se registrar de novo. Três vezes no máximo.</summary>
    public static int Answer(uint owner, uint id, uint msg, bool tells)
    {
        var k = (owner, id); int n = heard.GetValueOrDefault(k);
        if (heard.Count > 300) foreach (var old in heard.Keys.Where(o => !Native.IsWindow((IntPtr)o.Item1)).ToList()) heard.Remove(old);
        if (tells) heard[k] = -1; else if (msg == 1 && n is >= 0 and < 3) { heard[k] = n + 1; return 0; }
        return 1;
    }

    // "Onde está o ícone X?" (Shell_NotifyIconGetRect)
    static IntPtr? Where(IntPtr p)
    {
        int part = Marshal.ReadInt32(p, 4);
        string key = $"{(uint)Marshal.ReadInt32(p, 16)}:{(uint)Marshal.ReadInt32(p, 20)}";
        Native.GetCursorPos(out var c);
        var all = Rects.Where(k => k.Key.key == key).Select(k => k.Value).ToList();
        if (all.Count == 0 || part is not (1 or 2)) return null;
        var r = all.OrderBy(q => Math.Abs((q.Left + q.Right) / 2 - c.X)).First();
        int x = part == 1 ? r.Left : r.Right, y = part == 1 ? r.Top : r.Bottom;
        return (IntPtr)((x & 0xFFFF) | (y << 16));
    }

    public static void TogglePin(TrayIcon i)
    {
        bool on = !i.Pinned;
        foreach (var x in Icons.Where(x => x.Exe == i.Exe)) x.Pinned = on;
        pins[i.Exe] = on;
        Apps.Save(PinFile, JsonSerializer.Serialize(pins, new JsonSerializerOptions { WriteIndented = true }));
        Changed?.Invoke();
    }

    public static void ToggleSide(TrayIcon i)
    {
        string n = Path.GetFileName(i.Exe);
        if (!right.Remove(n)) right.Add(n);
        foreach (var x in Icons) x.Right = right.Contains(Path.GetFileName(x.Exe));
        Apps.Save(RightFile, JsonSerializer.Serialize(right));
        Changed?.Invoke();
    }

    /// <summary>from é a janela onde está o ícone. Como na barra do Windows, ela fica em foco antes do menu: sem isso, alguns programas fecham o menu na hora.</summary>
    public static void Click(TrayIcon i, bool right, bool down, bool twice = false, IntPtr from = default)
    {
        if (i.Callback == 0) return;
        if (down) already = Shown();
        Native.GetWindowThreadProcessId((IntPtr)i.Hwnd, out int pid);
        if (right && !down) { if (from != IntPtr.Zero) Native.SetForegroundWindow(from); Follow(pid, i.Exe); }
        AllowSetForegroundWindow(pid);
        void Send(int m)
        {
            Native.GetCursorPos(out var c);
            var (w, l) = i.Version >= 4 ? ((c.X & 0xFFFF) | (c.Y << 16), (int)((uint)m | (i.Id << 16))) : ((int)i.Id, m);
            SendNotifyMessage((IntPtr)i.Hwnd, (int)i.Callback, (IntPtr)w, (IntPtr)l);
        }
        if (twice) { Send(0x203); return; }
        Send(right ? (down ? 0x204 : 0x205) : (down ? 0x201 : 0x202));
        if (!down && i.Version >= 3) Send(right ? 0x7B : 0x400);
    }

    static HashSet<IntPtr> already; // o que já estava aberto antes do último clique num ícone
    /// <summary>
    /// Clique na barra ou no painel, que nunca pegam o foco. O menu de um ícone só fecha quando perde o foco:
    /// se é ele que está na frente, tira dele.
    /// </summary>
    public static void Dismiss(IntPtr bar) { if (already != null && Opened(Native.GetForegroundWindow(), already)) Native.SetForegroundWindow(bar); }
    /// <summary>Menu ou janelinha aberta depois do clique; janela comum não conta. O menu da Steam tem título e botão de minimizar, mas é marcado como janela auxiliar (0x80).</summary>
    public static bool Opened(IntPtr f, HashSet<IntPtr> before) => f != IntPtr.Zero && !before.Contains(f) && Native.IsWindowVisible(f) && ((Native.GetWindowLong(f, -20) & 0x80) != 0 || (Native.GetWindowLong(f, -16) & 0x20000) == 0);

    static DispatcherTimer follow;
    /// <summary>
    /// Programas supõem os ícones no canto direito e podem abrir o menu no monitor vizinho: traz para junto do mouse.
    /// E há os que derrubam o próprio menu (Blish HUD com o jogo aberto): aí o painel oferece o fechar dele.
    /// </summary>
    static void Follow(int pid, string exe)
    {
        follow?.Stop(); HashSet<IntPtr> before = Popups(pid), all = Shown(); Native.GetCursorPos(out var c); var until = DateTime.UtcNow.AddSeconds(1); var menu = IntPtr.Zero; Pressed();
        // Há programas em que outro processo desenha o menu: se algo novo apareceu junto do mouse, o menu é esse.
        bool Elsewhere() => Shown().Except(all).Any(h => Native.GetWindowRect(h, out var r) && c.X >= r.Left - 40 && c.X <= r.Right + 40 && c.Y >= r.Top - 40 && c.Y <= r.Bottom + 40);
        void Offer() => AppRow.Ask("Fechar " + Sound.NameOf(exe), () => End(pid));
        var t = follow = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
        t.Tick += (_, _) =>
        {
            if (Pressed()) { t.Stop(); return; }
            // Passou o tempo e nenhum menu foi visto: o programa o derrubou rápido demais.
            if (DateTime.UtcNow > until) { t.Stop(); if (menu == IntPtr.Zero && before.Count > 0 && Native.GetForegroundWindow() is var f && (Native.GetWindowThreadProcessId(f, out int own) == 0 || own != pid || before.Contains(f)) && !Elsewhere()) Offer(); return; }
            if (menu != IntPtr.Zero)
            {
                if (Native.IsWindowVisible(menu)) return;
                t.Stop(); Offer(); return;
            }
            foreach (var h in Popups(pid).Except(before))
            {
                if (!Native.GetWindowRect(h, out var r)) continue;
                menu = h; until = DateTime.UtcNow.AddSeconds(1.5);
                var m = Native.Monitors().Select(m => m.i.Monitor).FirstOrDefault(m => c.X >= m.Left && c.X < m.Right && c.Y >= m.Top && c.Y < m.Bottom);
                if (Beside(r, c, m) is { } p) Native.SetWindowPos(h, IntPtr.Zero, p.X, p.Y, 0, 0, 0x15);
                return;
            }
        };
        t.Start();
    }
    /// <summary>Lugar novo do menu, ou null se ele já está junto do mouse, no mesmo monitor.</summary>
    public static (int X, int Y)? Beside(Native.RECT menu, Native.POINT c, Native.RECT mon)
    {
        int x = (menu.Left + menu.Right) / 2; if (mon.Width <= 0 || x >= mon.Left && x < mon.Right && c.X >= menu.Left - 200 && c.X <= menu.Right + 200) return null;
        return (Math.Clamp(c.X, mon.Left, Math.Max(mon.Left, mon.Right - menu.Width)), Math.Clamp(c.Y - menu.Height, mon.Top, Math.Max(mon.Top, mon.Bottom - menu.Height)));
    }
    /// <summary>Todas as janelas à vista, menos as nossas.</summary>
    static HashSet<IntPtr> Shown()
    {
        var o = new HashSet<IntPtr>();
        EnumWindows((h, _) => { if (Native.IsWindowVisible(h)) { Native.GetWindowThreadProcessId(h, out int p); if (p != Environment.ProcessId) o.Add(h); } return true; }, IntPtr.Zero);
        return o;
    }
    static HashSet<IntPtr> Popups(int pid)
    {
        var o = new HashSet<IntPtr>();
        EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out int p); if (p == pid && Native.IsWindowVisible(h) && (Native.GetWindowLong(h, -16) & 0xC00000) != 0xC00000) o.Add(h); return true; }, IntPtr.Zero);
        return o;
    }
    // Clique ou Esc desde a última pergunta: foi a pessoa que fechou o menu.
    static bool Pressed() { bool o = false; foreach (int k in new[] { 1, 2, 27 }) o |= (GetAsyncKeyState(k) & 0x8001) != 0; return o; }
    /// <summary>Pede para fechar, como o X da janela. Nada é encerrado à força.</summary>
    static void End(int pid) { foreach (var h in Popups(pid)) Native.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);

    [StructLayout(LayoutKind.Sequential)] struct COPYDATA { public long dwData; public int cbData; public IntPtr lpData; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public int style; public IntPtr lpfnWndProc; public int a, b; public IntPtr hInstance, hIcon, hCursor, hbr; public string menu, lpszClassName; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public int m; public IntPtr w, l; public int t; public Native.POINT p; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern short RegisterClass(ref WNDCLASS c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string c, string t, int s, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, int a, int b);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, int ms, IntPtr f);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int f, int ms, out IntPtr r);
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
}
