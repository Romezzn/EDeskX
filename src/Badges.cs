using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using static EDeskX.Glass;
namespace EDeskX;

public record Notice(uint Id, string Aumid, string Text, string App = "");

/// <summary>
/// Avisos de las aplicaciones para los iconos del dock. Tres fuentes: la petición de atención de una ventana (lo que hace parpadear su icono en la barra
/// de Windows), el número que algunas ponen en su título, y las notificaciones de Windows si hay permiso. No se guarda nada en disco.
/// </summary>
public static class Badges
{
    static readonly Dictionary<IntPtr, Win> calls = []; static List<Notice> notices = []; static readonly HashSet<uint> seen = [];
    static uint shellMsg; static DispatcherTimer timer; static bool reading; static Dictionary<string, string> exes = new(StringComparer.OrdinalIgnoreCase);
    public static event Action Changed;
    /// <summary>Algún dock quiere contar las notificaciones, o enseñar su texto.</summary>
    public static bool Wanted, Texts; internal static bool Frozen;   // Frozen: solo en la autoprueba

    /// <summary>h: una ventana nuestra que reciba los avisos del escritorio.</summary>
    public static void Start(IntPtr h)
    {
        if (timer != null) return; shellMsg = Native.RegisterWindowMessage("SHELLHOOK"); if (!RegisterShellHookWindow(h)) Log.Write("Avisos: Windows no deja escuchar las peticiones de atención");
        Tracker.Changed += Tidy; timer = new DispatcherTimer(TimeSpan.FromSeconds(2), DispatcherPriority.Background, (_, _) => Read(), Dispatcher.CurrentDispatcher);
        Catalog.Load().ContinueWith(t => { if (t.IsCompletedSuccessfully) exes = t.Result.Where(p => p.Exe != "").GroupBy(p => p.Aumid, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => Path.GetFileName(g.First().Exe), StringComparer.OrdinalIgnoreCase); });
    }
    /// <summary>Mensaje recibido por la ventana de Start. 0x8006 = una ventana parpadea para pedir atención.</summary>
    public static void Hook(int msg, IntPtr w, IntPtr l) { if (shellMsg != 0 && (uint)msg == shellMsg && (w.ToInt64() & 0xFFFF) == 0x8006) Call(l); }
    static void Call(IntPtr h)
    {
        if (h == 0 || calls.ContainsKey(h) || h == Native.GetForegroundWindow()) return;
        var w = Tracker.Windows.FirstOrDefault(x => x.H == h) ?? Tracker.Describe(h); if (w.Key == "" || Current is { } a && a.Key == w.Key) return;
        calls[h] = w; Changed?.Invoke();
    }
    static Win Current => Tracker.Windows.FirstOrDefault(w => w.H == Tracker.Active);

    /// <summary>Lo que ya se ha visto deja de avisar: al usar una aplicación se da por atendida.</summary>
    internal static void Tidy()
    {
        bool any = false; var a = Current;
        foreach (var (h, w) in calls.ToList()) if (a != null && w.Key == a.Key || !IsWindow(h)) any |= calls.Remove(h);
        if (a != null) foreach (var n in notices) if (Same(n, null, [a])) any |= seen.Add(n.Id);
        if (any) Changed?.Invoke();
    }
    static async void Read()
    {
        if (Frozen) return; if (!Wanted) { if (notices.Count > 0) Set([]); return; } if (reading) return; reading = true;
        try { bool texts = Texts; var l = await Task.Run(() => Toasts.Status() == Access.Allowed ? Toasts.List(texts) : null); if (l != null) { if (!based) { based = true; Old(l); } Set(l); } else if (notices.Count > 0 && await Task.Run(Toasts.Status) != Access.Allowed) Set([]); }
        catch (Exception e) { if (!told) { told = true; Log.Write("Notificaciones: " + e.Message); } }
        finally { reading = false; }
    }
    static bool told, based;
    /// <summary>Lo que ya estaba al arrancar no cuenta: como no se apunta en ningún sitio qué se ha visto, si no, saldría otra vez en cada inicio.</summary>
    internal static void Old(List<Notice> l) { foreach (var n in l) seen.Add(n.Id); }
    public static void Set(List<Notice> l)
    {
        bool same = l.SequenceEqual(notices); notices = l; seen.IntersectWith(l.Select(n => n.Id)); if (same) return; Tidy(); Changed?.Invoke();
    }

