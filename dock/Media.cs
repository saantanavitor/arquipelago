using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace Arquipelago;

/// <summary>Música em andamento, pelo controle de mídia do Windows. Fala direto com a interface, sem pacotes extras.</summary>
static unsafe class Media
{
    public sealed record Track(string Title, string Artist, bool Playing);
    public static volatile Track Now;
    /// <summary>A capa, e ela reduzida a poucos pontos, para colorir o fundo do cartão.</summary>
    public sealed record Art(BitmapSource Image, BitmapSource Tint);
    public static volatile Art Cover;
    public static event Action Changed;
    static readonly System.Collections.Concurrent.ConcurrentQueue<int> orders = new();
    static readonly AutoResetEvent wake = new(false);

    public const int Next = 16, Previous = 17, Toggle = 20; // posição da função na interface da sessão
    public static void Do(int what) { orders.Enqueue(what); wake.Set(); }

    public static void Start() => new Thread(Loop) { IsBackground = true, Name = "musica" }.Start();

    static void Loop()
    {
        RoInitialize(1);
        IntPtr mgr = IntPtr.Zero; string song = null; byte[] last = null; int beat = 0;
        while (true)
        {
            Track t = null; byte[] art = null; bool looked = false;
            try
            {
                if (mgr == IntPtr.Zero) mgr = Manager();
                IntPtr s = Get(mgr, 6);
                if (s != IntPtr.Zero)
                    try
                    {
                        while (orders.TryDequeue(out int o)) try { Release(Wait(Get(s, o), false)); } catch { } // um player que não responde não esconde a música
                        int status = 0; IntPtr info = Get(s, 9);
                        if (info != IntPtr.Zero) { ((delegate* unmanaged<IntPtr, int*, int>)Slot(info, 7))(info, &status); Release(info); }
                        IntPtr p = Wait(Get(s, 7), true);
                        if (p != IntPtr.Zero) try { t = new Track(Text(p, 6), Text(p, 9), status == 4);
                            // Muitos players trocam o título antes da capa: olha algumas vezes depois da troca e para.
                            string now = t.Title + "\n" + t.Artist; if (now != song) { song = now; beat = 0; } else if (beat < 99) beat++;
                            if (beat is 0 or 1 or 2 or 4 or 8) { looked = true; try { art = Picture(p); } catch { } }
                        } finally { Release(p); }
                        if (string.IsNullOrWhiteSpace(t?.Title)) t = null;
                    }
                    finally { Release(s); }
                else orders.Clear(); // sem player, o clique não fica guardado para o próximo
            }
            catch { Release(mgr); mgr = IntPtr.Zero; } // sem soltar, um player com defeito somava um por segundo
            bool fresh = !Equals(t, Now);
            if (t == null) { fresh |= Cover != null; Cover = null; last = null; song = null; }
            else if (looked && art != null && (last == null || !art.AsSpan().SequenceEqual(last))) { last = art; Cover = Decode(art); fresh = true; }
            else if (looked && art == null && beat >= 2 && Cover != null) { last = null; Cover = null; fresh = true; } // esta não tem capa
            if (fresh) { Now = t; Changed?.Invoke(); }
            if (wake.WaitOne(1000)) Thread.Sleep(250); // dá tempo de o player reagir
        }
    }

    /// <summary>A capa que o player entregou ao Windows. Nada é buscado na internet.</summary>
    static byte[] Picture(IntPtr track)
    {
        IntPtr r = Get(track, 15); if (r == IntPtr.Zero) return null;
        IntPtr s = IntPtr.Zero;
        try
        {
            s = Wait(Get(r, 6), true); if (s == IntPtr.Zero) return null;
            var iid = typeof(System.Runtime.InteropServices.ComTypes.IStream).GUID;
            if (CreateStreamOverRandomAccessStream(s, ref iid, out var f) < 0) return null;
            try
            {
                var o = new MemoryStream(); var b = new byte[65536]; int n = 0;
                do { f.Read(b, b.Length, (IntPtr)(&n)); o.Write(b, 0, n); } while (n > 0 && o.Length < 8 << 20);
                return o.Length > 0 ? o.ToArray() : null;
            }
            finally { Marshal.ReleaseComObject(f); }
        }
        finally { Release(s); Release(r); }
    }
    public static Art Decode(byte[] b)
    {
        BitmapSource At(int wide) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; i.DecodePixelHeight = wide; i.StreamSource = new MemoryStream(b); i.EndInit(); i.Freeze(); return i; }
        try { return new(At(160), At(5)); } catch { return null; }
    }
    [DllImport("shcore.dll")] static extern int CreateStreamOverRandomAccessStream(IntPtr s, ref Guid iid, out System.Runtime.InteropServices.ComTypes.IStream o);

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
