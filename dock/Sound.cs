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

    public static List<Output> Outputs()
    {
        var list = new List<Output>();
        try
        {
            var en = New();
            string now = en.GetDefaultAudioEndpoint(0, 1, out var def) == 0 && def.GetId(out var id0) == 0 ? id0 : null;
            en.EnumAudioEndpoints(0, 1, out var col);
            col.GetCount(out uint n);
            for (uint i = 0; i < n; i++)
            {
                col.Item(i, out var d); d.GetId(out var id); d.OpenPropertyStore(0, out var ps);
                var key = new Native.PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 };
                string name = null;
                if (ps.GetValue(ref key, out var v) == 0) { if (v.vt == 31) name = Marshal.PtrToStringUni(v.p); Native.PropVariantClear(ref v); }
                list.Add(new Output(id, Regex.Replace(name ?? id, @"(?<=\()\d+\s*-\s*|\s+(?=\))", "").Trim(), id == now));
            }
        }
        catch { }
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
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
