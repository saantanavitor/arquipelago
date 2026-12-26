using System.Runtime.InteropServices;

namespace Arquipelago;

/// <summary>Música em andamento, pelo controle de mídia do Windows. Fala direto com a interface, sem pacotes extras.</summary>
static unsafe class Media
{
    public sealed record Track(string Title, string Artist, bool Playing);
    public static volatile Track Now;
    public static event Action Changed;
    static readonly System.Collections.Concurrent.ConcurrentQueue<int> orders = new();
    static readonly AutoResetEvent wake = new(false);

    public const int Next = 16, Previous = 17, Toggle = 20; // posição da função na interface da sessão
    public static void Do(int what) { orders.Enqueue(what); wake.Set(); }

    public static void Start() => new Thread(Loop) { IsBackground = true, Name = "musica" }.Start();

    static void Loop()
    {
        RoInitialize(1);
        IntPtr mgr = IntPtr.Zero;
        while (true)
        {
            Track t = null;
            try
            {
                if (mgr == IntPtr.Zero) mgr = Manager();
                IntPtr s = Get(mgr, 6);
                if (s != IntPtr.Zero)
                    try
                    {
                        while (orders.TryDequeue(out int o)) Release(Wait(Get(s, o), false));
                        IntPtr p = Wait(Get(s, 7), true), info = Get(s, 9);
                        int status = 0;
                        if (info != IntPtr.Zero) { ((delegate* unmanaged<IntPtr, int*, int>)Slot(info, 7))(info, &status); Release(info); }
                        if (p != IntPtr.Zero) { t = new Track(Text(p, 6), Text(p, 9), status == 4); Release(p); }
                        if (string.IsNullOrWhiteSpace(t?.Title)) t = null;
                    }
                    finally { Release(s); }
            }
            catch { mgr = IntPtr.Zero; }
            if (!Equals(t, Now)) { Now = t; Changed?.Invoke(); }
            if (wake.WaitOne(1000)) Thread.Sleep(250); // dá tempo de o player reagir
        }
    }

    static void* Slot(IntPtr o, int i) => (*(void***)o)[i];
    static IntPtr Get(IntPtr o, int i) { IntPtr r; int hr = ((delegate* unmanaged<IntPtr, IntPtr*, int>)Slot(o, i))(o, &r); if (hr < 0) Marshal.ThrowExceptionForHR(hr); return r; }
    static void Release(IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); }

    static IntPtr Manager()
    {
        const string name = "Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager";
        WindowsCreateString(name, name.Length, out var h);
        var iid = new Guid("2050c4ee-11a0-57de-aed7-c97c70338245");
        int hr = RoGetActivationFactory(h, ref iid, out var f);
        WindowsDeleteString(h);
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        try { return Wait(Get(f, 6), true); } finally { Release(f); }
    }

    // Espera uma operação assíncrona do Windows terminar, por no máximo 2 s.
    static IntPtr Wait(IntPtr op, bool result)
    {
        var iid = new Guid("00000036-0000-0000-C000-000000000046"); // IAsyncInfo
        if (Marshal.QueryInterface(op, ref iid, out var info) < 0) { Release(op); throw new COMException(); }
        try
        {
            int st = 0;
            for (int i = 0; i < 200; i++)
            {
                ((delegate* unmanaged<IntPtr, int*, int>)Slot(info, 7))(info, &st);
                if (st != 0) break;
                Thread.Sleep(10);
            }
            if (st != 1) throw new TimeoutException();
            return result ? Get(op, 8) : IntPtr.Zero;
        }
        finally { Release(info); Release(op); }
    }

    static string Text(IntPtr o, int i)
    {
        IntPtr h = Get(o, i);
        if (h == IntPtr.Zero) return "";
        try { return Marshal.PtrToStringUni(WindowsGetStringRawBuffer(h, out int n), n); } finally { WindowsDeleteString(h); }
    }

    [DllImport("combase.dll")] static extern int RoInitialize(int t);
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr n, ref Guid iid, out IntPtr f);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out IntPtr h);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
    [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out int n);
}