    /// <summary>¿Es de este icono la aplicación que manda la notificación?</summary>
    static bool Same(Notice n, Pin p, List<Win> ws)
    {
        var aumid = n.Aumid.StartsWith("FirefoxToast-", StringComparison.OrdinalIgnoreCase) ? n.Aumid[13..] : n.Aumid;   // Firefox avisa con un nombre propio
        if (p != null && p.Aumid.Equals(aumid, StringComparison.OrdinalIgnoreCase) || ws.Any(w => w.Aumid.Equals(aumid, StringComparison.OrdinalIgnoreCase))) return true;
        var exe = exes.GetValueOrDefault(aumid) ?? (aumid.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? Path.GetFileName(aumid) : "");
        if (exe != "" && !exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && (p != null && p.Exe != "" && Path.GetFileName(p.Exe).Equals(exe, StringComparison.OrdinalIgnoreCase) || ws.Any(w => w.ExeName.Equals(exe, StringComparison.OrdinalIgnoreCase)))) return true;
        // Queda el nombre con el que se presenta: hay programas que se abren con un ejecutable y enseñan la ventana con otro (p. ej. Ubisoft Connect).
        return n.App != "" && (p != null && p.Name.Equals(n.App, StringComparison.CurrentCultureIgnoreCase) || ws.Any(w => Named(w).Equals(n.App, StringComparison.CurrentCultureIgnoreCase)));
    }
    internal static string ExeOf(string aumid) => exes.GetValueOrDefault(aumid);
    static readonly Dictionary<string, string> names = []; static string Named(Win w) => names.TryGetValue(w.Key, out var s) ? s : names[w.Key] = Catalog.AppName(w);
    /// <summary>"(3) WhatsApp", "[12] Correo", "(99+) …": solo al principio, para no confundirlo con "Informe (2)".</summary>
    public static int InTitle(string t) => Regex.Match(t, @"^\s*[\(\[](\d{1,4})\+?[\)\]]\s*\S") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    public readonly record struct State(int Count, bool Calling, string Text);
    public static State For(Pin p, List<Win> ws, bool count, bool texts)
    {
        var mine = count ? notices.Where(n => !seen.Contains(n.Id) && Same(n, p, ws)).ToList() : [];
        bool call = calls.Values.Any(c => ws.Any(w => w.H == c.H || w.Key == c.Key) || p != null && Tracker.Matches(p, c));
        return new(Math.Max(ws.Sum(w => InTitle(w.Title)), mine.Count), call, texts ? string.Join("\n", mine.TakeLast(6).Select(n => n.Text).Where(t => t != "")) : "");
    }
    /// <summary>Con qué nombre se apunta una aplicación silenciada.</summary>
    public static string Key(Pin p, List<Win> ws) => (p == null ? ws[0].Key : p.Exe != "" ? Path.GetFileName(p.Exe) : p.Aumid != "" ? p.Aumid : p.Target).ToLowerInvariant();

    [DllImport("user32")] static extern bool RegisterShellHookWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
}

public enum Access { SinDecidir, Allowed, Denied }

