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
    public static void Ask() { if (hwnd != IntPtr.Zero) SendNotifyMessage((IntPtr)0xFFFF, Taskbar.Created, IntPtr.Zero, IntPtr.Zero); }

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
                if (cd.dwData == 1 && cd.cbData >= 288) Read(cd.lpData, cd.cbData);
                else if (cd.dwData == 3 && cd.cbData >= 24 && Where(cd.lpData) is { } r) return r;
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
    static void Read(IntPtr p, int size)
    {
        uint U(int o) => (uint)Marshal.ReadInt32(p, o);
        uint msg = U(4), owner = U(12), id = U(16), flags = U(20);
        if (msg == 2) { ui.BeginInvoke(() => { if (Icons.RemoveAll(i => i.Hwnd == owner && i.Id == id) > 0) Changed?.Invoke(); }); return; }
        if (msg is not (0 or 1 or 4)) return;
        string exe = Native.ExeOf((IntPtr)owner);
        if (exe == null || exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return; // volume, rede etc. do próprio Windows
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
        try { Directory.CreateDirectory(Apps.Dir); File.WriteAllText(PinFile, JsonSerializer.Serialize(pins, new JsonSerializerOptions { WriteIndented = true })); } catch { }
        Changed?.Invoke();
    }

    public static void ToggleSide(TrayIcon i)
    {
        string n = Path.GetFileName(i.Exe);
        if (!right.Remove(n)) right.Add(n);
        foreach (var x in Icons) x.Right = right.Contains(Path.GetFileName(x.Exe));
        try { Directory.CreateDirectory(Apps.Dir); File.WriteAllText(RightFile, JsonSerializer.Serialize(right)); } catch { }
        Changed?.Invoke();
    }

    public static void Click(TrayIcon i, bool right, bool down, bool twice = false)
    {
        if (i.Callback == 0) return;
        Native.GetWindowThreadProcessId((IntPtr)i.Hwnd, out int pid);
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
