using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
namespace EDeskX;

public class TrayItem
{
    public IntPtr Hwnd; public uint Uid, Callback, Version, Pid; public Guid Guid; public bool Hidden, ShowTip;
    /// <summary>Se conoce por un cambio de dibujo, pero su alta no llegó aquí: falta saber a dónde mandarle los clics.</summary>
    public bool Blind; public int Asked; public long Next;
    public BitmapSource Icon; public string Tip = "", Exe = ""; public RECT Rect;
    public string ExeName => Path.GetFileName(Exe).ToLowerInvariant();
}

/// <summary>
/// Iconos de la bandeja. Las apps mandan sus avisos a la primera ventana "Shell_TrayWnd" que encuentran; aquí se crea una delante
/// de la de Explorer, se toma nota y se reenvía TODO a Explorer. Por eso, al cerrarla, Windows sigue teniendo su bandeja completa.
/// </summary>
public static class Tray
{
    [StructLayout(LayoutKind.Sequential)] struct COPYDATA { public IntPtr id; public int size; public IntPtr data; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEX { public int cb, style; public IntPtr proc; public int a, b; public IntPtr inst, icon, cursor, brush; public string menu, name; public IntPtr sm; }
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SendNotifyMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, uint m, uint a, IntPtr s);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr h, string n);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetProp(IntPtr h, string n, IntPtr v);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr RemoveProp(IntPtr h, string n);
    [DllImport("user32")] static extern bool AllowSetForegroundWindow(uint pid);
    [DllImport("user32")] static extern IntPtr CopyIcon(IntPtr h);
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
    [DllImport("shlwapi")] static extern IntPtr SHAllocShared(IntPtr data, int size, uint pid);
    [DllImport("shlwapi")] static extern IntPtr SHLockShared(IntPtr h, uint pid);
    [DllImport("shlwapi")] static extern bool SHUnlockShared(IntPtr p);
    [DllImport("shlwapi")] static extern bool SHFreeShared(IntPtr h, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

    // Volumen, red, batería y centro de actividades de Windows: ya hay widgets propios para eso.
    static readonly HashSet<Guid> system = [.. Enumerable.Range(0x73, 4).Select(i => new Guid($"7820ae{i:x2}-23e3-4229-82c1-e41cb67d5b9c"))];
    static readonly List<TrayItem> items = []; static readonly object gate = new();
    static WndProc proc; static IntPtr host, explorer; static Dispatcher loop; static Dispatcher ui; static int queued;
    public static event Action Changed;
    public static bool Running => host != 0;
    public static List<TrayItem> Items() { lock (gate) return [.. items.Where(i => !i.Hidden && i.Icon != null && !system.Contains(i.Guid))]; }

    public static bool Start()
    {
        if (loop != null) return host != 0;
        ui = Dispatcher.CurrentDispatcher; var ready = new ManualResetEventSlim();
        var t = new Thread(() =>
        {
            loop = Dispatcher.CurrentDispatcher;
            try { Create(); } catch (Exception e) { Log.Write("Bandeja: " + e); }
            ready.Set(); if (host == 0) return;
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => Keep(), loop);
            Dispatcher.Run(); timer.Stop();
            RemoveProp(host, "TaskbandHWND"); var h = host; host = 0; DestroyWindow(h);
        }) { IsBackground = true, Name = "bandeja" };
        t.SetApartmentState(ApartmentState.STA); t.Start(); ready.Wait(3000);
        if (host == 0) { loop = null; return false; }
        // Pide a todas las apps que vuelvan a registrar su icono.
        rounds = 0; lost = false; round = Environment.TickCount64 + 1500; Announce(); return true;
    }
    /// <summary>
    /// Es el mismo aviso que da Windows al reiniciarse Explorer. A los programas de fondos animados no se les envía: viven dentro del escritorio y,
    /// al recibirlo, lo rehacen todo; Wallpaper Engine llegó a cerrarse por un fallo suyo al coincidir con un cambio de fondo.
    /// </summary>
    static int rounds = 99; static long round; static bool lost; static HashSet<string> first;
    static void Announce(ICollection<uint> only = null)
    {
        uint m = Native.RegisterWindowMessage("TaskbarCreated"); var skip = Wallpapers();
        Native.EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out var pid); if (!skip.Contains(pid) && only?.Contains(pid) != false) SendNotifyMessage(h, m, 0, 0); return true; }, 0);
    }
    /// <summary>Procesos que dibujan el fondo: los que tienen una ventana dentro de la del escritorio, y Wallpaper Engine aunque aún no haya puesto ninguno.</summary>
    internal static HashSet<uint> Wallpapers()
    {
        var found = new HashSet<uint>(); var desk = Native.FindWindow("Progman", null); Native.GetWindowThreadProcessId(desk, out var shell);
        void Look(IntPtr parent) { for (IntPtr c = 0; (c = Native.FindWindowEx(parent, c, null, null)) != 0;) { Native.GetWindowThreadProcessId(c, out var p); if (p != shell && p != 0) found.Add(p); else Look(c); } }
        if (desk != 0) Look(desk);
        Native.EnumWindows((h, _) => { var c = Native.Class(h); if (c == "WorkerW") { Native.GetWindowThreadProcessId(h, out var p); if (p == shell) Look(h); } else if (c.StartsWith("WPE")) { Native.GetWindowThreadProcessId(h, out var p); found.Add(p); } return true; }, 0);
        return found;
    }
    public static void Stop()
    {
        var l = loop; loop = null; if (l == null) return;
        l.BeginInvokeShutdown(DispatcherPriority.Send); if (!l.Thread.Join(2500)) Log.Write("Bandeja: el hilo no terminó a tiempo");
        lock (gate) items.Clear(); rounds = 99;
    }
    static void Create()
    {
        explorer = Native.ExplorerTray(); var inst = GetModuleHandle(null);
        if (proc == null)
        {
            proc = Proc;
            foreach (var n in new[] { "Shell_TrayWnd", "TrayNotifyWnd" })
            {
                var c = new WNDCLASSEX { cb = Marshal.SizeOf<WNDCLASSEX>(), proc = Marshal.GetFunctionPointerForDelegate(proc), inst = inst, name = n };
                if (RegisterClassEx(ref c) == 0) Log.Write($"Bandeja: clase {n}, error {Marshal.GetLastWin32Error()}");
            }
        }
        Native.GetWindowRect(explorer, out var r);
        // Nunca se hace visible: basta con estar la primera en el orden Z para que las apps la encuentren.
        host = CreateWindowEx(0x08000088, "Shell_TrayWnd", "", unchecked((int)0x86000000), r.L, r.T, Math.Max(1, r.W), Math.Max(1, r.H), 0, 0, inst, 0);
        if (host == 0) { Log.Write("Bandeja: no se pudo crear, error " + Marshal.GetLastWin32Error()); return; }
        CreateWindowEx(0, "TrayNotifyWnd", null, 0x44000000, 0, 0, Math.Max(1, r.W), Math.Max(1, r.H), host, 0, inst, 0);
        ChangeWindowMessageFilterEx(host, 0x4A, 1, 0);
        Keep();
    }
    static void Keep()
    {
        if (!IsWindow(explorer)) explorer = Native.ExplorerTray();
        var band = GetProp(explorer, "TaskbandHWND"); if (band != 0) SetProp(host, "TaskbandHWND", band);   // progreso e insignias siguen llegando a Windows
        if (Native.FindWindow("Shell_TrayWnd", null) != host) { lost = true; Native.SetWindowPos(host, -1, 0, 0, 0, 0, 0x13); }
        bool gone; lock (gate) gone = items.RemoveAll(i => !IsWindow(i.Hwnd)) > 0;
        if (gone) Raise();
        // Mientras se coloca todo, la barra de Explorer pasa delante unos instantes y algunas altas acaban solo en ella. Se repite el aviso a quien no tenga
        // ningún icono aquí: una vez siempre, y otras tres si la barra se ha vuelto a adelantar.
        if (rounds < 4 && Environment.TickCount64 >= round)
        {
            HashSet<string> Names() { lock (gate) return [.. items.Select(i => i.ExeName)]; }
            if (rounds == 0) first = Names(); if (rounds == 2) { var all = Names(); Log.Write($"Bandeja: {all.Count} programas con icono" + (all.Except(first).ToList() is { Count: > 0 } m ? "; a la segunda: " + string.Join(", ", m) : "")); }
            if (rounds == 0 || lost) { var miss = new HashSet<uint>(); Native.EnumWindows((h, _) => { Native.GetWindowThreadProcessId(h, out var pid); miss.Add(pid); return true; }, 0); lock (gate) foreach (var i in items) miss.Remove(i.Pid); miss.Remove((uint)Environment.ProcessId); lost = false; Announce(miss); }
            round = Environment.TickCount64 + 2500 * (1 << rounds++);
        }
        // De otros solo se oye un cambio de dibujo: también se les pide que repitan el alta.
        List<uint> again = []; long now = Environment.TickCount64;
        lock (gate) foreach (var i in items) if (i.Blind && i.Callback == 0 && i.Asked < 5 && now >= i.Next) { i.Asked++; i.Next = now + 1500 * (1 << i.Asked); again.Add(i.Pid); }
        if (again.Count > 0) Announce(again);
    }
    static void Raise()
    {
        if (Interlocked.Exchange(ref queued, 1) == 1) return;
        ui.BeginInvoke(DispatcherPriority.Background, () => { queued = 0; Changed?.Invoke(); });
    }

    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        try
        {
            if (h == host && host != 0)
            {
                if (m == 0x4A)
                {
                    var c = Marshal.PtrToStructure<COPYDATA>(l);
                    if (c.id == 3 && Rect(c) is { } pos) return pos;
                    var r = c.id == 0 ? AppBar(c, w) : Forward(m, w, l);
                    return c.id == 1 && Notify(c) ? 1 : r;
                }
                if (m == 0x111 || (m >= 0x400 && m < 0xC000)) return Forward(m, w, l);
            }
        }
        catch (Exception e) { Log.Write("Bandeja: " + e.Message); }
        return DefWindowProc(h, m, w, l);
    }
    static IntPtr Forward(uint m, IntPtr w, IntPtr l)
    {
        if (!IsWindow(explorer)) explorer = Native.ExplorerTray();
        if (explorer == 0) return 0;
        SendMessageTimeout(explorer, m, w, l, 2, 3000, out var r); return r;
    }

    /// <summary>
    /// Mensajes de SHAppBarMessage. La memoria compartida que llevan (manejador en 48, proceso en 56) está preparada para el dueño
    /// de la barra encontrada, que somos nosotros: hay que compartirla de nuevo con Explorer y devolver lo que responda.
    /// </summary>
    static IntPtr AppBar(COPYDATA c, IntPtr w)
    {
        const int Data = 40; IntPtr mine = 0, shared = 0, view = 0; uint me = (uint)Environment.ProcessId;
        var msg = Marshal.AllocHGlobal(c.size); var cd = Marshal.AllocHGlobal(Marshal.SizeOf<COPYDATA>());
        Native.GetWindowThreadProcessId(explorer, out var pid);
        try
        {
            var raw = new byte[c.size]; Marshal.Copy(c.data, raw, 0, c.size);
            if (c.size >= 60 && BitConverter.ToInt64(raw, 48) is var h && h != 0 && BitConverter.ToUInt32(raw, 56) == me && (mine = SHLockShared((IntPtr)h, me)) != 0)
            {
                shared = SHAllocShared(mine, Data, pid); if (shared == 0) return 0;
                BitConverter.GetBytes(shared.ToInt64()).CopyTo(raw, 48); BitConverter.GetBytes(pid).CopyTo(raw, 56);
            }
            Marshal.Copy(raw, 0, msg, raw.Length); Marshal.StructureToPtr(new COPYDATA { id = c.id, size = c.size, data = msg }, cd, false);
            var r = Forward(0x4A, w, cd);
            if (shared != 0 && (view = SHLockShared(shared, pid)) != 0) { var back = new byte[Data]; Marshal.Copy(view, back, 0, Data); Marshal.Copy(back, 0, mine, Data); }
            return r;
        }
        finally { if (view != 0) SHUnlockShared(view); if (shared != 0) SHFreeShared(shared, pid); if (mine != 0) SHUnlockShared(mine); Marshal.FreeHGlobal(msg); Marshal.FreeHGlobal(cd); }
    }

    /// <summary>NOTIFYICONDATA llega siempre con el formato de 32 bits, precedido de firma y mensaje.</summary>
    static bool Notify(COPYDATA c)
    {
        int size = c.size; var p = c.data; if (size < 8 + 24) return false;
        uint U(int o) => 8 + o + 4 <= size ? (uint)Marshal.ReadInt32(p, 8 + o) : 0;
        string S(int o, int n) { if (8 + o + n * 2 > size) return ""; var s = Marshal.PtrToStringUni(p + 8 + o, n); int z = s.IndexOf('\0'); return z < 0 ? s : s[..z]; }
        uint msg = (uint)Marshal.ReadInt32(p, 4), uid = U(8), flags = U(12); IntPtr hwnd = (int)U(4);
        Guid g = default; if ((flags & 0x20) != 0 && 8 + 936 + 16 <= size) { var b = new byte[16]; Marshal.Copy(p + 8 + 936, b, 0, 16); g = new Guid(b); }
        lock (gate)
        {
            var i = items.FirstOrDefault(x => g != default ? x.Guid == g : x.Hwnd == hwnd && x.Uid == uid);
            if (msg == 2) { if (i != null) { items.Remove(i); Raise(); } return false; }
            if (msg == 4) { if (i == null) return false; i.Version = U(800); return true; }
            if (msg > 1) return false;
            bool isNew = i == null;
            if (isNew)
            {
                if (!IsWindow(hwnd)) return false;
                Native.GetWindowThreadProcessId(hwnd, out var pid); i = new TrayItem { Hwnd = hwnd, Uid = uid, Guid = g, Pid = pid, Exe = Tracker.ExeOf(pid), Blind = msg == 1 && (flags & 1) == 0, Next = Environment.TickCount64 + 1500 };
            }
            i.Hwnd = hwnd; i.Uid = uid;
            if ((flags & 1) != 0) i.Callback = U(16);
            if ((flags & 2) != 0) i.Icon = Copy((int)U(20)) ?? i.Icon;
            if ((flags & 4) != 0) i.Tip = S(24, 128);
            if ((flags & 8) != 0) { uint mask = U(284), st = U(280); if ((mask & 1) != 0) i.Hidden = (st & 1) != 0; }
            i.ShowTip = (flags & 0x80) != 0 || i.ShowTip;
            if (isNew) items.Add(i);
            Raise(); return true;
        }
    }
    static BitmapSource Copy(IntPtr icon)
    {
        if (icon == 0) return null; var c = CopyIcon(icon); if (c == 0) return null;
        try { var b = Imaging.CreateBitmapSourceFromHIcon(c, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); b.Freeze(); return b; }
        catch { return null; }
        finally { DestroyIcon(c); }
    }
    /// <summary>Shell_NotifyIconGetRect: dónde está el icono, para que la app coloque su ventanita al lado.</summary>
    static IntPtr? Rect(COPYDATA c)
    {
        if (c.size < 24) return null; var p = c.data; int what = Marshal.ReadInt32(p, 4); IntPtr hwnd = Marshal.ReadInt32(p, 16); uint uid = (uint)Marshal.ReadInt32(p, 20);
        Guid g = default; if (c.size >= 40) { var b = new byte[16]; Marshal.Copy(p + 24, b, 0, 16); g = new Guid(b); }
        TrayItem i; lock (gate) i = items.FirstOrDefault(x => g != default ? x.Guid == g : x.Hwnd == hwnd && x.Uid == uid);
        if (i == null || i.Rect.W == 0) return null;
        return what == 1 ? Pack(i.Rect.L, i.Rect.T) : what == 2 ? Pack(i.Rect.W, i.Rect.H) : null;
    }
    static IntPtr Pack(int lo, int hi) => (int)((uint)(ushort)lo | (uint)(ushort)hi << 16);

    /// <summary>Devuelve a la app el gesto del ratón tal como lo haría la bandeja de Windows.</summary>
    public static void Send(TrayItem i, uint m)
    {
        if (i.Callback == 0 || !IsWindow(i.Hwnd)) return;
        if (m != 0x200) AllowSetForegroundWindow(i.Pid);
        Native.GetCursorPos(out var c);
        void Post(uint x) { if (i.Version >= 4) SendNotifyMessage(i.Hwnd, i.Callback, Pack(c.X, c.Y), Pack((int)x, (int)i.Uid)); else SendNotifyMessage(i.Hwnd, i.Callback, (IntPtr)i.Uid, (IntPtr)x); }
        Post(m);
        if (i.Version >= 3) { if (m == 0x202) Post(0x400); else if (m == 0x205) Post(0x7B); }
    }

    static HashSet<string> promoted;
    /// <summary>Apps que en Windows tienes marcadas para verse siempre junto al reloj.</summary>
    public static bool ShownInWindows(string exeName)
    {
        if (promoted == null)
        {
            promoted = [];
            try
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
                foreach (var n in k?.GetSubKeyNames() ?? []) { using var s = k.OpenSubKey(n); if (s?.GetValue("IsPromoted") is 1 && s.GetValue("ExecutablePath") is string e) promoted.Add(Path.GetFileName(e).ToLowerInvariant()); }
            }
            catch (Exception e) { Log.Write("Bandeja: " + e.Message); }
        }
        return promoted.Contains(exeName);
    }
}