/// <summary>Lector oficial de notificaciones de Windows (UserNotificationListener), llamado a mano para no depender de paquetes.</summary>
public static class Toasts
{
    static unsafe IntPtr Listener()
    {
        var f = Factory("Windows.UI.Notifications.Management.UserNotificationListener", "ff6123cf-4386-4aa3-b73d-b804e5b63b23"); IntPtr l;
        int hr = ((delegate* unmanaged<IntPtr, IntPtr*, int>)V(f, 6))(f, &l); Rel(ref f); Ok(hr, "lector de notificaciones"); return l;
    }
    public static unsafe Access Status()
    {
        var l = Listener(); int s = 0; int hr = ((delegate* unmanaged<IntPtr, int*, int>)V(l, 7))(l, &s); Rel(ref l); Ok(hr, "permiso"); return (Access)s;
    }
    static unsafe int State(IntPtr op) { var i = QI(op, "00000036-0000-0000-c000-000000000046"); int s; int hr = ((delegate* unmanaged<IntPtr, int*, int>)V(i, 7))(i, &s); Rel(ref i); Ok(hr, "espera"); return s; }
    static unsafe IntPtr Asking() { var l = Listener(); IntPtr op; int hr = ((delegate* unmanaged<IntPtr, IntPtr*, int>)V(l, 6))(l, &op); Rel(ref l); Ok(hr, "pedir permiso"); return op; }
    static unsafe Access Answer(IntPtr op) { int r = 0; return ((delegate* unmanaged<IntPtr, int*, int>)V(op, 8))(op, &r) < 0 ? Access.Denied : (Access)r; }
    /// <summary>Pide el permiso a Windows, que decide si pregunta al usuario. Desde el hilo de la interfaz.</summary>
    public static async Task<Access> Request()
    {
        var op = Asking(); try { while (State(op) == 0) await Task.Delay(80); return Answer(op); } finally { Rel(ref op); }
    }
    /// <summary>Notificaciones pendientes. Null si Windows no contesta. El texto solo se lee si se pide.</summary>
    public static unsafe List<Notice> List(bool texts)
    {
        IntPtr l = Listener(), op = 0, v = 0; var o = new List<Notice>();
        try
        {
            Ok(((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)V(l, 10))(l, 1, &op), "leer notificaciones"); for (int i = 0; State(op) == 0; i++) { if (i > 150) return null; Thread.Sleep(10); }
            Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(op, 8))(op, &v), "leer notificaciones"); uint n; Ok(((delegate* unmanaged<IntPtr, uint*, int>)V(v, 7))(v, &n), "leer notificaciones");
            for (uint i = 0; i < n; i++)
            {
                IntPtr u, a; if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)V(v, 6))(v, i, &u) < 0) continue; uint id; ((delegate* unmanaged<IntPtr, uint*, int>)V(u, 8))(u, &id);
                if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(u, 7))(u, &a) >= 0 && a != 0) { var name = Str(a, 7); IntPtr d; var shown = ""; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(a, 8))(a, &d) >= 0 && d != 0) { shown = Str(d, 6); Rel(ref d); } Rel(ref a); if (name != "") o.Add(new(id, name, texts ? Text(u) : "", shown)); }
                Rel(ref u);
            }
            return o;
        }
        finally { Rel(ref v); Rel(ref op); Rel(ref l); }
    }
    static unsafe string Text(IntPtr note)
    {
        IntPtr n = 0, vis = 0, b = 0, l = 0, kind = 0; var parts = new List<string>();
        try
        {
            if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(note, 6))(note, &n) < 0 || n == 0 || ((delegate* unmanaged<IntPtr, IntPtr*, int>)V(n, 8))(n, &vis) < 0 || vis == 0) return "";
            WindowsCreateString("ToastGeneric", 12, &kind); if (((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)V(vis, 9))(vis, kind, &b) < 0 || b == 0 || ((delegate* unmanaged<IntPtr, IntPtr*, int>)V(b, 11))(b, &l) < 0 || l == 0) return "";
            uint c; ((delegate* unmanaged<IntPtr, uint*, int>)V(l, 7))(l, &c); for (uint i = 0; i < Math.Min(c, 3); i++) { IntPtr t; if (((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)V(l, 6))(l, i, &t) >= 0) { parts.Add(Str(t, 6).ReplaceLineEndings(" ").Trim()); Rel(ref t); } }
            var s = string.Join(": ", parts.Where(p => p != "")); return s.Length > 90 ? s[..90] + "…" : s;
        }
        finally { if (kind != 0) WindowsDeleteString(kind); Rel(ref l); Rel(ref b); Rel(ref vis); Rel(ref n); }
    }
    static unsafe string Str(IntPtr o, int slot) { IntPtr s = 0; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(o, slot))(o, &s) < 0 || s == 0) return ""; int n; var r = new string(WindowsGetStringRawBuffer(s, &n)); WindowsDeleteString(s); return r; }
    [DllImport("combase")] static unsafe extern char* WindowsGetStringRawBuffer(IntPtr s, int* n);
    [DllImport("combase", CharSet = CharSet.Unicode)] static unsafe extern int WindowsCreateString(string s, int n, IntPtr* o);
    [DllImport("combase")] static extern int WindowsDeleteString(IntPtr s);
}

