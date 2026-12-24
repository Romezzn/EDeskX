using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
namespace EDeskX;

public static class SystemInfo
{
    [StructLayout(LayoutKind.Sequential)] struct POWER { public byte ac, flag, pct, saver; public int life, full; }
    [StructLayout(LayoutKind.Sequential)] struct MEM { public int len, load; public ulong tp, ap, tf, af, tv, av, ax; }
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out POWER p);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref MEM m);
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    static long pi, pt; static DateTime last; static int cpu;
    public static int Cpu()
    {
        if ((DateTime.Now - last).TotalMilliseconds < 900) return cpu;
        last = DateTime.Now;
        GetSystemTimes(out var i, out var k, out var u);
        long t = k + u, dt = t - pt, di = i - pi;
        if (pt != 0 && dt > 0) cpu = (int)Math.Clamp(100 - 100.0 * di / dt, 0, 100);
        pi = i; pt = t; return cpu;
    }
    public static int Ram() { var m = new MEM { len = Marshal.SizeOf<MEM>() }; GlobalMemoryStatusEx(ref m); return m.load; }
    public static (bool has, int pct, bool ac) Battery()
    {
        GetSystemPowerStatus(out var p);
        return ((p.flag & 128) == 0 && p.pct <= 100, p.pct, p.ac == 1);
    }

    static (bool ok, bool wifi, string name) net = (false, false, "…");
    static bool hooked;
    public static (bool ok, bool wifi, string name) Net()
    {
        if (!hooked)
        {
            hooked = true;
            NetworkChange.NetworkAddressChanged += (_, _) => ReadNet();
            Task.Run(ReadNet);
        }
        return net;
    }
    static void ReadNet()
    {
        try
        {
            var n = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(x => x.OperationalStatus == OperationalStatus.Up
                && x.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && x.GetIPProperties().GatewayAddresses.Count > 0);
            net = n == null ? (false, false, "Sin red") : (true, n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211, n.Name);
        }
        catch { net = (false, false, "Sin red"); }
    }

    // ---- Volumen (Core Audio) ----
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DevEnum { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevEnum { int a(); [PreserveSig] int GetDefault(int flow, int role, out IDev d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDev { [PreserveSig] int Activate(ref Guid id, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVol
    {
        int a(); int b(); int c(); int d();
        [PreserveSig] int SetScalar(float v, IntPtr ctx);
        int e();
        [PreserveSig] int GetScalar(out float v);
        int f(); int g(); int h(); int i();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    static IVol Vol()
    {
        try
        {
            if (((IDevEnum)new DevEnum()).GetDefault(0, 1, out var d) != 0) return null;
            var id = typeof(IVol).GUID; d.Activate(ref id, 23, 0, out var o); return o as IVol;
        }
        catch { return null; }
    }
    public static (int pct, bool mute) Volume()
    {
        var v = Vol(); if (v == null) return (0, true);
        v.GetScalar(out var f); v.GetMute(out var m); return ((int)Math.Round(f * 100), m);
    }
    public static void AddVolume(int d) { var v = Vol(); if (v == null) return; v.GetScalar(out var f); v.SetScalar(Math.Clamp(f + d / 100f, 0, 1), 0); }
    public static void ToggleMute() { var v = Vol(); if (v == null) return; v.GetMute(out var m); v.SetMute(!m, 0); }
}
