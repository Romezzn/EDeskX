using System.Windows.Interop;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Lleva la configuración al escritorio real.</summary>
public static class Manager
{
    public static Config C; public static EditorWindow Editor;
    static readonly Dictionary<string, (PanelWindow w, string json)> open = [];
    static DispatcherTimer timer; static HwndSource msg; static uint created; static int ticks; static string monSig = ""; static IntPtr shell;
    public static event Action ActiveChanged;

    public static void Init()
    {
        Glass.Broken += () => Application.Current?.Dispatcher.BeginInvoke(() => { if (C.Active) { CloseAll(); Apply(); } Editor?.External(); });
        Tracker.Start(); shell = Native.ExplorerTray();
        msg = new HwndSource(new HwndSourceParameters("EDeskX mensajes") { WindowStyle = 0, ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
        created = Native.RegisterWindowMessage("TaskbarCreated");
        msg.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool handled) =>
        {
            // Este aviso también lo envía nuestra bandeja; solo cuenta si la barra de Explorer es otra.
            if (m == created && Native.ExplorerTray() is var now && now != 0 && now != shell) { shell = now; ShellGuard.ExplorerRestarted(); if (C.Active) { CloseAll(); Apply(); } }
            else if (m == 0x312) Hotkey((int)w); else Badges.Hook(m, w, l);
            return 0;
        });
        Badges.Start(msg.Handle);
        // Teclas de función a propósito: Ctrl+Alt+letra es AltGr+letra en teclado español (AltGr+E = €).
        foreach (var (id, vk, name) in new[] { (1, 0x79u, "Ctrl+Alt+F10"), (3, 0x7Au, "Ctrl+Alt+F11"), (2, 0x7Bu, "Ctrl+Alt+F12") })
            if (!Native.RegisterHotKey(msg.Handle, id, 3 | 0x4000, vk)) Log.Write(name + " ya lo usa otro programa");
        timer = new DispatcherTimer(TimeSpan.FromMilliseconds(120), DispatcherPriority.Background, (_, _) => Poll(), Dispatcher.CurrentDispatcher);
    }
    static void Hotkey(int id) { if (id == 1) OpenEditor(); else if (id == 2) SetActive(false); else LauncherWindow.Toggle(); }