/// <summary>Petición del permiso, con lo que se lee y para qué. El permiso lo da siempre el usuario en Windows.</summary>
public class PermissionWindow : Window
{
    static PermissionWindow open;
    public static void Ask() { if (open != null) { open.Activate(); return; } open = new PermissionWindow(); open.Closed += (_, _) => open = null; open.Show(); }
    readonly TextBlock state = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 14, 0, 0), FontSize = 13 }; readonly Button yes = new() { Content = "Dar permiso", IsDefault = true }, no = new() { Content = "Ahora no", IsCancel = true, Margin = new(8, 0, 0, 0) };
    public PermissionWindow()
    {
        Title = "EDeskX · Permiso para las notificaciones"; Width = 470; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; ThemeMode = ThemeMode.Dark; ShowActivated = false;
        var st = new StackPanel { Margin = new(22) }; TextBlock T(string t, double size = 13, double op = .85) { var b = new TextBlock { Text = t, FontSize = size, Opacity = op, TextWrapping = TextWrapping.Wrap, Margin = new(0, 0, 0, 10) }; st.Children.Add(b); return b; }
        T("¿Contar las notificaciones en el dock?", 18, 1).FontWeight = FontWeights.SemiBold;
        T("Para poner en cada icono cuántas notificaciones tiene pendientes, EDeskX necesita tu permiso para leer las de Windows.");
        T("Ese permiso da acceso a todas, incluido su texto. EDeskX solo usa de qué aplicación son, no guarda nada en el disco y no lo envía a ningún sitio. El texto solo lo lee si activas la opción de verlo al pasar el ratón.");
        T("Sin el permiso seguirás viendo el punto cuando una aplicación pida atención. Puedes quitarlo cuando quieras en el mismo sitio.");
        var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 6, 0, 0) }; bs.Children.Add(yes); bs.Children.Add(no); st.Children.Add(bs); st.Children.Add(state); state.Visibility = Visibility.Collapsed; Content = st;
        no.Click += (_, _) => Close(); yes.Click += async (_, _) => { yes.IsEnabled = false; try { await Give(); } catch (Exception e) { Log.Write("Permiso de notificaciones: " + e.Message); Say("Windows no ha dejado pedirlo: " + e.Message); } yes.IsEnabled = true; };
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) }; t.Tick += async (_, _) => { try { if (await Task.Run(Toasts.Status) != Access.Allowed) return; t.Stop(); Say("Permiso concedido. El dock contará las notificaciones que lleguen a partir de ahora."); yes.Visibility = Visibility.Collapsed; no.Content = "Cerrar"; Manager.Editor?.External(); await Task.Delay(3500); Close(); } catch { } };
        t.Start(); Closed += (_, _) => t.Stop();
    }
    void Say(string s) { state.Text = s; state.Visibility = Visibility.Visible; }
    async Task Give()
    {
        if (await Toasts.Request() == Access.Allowed) return;
        // Windows no pregunta: tiene el acceso apagado y solo se enciende en su configuración.
        Say("Windows tiene este acceso apagado y solo tú puedes encenderlo. En la página que se ha abierto, activa «Acceso a las notificaciones» y «Permitir que las aplicaciones accedan a las notificaciones»; si aparece EDeskX en la lista, actívalo también. Esta ventana se cerrará sola cuando esté.");
        yes.Content = "Volver a abrir la página"; Catalog.Launch("ms-settings:privacy-notifications");
    }
}
