using System.Diagnostics;
using System.Text.Json;
namespace EDeskX;

/// <summary>
/// Único punto que toca el escritorio de Windows. Todo lo que cambia es reversible:
/// oculta ventanas (no persiste al reiniciar) y activa el auto-ocultar de la barra, guardando antes el valor original en disco.
/// </summary>
public static class ShellGuard
{
    class State { public int Taskbar { get; set; } public bool TaskbarChanged { get; set; } public bool IconsHidden { get; set; } public bool Keep { get; set; } }
    static string StateFile => Path.Combine(Config.Dir, "estado-original.json");
    static State cur;
    public static bool Peeking;
    static DateTime peekStart;

    public static bool Pending => File.Exists(StateFile);

    static List<IntPtr> Trays()
    {
        var l = new List<IntPtr>();
        var main = Native.ExplorerTray(); if (main != 0) l.Add(main);
        for (IntPtr h = 0; (h = Native.FindWindowEx(0, h, "Shell_SecondaryTrayWnd", null)) != 0;) l.Add(h);
        return l;
    }
    static IntPtr IconList()
    {
        IntPtr v = Native.FindWindowEx(Native.FindWindow("Progman", null), 0, "SHELLDLL_DefView", null);
        for (IntPtr w = 0; v == 0 && (w = Native.FindWindowEx(0, w, "WorkerW", null)) != 0;) v = Native.FindWindowEx(w, 0, "SHELLDLL_DefView", null);
        return v == 0 ? 0 : Native.FindWindowEx(v, 0, "SysListView32", null);
    }
    static int GetBarState() { var d = Data(); return (int)Native.SHAppBarMessage(4, ref d); }
    static void SetBarState(int s) { var d = Data(); d.hWnd = Native.ExplorerTray(); d.lParam = s; Native.SHAppBarMessage(10, ref d); }
    static Native.APPBARDATA Data() => new() { cb = System.Runtime.InteropServices.Marshal.SizeOf<Native.APPBARDATA>() };

    static State Read()
    {
        try { return JsonSerializer.Deserialize<State>(File.ReadAllText(StateFile)); } catch { return new State { TaskbarChanged = true }; }
    }
    static void Write() { Directory.CreateDirectory(Config.Dir); File.WriteAllText(StateFile, JsonSerializer.Serialize(cur)); }

    public static void Apply(bool hideBar, bool hideIcons)
    {
        if (!hideBar && !hideIcons) { Restore(); return; }
        bool first = cur == null;
        if (first) cur = Pending ? Read() : new State { Taskbar = GetBarState() };
        bool barWas = cur.TaskbarChanged, iconsWas = cur.IconsHidden;
        cur.TaskbarChanged = hideBar; cur.IconsHidden = hideIcons; cur.Keep = false;
        Write();                       // primero se guarda el original, después se cambia
        if (first) StartWatchdog();
        if (hideBar) { if (!barWas || first) SetBarState(cur.Taskbar | 1); HideBars(); }
        else if (barWas) ShowBars(cur.Taskbar);
        if (hideIcons) Native.ShowWindow(IconList(), 0);
        else if (iconsWas) Native.ShowWindow(IconList(), 8);
    }
    static void HideBars() { foreach (var h in Trays()) if (Native.IsWindowVisible(h)) Native.ShowWindow(h, 0); }
    static void ShowBars(int state) { foreach (var h in Trays()) Native.ShowWindow(h, 8); SetBarState(state); }

    /// <summary>Windows vuelve a mostrar su barra a veces (menú Inicio, reinicio de Explorer); se repasa periódicamente.</summary>
    public static void Enforce()
    {
        if (cur == null) return;
        if (Peeking)
        {
            if ((DateTime.Now - peekStart).TotalSeconds < 3) return;
            var fg = Native.Class(Native.GetForegroundWindow());
            Native.GetCursorPos(out var p);
            bool over = Trays().Any(t => Native.GetWindowRect(t, out var r) && p.X >= r.L && p.X < r.R && p.Y >= r.T - 4 && p.Y < r.B);
            if (over || fg is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow" or "#32768") return;
            Peeking = false;
        }
        if (cur.TaskbarChanged) HideBars();
        if (cur.IconsHidden) { var i = IconList(); if (i != 0 && Native.IsWindowVisible(i)) Native.ShowWindow(i, 0); }
    }
    /// <summary>Enseña un momento la barra original para llegar a los iconos de la bandeja.</summary>
    public static void Peek()
    {
        if (cur?.TaskbarChanged == true) { Peeking = true; peekStart = DateTime.Now; foreach (var h in Trays()) Native.ShowWindow(h, 8); }
        Native.Keys(0x5B, 0x42);
    }
    public static void ExplorerRestarted() { if (cur?.TaskbarChanged == true) SetBarState(cur.Taskbar | 1); Enforce(); }

    static bool left;
    /// <summary>Deja las ventanas de Windows visibles pero la barra en auto-ocultar, y conserva en disco el valor original.</summary>
    public static void KeepForLogin()
    {
        if (cur == null) return;
        cur.Keep = true; Write(); left = true;
        foreach (var h in Trays()) Native.ShowWindowAsync(h, 8);
        if (cur.IconsHidden) Native.ShowWindowAsync(IconList(), 8);
        cur = null;
    }
    public static void Restore()
    {
        if (left) return;
        var s = cur ?? (Pending ? Read() : null);
        cur = null; Peeking = false;
        // Si Explorer está reiniciándose, se espera a que exista su barra.
        for (int i = 0; i < 40 && Native.ExplorerTray() == 0; i++) Thread.Sleep(250);
        if (s != null && s.TaskbarChanged) ShowBars(s.Taskbar);
        else foreach (var h in Trays()) Native.ShowWindow(h, 8);
        if (s != null && s.IconsHidden) Native.ShowWindow(IconList(), 8);
        try { File.Delete(StateFile); } catch { }
    }

    static bool guarded;
    static void StartWatchdog()
    {
        if (guarded) return; guarded = true;
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--watchdog " + Environment.ProcessId) { UseShellExecute = false, CreateNoWindow = true }); }
        catch (Exception e) { guarded = false; Log.Write("Vigilante: " + e.Message); }
    }
    public static void Watchdog(int pid)
    {
        try { Process.GetProcessById(pid).WaitForExit(); } catch { }
        Thread.Sleep(300);
        // Otra instancia puede haber tomado el relevo; en ese caso ella tiene su propio vigilante.
        if (Pending && !Read().Keep && !App.AnotherRunning()) { Log.Write("El vigilante restaura la barra de Windows"); Restore(); }
        WindowFx.Rescue();
    }
}
