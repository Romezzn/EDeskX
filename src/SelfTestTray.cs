using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace EDeskX;

/// <summary>Parte "Bandeja" de la autoprueba: registra un icono de verdad y sigue todo su recorrido.</summary>
public static class SelfTestTray
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NID
    {
        public int cb; public IntPtr hwnd; public uint id, flags, cbmsg; public IntPtr icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string tip; public uint state, mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string info; public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string title; public uint iflags; public Guid guid; public IntPtr balloon;
    }
    [StructLayout(LayoutKind.Sequential)] struct NII { public int cb; public IntPtr hwnd; public uint id; public Guid guid; }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIcon(uint m, ref NID d);
    [DllImport("shell32")] static extern int Shell_NotifyIconGetRect(ref NII i, out RECT r);
    [DllImport("user32")] static extern IntPtr LoadIcon(IntPtr h, IntPtr n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string n);

    public static async Task Run(Window w, string dir, Action<bool, string> check, Action<FrameworkElement, string> save)
    {
        var real = Native.ExplorerTray(); var got = new List<(long w, long l)>();
        using var src = new HwndSource(new HwndSourceParameters("EDeskX prueba") { WindowStyle = 0, Width = 1, Height = 1 });
        src.AddHook((IntPtr h, int m, IntPtr a, IntPtr b, ref bool done) => { if (m == 0x8001) got.Add((a, b)); return 0; });
        var n = new NID { cb = Marshal.SizeOf<NID>(), hwnd = src.Handle, id = 77, flags = 7, cbmsg = 0x8001, icon = LoadIcon(0, 32516), tip = "Prueba EDeskX" };
        TrayItem Mine() => Tray.Items().FirstOrDefault(i => i.Hwnd == src.Handle);
        // Un programa que ya tenía su icono y cuya nueva alta se pierde al arrancar (como le pasaba a Discord): solo se le oyen los cambios de dibujo.
        using var late = new HwndSource(new HwndSourceParameters("EDeskX prueba tardía") { WindowStyle = 0, Width = 1, Height = 1 }); int calls = 0, clicks = 0; var born = (int)Native.RegisterWindowMessage("TaskbarCreated");
        var ln = new NID { cb = Marshal.SizeOf<NID>(), hwnd = late.Handle, id = 78, flags = 7, cbmsg = 0x8002, icon = LoadIcon(0, 32516), tip = "Tardía" }; Shell_NotifyIcon(0, ref ln);
        late.AddHook((IntPtr h, int m, IntPtr a, IntPtr b, ref bool done) => { if (m == 0x8002) clicks++; if (m == born && ++calls > 1) { ln.flags = 7; Shell_NotifyIcon(2, ref ln); Shell_NotifyIcon(0, ref ln); } return 0; });
        TrayItem Late() => Tray.Items().FirstOrDefault(i => i.Hwnd == late.Handle);
        try
        {
            check(Tray.Start(), "arranca el receptor"); await Task.Delay(300); ln.flags = 2; Shell_NotifyIcon(1, ref ln); check(Late() is { Callback: 0, Blind: true } && calls == 1, $"un icono del que se perdió el alta ({calls})"); check(Native.FindWindow("Shell_TrayWnd", null) != real, "las apps encuentran primero el receptor"); check(Native.ExplorerTray() == real, "se distingue la barra de Explorer");
            await Task.Delay(2500); var apps = Tray.Items(); check(apps.Count > 0, $"las apps abiertas se han vuelto a registrar: {apps.Count} ({string.Join(", ", apps.Select(i => i.ExeName).Distinct())})");
            check(Late() is { Callback: 0x8002, Blind: false } && calls == 2, $"se le vuelve a pedir y queda completo ({calls} avisos)"); Tray.Send(Late(), 0x205); await Task.Delay(100); check(clicks == 1, "y recibe los clics"); check(Shell_NotifyIcon(0, ref n), "alta aceptada"); await Task.Delay(100); var it = Mine(); check(it is { Tip: "Prueba EDeskX", Icon: not null } && it.ExeName == "edeskx.exe", "el icono llega con dibujo, texto y programa"); if (it == null) return;
            n.tip = "Cambiado"; check(Shell_NotifyIcon(1, ref n) && Mine()?.Tip == "Cambiado", "cambio de texto");
            Tray.Send(it, 0x202); await Task.Delay(100); check(got.Contains((77, 0x202)), "clic izquierdo (formato clásico)");
            n.version = 4; check(Shell_NotifyIcon(4, ref n) && it.Version == 4, "versión 4 aceptada"); got.Clear(); Tray.Send(it, 0x205); await Task.Delay(100);
            check(got.Select(g => g.l).SequenceEqual([77 << 16 | 0x205, 77 << 16 | 0x7B]), "clic derecho y menú (formato moderno)");
            it.Rect = new RECT { L = 100, T = 5, R = 124, B = 29 }; var id = new NII { cb = Marshal.SizeOf<NII>(), hwnd = src.Handle, id = 77 };
            check(Shell_NotifyIconGetRect(ref id, out var r) == 0 && r.L == 100 && r.B == 29, $"posición del icono ({r.L},{r.T},{r.R},{r.B})");
            var d = new Native.APPBARDATA { cb = Marshal.SizeOf<Native.APPBARDATA>() }; Native.SHAppBarMessage(5, ref d); check(d.rc.W > 0, $"las consultas de barra llegan a Explorer ({d.rc.W}×{d.rc.H})");
            check(GetProp(Native.FindWindow("Shell_TrayWnd", null), "TaskbandHWND") == GetProp(real, "TaskbandHWND"), "progreso en la barra enlazado con Explorer");
            var p = new PanelConfig { Thickness = 34, Length = LengthMode.Ajustada, Background = "#FF202028", Center = [new WidgetConfig { Type = "tray", IconSize = 16, TrayAll = true }] };
            var v = new PanelView(p, true); w.Content = v; await Task.Delay(250); save(v, "bandeja.png");
            p.Center[0].TrayAll = false; var t = new TrayView(p, p.Center[0], false); var hid = t.Hidden; hid.Measure(new Size(400, 400)); hid.Arrange(new Rect(hid.DesiredSize)); save(hid, "grupo.png");
            var wins = Tray.Items().Count(i => TrayView.Shown(new WidgetConfig(), i)); check(true, $"a la vista como en Windows: {wins}, tras la flecha: {Tray.Items().Count - wins}");
            Tray.Stop(); check(Native.FindWindow("Shell_TrayWnd", null) == real, "al parar, vuelve a mandar Explorer");
            n.tip = "Sigue en Windows"; check(Shell_NotifyIcon(1, ref n), "Explorer conservó el icono"); check(Tray.Start(), "se puede volver a arrancar"); await Task.Delay(300);
            check(Shell_NotifyIcon(2, ref n) && Mine() == null, "baja del icono");
        }
        finally { Shell_NotifyIcon(2, ref n); Shell_NotifyIcon(2, ref ln); Tray.Stop(); }
    }
}
