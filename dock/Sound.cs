using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Arquipelago;

/// <summary>Volume e saída de som.</summary>
static class Sound
{
    public sealed record Output(string Id, string Name, bool InUse);

    public static (int level, bool mute)? Read() => Use<(int, bool)?>(v => { v.GetMasterVolumeLevelScalar(out float f); v.GetMute(out bool m); return ((int)Math.Round(f * 100), m); });
    public static void Set(int level) => Use(v => { var g = Guid.Empty; v.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 100) / 100f, ref g); if (level > 0) v.SetMute(false, ref g); return 0; });
    public static void ToggleMute() => Use(v => { var g = Guid.Empty; v.GetMute(out bool m); v.SetMute(!m, ref g); return 0; });

    public static void Mute(bool on) => Use(v => { var g = Guid.Empty; v.SetMute(on, ref g); return 0; });

    public sealed record App(string Path, string Name, int Level, bool Mute);

    /// <summary>Programas com som aberto agora, um por executável.</summary>
    public static List<App> Apps()
    {
        var o = new Dictionary<string, App>(StringComparer.OrdinalIgnoreCase);
        Each((path, v) =>
        {
            v.GetMasterVolume(out float f); v.GetMute(out bool m);
            if (!o.ContainsKey(path)) o[path] = new App(path, NameOf(path), (int)Math.Round(f * 100), m);
        });
        return o.Values.OrderBy(a => a.Name).ToList();
    }
    public static void SetApp(string path, int level) => Each((p, v) => { if (!p.Equals(path, StringComparison.OrdinalIgnoreCase)) return; var g = Guid.Empty; v.SetMasterVolume(Math.Clamp(level, 0, 100) / 100f, ref g); if (level > 0) v.SetMute(false, ref g); });
    public static void MuteApp(string path, bool mute) => Each((p, v) => { if (!p.Equals(path, StringComparison.OrdinalIgnoreCase)) return; var g = Guid.Empty; v.SetMute(mute, ref g); });

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> names = new();
    public static string NameOf(string path)
    {
        if (path == "") return "Sons do Windows";
        if (names.TryGetValue(path, out var n)) return n;
        try { n = System.Diagnostics.FileVersionInfo.GetVersionInfo(path).FileDescription; } catch { }
        return names[path] = string.IsNullOrWhiteSpace(n) ? System.IO.Path.GetFileNameWithoutExtension(path) : n.Trim();
    }

    static void Each(Action<string, ISimpleAudioVolume> f)
    {
        IMMDeviceEnumerator en = null; IMMDevice d = null; object o = null; IAudioSessionEnumerator list = null;
        try
        {
            en = New();
            if (en.GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return;
            var iid = typeof(IAudioSessionManager2).GUID;
            if (d.Activate(ref iid, 23, IntPtr.Zero, out o) != 0 || ((IAudioSessionManager2)o).GetSessionEnumerator(out list) != 0) return;
            list.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (list.GetSession(i, out var s) != 0) continue;
                try
                {
                    var c = (IAudioSessionControl2)s;
                    if (c.GetState(out int st) != 0 || st == 2) continue; // 2 = sessão encerrada
                    string path = c.IsSystemSoundsSession() == 0 ? "" : c.GetProcessId(out int pid) >= 0 ? Native.ExeOfPid(pid) : null;
                    if (path != null) f(path, (ISimpleAudioVolume)s);
                }
                finally { Marshal.ReleaseComObject(s); }
            }
        }
        catch { }
        finally { foreach (var x in new[] { list, o, d, en }) if (x != null) Marshal.ReleaseComObject(x); }
    }

    static IMMDeviceEnumerator New() => (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));

    static T Use<T>(Func<IAudioEndpointVolume, T> f)
    {
        IMMDeviceEnumerator en = null; IMMDevice d = null; object o = null;
        try
        {
            en = New();
            if (en.GetDefaultAudioEndpoint(0, 1, out d) != 0 || d == null) return default;
            var iid = typeof(IAudioEndpointVolume).GUID;
            return d.Activate(ref iid, 23, IntPtr.Zero, out o) == 0 && o != null ? f((IAudioEndpointVolume)o) : default;
        }
        catch { return default; }
        finally { foreach (var x in new[] { o, d, en }) if (x != null) Marshal.ReleaseComObject(x); }
    }

    static List<Output> known = new(); static DateTime read;
    /// <summary>Saídas ligadas. A lista só é refeita quando a saída em uso muda ou a cada 10 s.</summary>
    public static List<Output> Outputs(bool fresh = false)
    {
        var list = new List<Output>(); IMMDeviceEnumerator en = null; IMMDevice def = null; IMMDeviceCollection col = null;
        try
        {
            en = New();
            string now = en.GetDefaultAudioEndpoint(0, 1, out def) == 0 && def.GetId(out var id0) == 0 ? id0 : null;
            if (!fresh && known.Count > 0 && DateTime.UtcNow - read < TimeSpan.FromSeconds(10) && known.FirstOrDefault(o => o.InUse)?.Id == now) return known;
            en.EnumAudioEndpoints(0, 1, out col);
            col.GetCount(out uint n);
            for (uint i = 0; i < n; i++)
            {
                col.Item(i, out var d); d.GetId(out var id); d.OpenPropertyStore(0, out var ps);
                var key = new Native.PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                string name = null;
                if (ps.GetValue(ref key, out var v) == 0) { if (v.vt == 31) name = Marshal.PtrToStringUni(v.p); Native.PropVariantClear(ref v); }
                list.Add(new Output(id, Regex.Replace(name ?? id, @"(?<=\()\d+\s*-\s*|\s+(?=\))", "").Trim(), id == now));
                Marshal.ReleaseComObject(ps); Marshal.ReleaseComObject(d);
            }
            known = list; read = DateTime.UtcNow;
        }
        catch { }
        // Sem soltar na hora, cada leitura deixava chaves do registro abertas até a faxina do .NET.
        finally { foreach (var x in new object[] { col, def, en }) if (x != null) Marshal.ReleaseComObject(x); }
        return list;
    }

    public static void Choose(string id)
    {
        try
        {
            var pc = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")));
            for (int r = 0; r < 3; r++) pc.SetDefaultEndpoint(id, r);
            Marshal.ReleaseComObject(pc);
        }
        catch { }
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice d); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IMMDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); [PreserveSig] int OpenPropertyStore(int a, out Native.IPropertyStore s); [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        [PreserveSig] int A(IntPtr n); [PreserveSig] int B(IntPtr n); [PreserveSig] int C(out uint c); [PreserveSig] int D(float db, ref Guid g);
        [PreserveSig] int SetMasterVolumeLevelScalar(float f, ref Guid g); [PreserveSig] int E(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float f);
        [PreserveSig] int F(uint c, float db, ref Guid g); [PreserveSig] int G(uint c, float f, ref Guid g); [PreserveSig] int H(uint c, out float db); [PreserveSig] int I(uint c, out float f);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2 { [PreserveSig] int A(IntPtr g, int f, out IntPtr c); [PreserveSig] int B(IntPtr g, int f, out IntPtr v); [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int s); [PreserveSig] int B(out IntPtr s); [PreserveSig] int C(IntPtr s, IntPtr g); [PreserveSig] int D(out IntPtr s); [PreserveSig] int E(IntPtr s, IntPtr g);
        [PreserveSig] int F(out Guid g); [PreserveSig] int G(IntPtr a, IntPtr b); [PreserveSig] int H(IntPtr n); [PreserveSig] int I(IntPtr n);
        [PreserveSig] int J(out IntPtr s); [PreserveSig] int K(out IntPtr s); [PreserveSig] int GetProcessId(out int pid); [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume { [PreserveSig] int SetMasterVolume(float f, ref Guid g); [PreserveSig] int GetMasterVolume(out float f); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