    static void Poll()
    {
        if (!C.Active) return;
        if (ticks++ % 4 == 0) ShellGuard.Enforce();
        if (ticks % 16 == 0) { var s = Sig(); if (s != monSig) { CloseAll(); Apply(); } }
        IntPtr full = 0;
        if (C.HideOnFullscreen)
        {
            var f = Native.GetForegroundWindow();
            if (f != 0 && Native.Class(f) is not ("Progman" or "WorkerW" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow") && !IsMine(f) && Native.GetWindowRect(f, out var r))
            {
                bool framed = Native.IsZoomed(f) && (Native.GetLong(f, -16).ToInt64() & 0xC00000) == 0xC00000;
                var m = Native.MonitorFromWindow(f, 2); var b = Native.Monitors().FirstOrDefault(x => x.Handle == m);
                if (!framed && b != null && r.L <= b.Bounds.L && r.T <= b.Bounds.T && r.R >= b.Bounds.R && r.B >= b.Bounds.B) full = m;
            }
        }
        foreach (var (w, _) in open.Values) w.Poll(full);
        if (ticks > 100 && ticks % 16 == 0 && !C.AskedNotices && !asking && Badges.Wanted && full == 0 && SHQueryUserNotificationState(out var q) == 0 && q == 5) Offer();
    }
    /// <summary>Ofrece una sola vez el permiso para contar notificaciones, y nunca encima de un juego o una presentación.</summary>
    static async void Offer()
    {
        asking = true; try { if (await Task.Run(Toasts.Status) != Access.Allowed) PermissionWindow.Ask(); C.AskedNotices = true; Save(); } catch (Exception e) { Log.Write("Permiso de notificaciones: " + e.Message); }
    }
    static bool asking;
    [System.Runtime.InteropServices.DllImport("shell32")] static extern int SHQueryUserNotificationState(out int s);
    static bool IsMine(IntPtr h) { Native.GetWindowThreadProcessId(h, out var p); return p == Environment.ProcessId; }
    static string Sig() => string.Join("|", Native.Monitors().Select(m => $"{m.Name}{m.Bounds.L},{m.Bounds.T},{m.Bounds.R},{m.Bounds.B},{m.Scale}"));

    public static IEnumerable<Monitor> Targets(string name, List<Monitor> all)
    {
        if (name == "Todas") return all;
        var m = name == "Principal" ? null : all.FirstOrDefault(x => x.Name == name);
        return [m ?? all.FirstOrDefault(x => x.Primary) ?? all[0]];   // si se desconecta esa pantalla, pasa a la principal
    }

    public static void Apply()
    {
        if (!C.Active) return;
        Glass.Fps = (int)C.GlassFps; ShellGuard.Apply(C.HideTaskbar, C.HideDesktopIcons);
        monSig = Sig(); var mons = Native.Monitors(); var want = new HashSet<string>();
        if (mons.Count == 0) return;
        foreach (var p in C.Panels.Where(p => p.Enabled))
            foreach (var m in Targets(p.Monitor, mons))
            {
                var key = p.Id + m.Name; want.Add(key);
                var ins = Layout.Insets(C, p, m, mons); var json = System.Text.Json.JsonSerializer.Serialize(p) + ins;
                bool isNew = !open.TryGetValue(key, out var o);
                if (!isNew && o.json == json) continue;
                var w = isNew ? new PanelWindow() : o.w;
                w.Configure(p, m, ins, isNew); open[key] = (w, json);
            }
        foreach (var k in open.Keys.Except(want).ToList()) { open[k].w.Close(); open.Remove(k); }
        Shots.Start(); Shots.Wanted = C.Panels.Any(p => p.Enabled && p.Zones.Any(z => z.Any(w => w.Type == "apps" && w.Previews && w.PreviewTabs)));
        WindowFx.Apply(C); var docks = C.Panels.Where(p => p.Enabled).SelectMany(p => p.Zones).SelectMany(z => z).Where(w => w.Type == "apps" && w.Badge != BadgeStyle.Ninguno).ToList(); Badges.Wanted = docks.Any(w => w.BadgeCount); Badges.Texts = docks.Any(w => w.BadgeCount && w.BadgeText);
        if (C.Panels.Any(p => p.Enabled && p.Zones.Any(z => z.Any(w => w.Type == "tray")))) Tray.Start(); else Tray.Stop();
    }
    /// <summary>Icono del dock que corresponde a una ventana, para animarla desde o hacia él.</summary>
    public static DockSpot Spot(IntPtr h)
    {
        var w = Tracker.Describe(h); DockSpot Find() => open.Values.Select(o => o.w.Spot(w)).FirstOrDefault(s => s != null);
        if (Find() is { } s) return s; Tracker.Refresh(); return Find();   // recién abierta y sin anclar: su icono aún no estaba
    }
    static void CloseAll() { Previews.Close(); foreach (var (w, _) in open.Values) w.Close(); open.Clear(); }

    public static void SetActive(bool on, bool trial = false)
    {
        if (C.Active == on) return;
        C.Active = on;
        if (on) Apply(); else { WindowFx.Stop(); CloseAll(); Tray.Stop(); ShellGuard.Restore(); if (Editor == null) OpenEditor(); }
        // En la prueba de 15 s no se guarda: si el equipo se apagara, no se reactivaría solo.
        Trial = trial && on; Save(); ActiveChanged?.Invoke();
    }
    public static bool Trial;
    public static void Save() { if (!Trial) C.Save(); }
    public static void Shutdown() { WindowFx.Stop(); CloseAll(); Tray.Stop(); ShellGuard.Restore(); }

    /// <summary>Al cerrar sesión con entrada directa, la barra se deja en auto-ocultar para que tampoco asome en el próximo inicio.</summary>
    public static void SessionEnd()
    {
        if (C == null) return;
        if (!C.Active || Trial || !DirectStart.Enabled) { Shutdown(); return; }
        WindowFx.Stop(); CloseAll(); Tray.Stop(); ShellGuard.KeepForLogin();
    }

    /// <summary>Cambio hecho desde el propio dock (anclar, mover, quitar).</summary>
    public static void ConfigEdited() { Save(); Apply(); Editor?.External(); }

    public static void OpenEditor()
    {
        if (Editor == null) { Editor = new EditorWindow(); Editor.Closed += (_, _) => { Editor = null; if (!C.Active) App.Quit(); }; Editor.Show(); }
        if (Editor.WindowState == WindowState.Minimized) Editor.WindowState = WindowState.Normal;
        Editor.Activate();
    }
}
