using System.Runtime.InteropServices;
using System.Text;
namespace EDeskX;

[StructLayout(LayoutKind.Sequential)]
public struct RECT
{
    public int L, T, R, B;
    public readonly int W => R - L; public readonly int H => B - T;
    public readonly bool Hits(RECT o) => L < o.R && o.L < R && T < o.B && o.T < B;
}
[StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

public record Monitor(IntPtr Handle, string Name, RECT Bounds, bool Primary, double Scale);

public static class Native
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX { public int cb; public RECT mon, work; public int flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name; }
    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA { public int cb; public IntPtr hWnd; public uint msg; public uint edge; public RECT rc; public IntPtr lParam; }
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS { public IntPtr hwnd, after; public int x, y, cx, cy, flags; }
    [StructLayout(LayoutKind.Sequential)] struct ACCENT { public int state, flags; public uint color; public int anim; }
    [StructLayout(LayoutKind.Sequential)] struct WCAD { public int attr; public IntPtr data; public int size; }

    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    delegate bool MonProc(IntPtr h, IntPtr dc, IntPtr rc, IntPtr l);

    [DllImport("user32")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonProc p, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr h, ref MONITORINFOEX i);
    [DllImport("shcore")] static extern int GetDpiForMonitor(IntPtr h, int t, out uint x, out uint y);
    [DllImport("user32")] public static extern IntPtr MonitorFromWindow(IntPtr h, int f);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int c);
    /// <summary>
    /// Esconder o recuperar la ventana de otro programa. En las de un programa abierto como administrador, Windows rechaza ShowWindow y WM_CLOSE de quien
    /// no lo es, pero sí admite las órdenes del menú de la ventana. Una que su programa ha ocultado (cerrada a la bandeja) no se toca: mostrarla aquí
    /// dejaría en el dock una ventana que para él ya no existe.
    /// </summary>
    public static void Minimize(IntPtr h) { if (IsWindowVisible(h) && !ShowWindowAsync(h, 6) && !IsIconic(h)) PostMessage(h, 0x112, 0xF020, 0); }
    public static void Restore(IntPtr h) { if (IsWindowVisible(h) && !ShowWindowAsync(h, 9) && IsIconic(h)) PostMessage(h, 0x112, 0xF120, 0); }
    public static void Close(IntPtr h) { if (!PostMessage(h, 0x10, 0, 0)) PostMessage(h, 0x112, 0xF060, 0); }
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, int c);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetLong(IntPtr h, int i);
    [DllImport("user32", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetLong(IntPtr h, int i, IntPtr v);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32", EntryPoint = "GetCursorPos")] static extern bool RealCursor(out POINT p);
    public static POINT? CursorOverride;   // solo lo usa la autoprueba
    public static bool GetCursorPos(out POINT p) { if (CursorOverride is { } o) { p = o; return true; } return RealCursor(out p); }
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32")] public static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessage(string s);
    [DllImport("user32")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32")] static extern void keybd_event(byte vk, byte scan, uint f, UIntPtr e);
    [DllImport("user32")] public static extern bool LockWorkStation();
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProc p, uint pid, uint tid, uint f);
    [DllImport("user32")] public static extern int SetWindowRgn(IntPtr h, IntPtr r, bool redraw);
    [DllImport("gdi32")] public static extern IntPtr CreateRoundRectRgn(int a, int b, int c, int d, int w, int h);
    [DllImport("user32")] static extern int SetWindowCompositionAttribute(IntPtr h, ref WCAD d);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int s);
    [DllImport("shell32")] public static extern IntPtr SHAppBarMessage(uint m, ref APPBARDATA d);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(int a, int n, StringBuilder s, int f);

    /// <summary>La barra auténtica de Explorer, sin confundirla con la ventana receptora de EDeskX.</summary>
    public static IntPtr ExplorerTray()
    {
        GetWindowThreadProcessId(FindWindow("Progman", null), out var shell); if (shell == 0) return 0;
        for (IntPtr h = 0; (h = FindWindowEx(0, h, "Shell_TrayWnd", null)) != 0;) { GetWindowThreadProcessId(h, out var p); if (p == shell) return h; }
        return 0;
    }
    public static List<Monitor> Monitors()
    {
        var l = new List<Monitor>();
        EnumDisplayMonitors(0, 0, (h, _, _, _) =>
        {
            var i = new MONITORINFOEX { cb = Marshal.SizeOf<MONITORINFOEX>() };
            GetMonitorInfo(h, ref i);
            GetDpiForMonitor(h, 0, out var x, out _);
            l.Add(new Monitor(h, i.name, i.mon, (i.flags & 1) != 0, x == 0 ? 1 : x / 96.0));
            return true;
        }, 0);
        return l;
    }
    public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, 512); return s.ToString(); }
    public static string Class(IntPtr h) { var s = new StringBuilder(256); GetClassName(h, s, 256); return s.ToString(); }
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT v, int s);
    [StructLayout(LayoutKind.Sequential)] struct GUITHREAD { public int cb, flags; public IntPtr active, focus, capture, menu, move, caret; public RECT rc; }
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GUITHREAD g);
    /// <summary>Se está arrastrando o estirando una ventana con el ratón.</summary>
    public static Func<bool> Dragging = () => { var g = new GUITHREAD { cb = Marshal.SizeOf<GUITHREAD>() }; return GetGUIThreadInfo(0, ref g) && (g.flags & 2) != 0; };
    /// <summary>Lo que se ve de la ventana, sin los bordes invisibles que Windows le añade para poder estirarla.</summary>
    public static bool Seen(IntPtr h, out RECT r) => DwmGetWindowAttribute(h, 9, out r, Marshal.SizeOf<RECT>()) == 0 || GetWindowRect(h, out r);
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out int v, 4) == 0 && v != 0;
    public static string Wallpaper() { var s = new StringBuilder(520); SystemParametersInfo(0x73, 520, s, 0); return s.ToString(); }

    public static void Keys(params byte[] vks)
    {
        foreach (var k in vks) keybd_event(k, 0, 0, 0);
        foreach (var k in vks.Reverse()) keybd_event(k, 0, 2, 0);
    }
    public static void Blur(IntPtr h)
    {
        var a = new ACCENT { state = 3 };
        int n = Marshal.SizeOf<ACCENT>(); var p = Marshal.AllocHGlobal(n);
        try { Marshal.StructureToPtr(a, p, false); var d = new WCAD { attr = 19, data = p, size = n }; SetWindowCompositionAttribute(h, ref d); }
        finally { Marshal.FreeHGlobal(p); }
    }
    public static void AddExStyle(IntPtr h, long f) => SetLong(h, -20, (IntPtr)(GetLong(h, -20).ToInt64() | f));
}
