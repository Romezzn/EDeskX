using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace EDeskX;

/// <summary>«Finalizar proceso»: cierra a la fuerza el programa de un icono del dock, aunque no responda.</summary>
public static class Killer
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ENTRY { public int size, usage; public uint pid; public IntPtr heap; public int module, threads; public uint parent; public int pri, flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe; }
    [DllImport("kernel32")] static extern IntPtr CreateToolhelp32Snapshot(int f, uint pid);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr s, ref ENTRY e);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr s, ref ENTRY e);
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(int a, bool i, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", SetLastError = true)] static extern bool TerminateProcess(IntPtr h, uint code);
    [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr h, int ms);
    [DllImport("kernel32")] static extern bool ProcessIdToSessionId(uint pid, out uint s);
    [DllImport("kernel32")] static extern bool IsProcessCritical(IntPtr h, out bool c);
    const int Terminate = 1, Query = 0x1000, Sync = 0x100000;

    public record Proc(uint Pid, uint Parent, string Path);
    /// <summary>Programas que ejecutan a otros: sin una ventana que lo diga, no se sabe de quién es cada proceso.</summary>
    static readonly string[] hosts = ["java.exe", "javaw.exe", "python.exe", "pythonw.exe", "node.exe", "msedgewebview2.exe"];
    static readonly string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
    static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    static List<(uint pid, uint parent, string exe)> Snapshot()
    {
        var l = new List<(uint, uint, string)>(); var s = CreateToolhelp32Snapshot(2, 0); if (s == -1) return l;
        var e = new ENTRY { size = Marshal.SizeOf<ENTRY>() };
        ProcessIdToSessionId((uint)Environment.ProcessId, out var mine);
        for (bool ok = Process32FirstW(s, ref e); ok; ok = Process32NextW(s, ref e)) if (ProcessIdToSessionId(e.pid, out var n) && n == mine) l.Add((e.pid, e.parent, e.exe));
        CloseHandle(s); return l;
    }
    static bool Allowed(uint pid) { var h = OpenProcess(Terminate, false, pid); if (h == 0) return false; CloseHandle(h); return true; }
    /// <summary>Nunca el Explorador (es el escritorio), ni EDeskX, ni un proceso sin el que Windows se cae.</summary>
    static bool Untouchable(uint pid, string path)
    {
        if (path == "" || pid == Environment.ProcessId || Same(path, Environment.ProcessPath) || Same(path, windows + "explorer.exe")) return true;
        var h = OpenProcess(Query, false, pid); if (h == 0) return true;
        bool ok = IsProcessCritical(h, out var c); CloseHandle(h); return !ok || c;
    }

    /// <summary>Los procesos de un icono: los dueños de sus ventanas y los del mismo programa emparentados con ellos (un navegador tiene muchos).
    /// Lo que ese programa haya abierto y sea otro programa no se toca. Sin ventanas, los que sigan funcionando de fondo.</summary>
    public static List<Proc> Of(Pin p, List<Win> wins)
    {
        var all = Snapshot(); var paths = new Dictionary<uint, string>();
        string PathOf(uint pid) => paths.TryGetValue(pid, out var s) ? s : paths[pid] = Tracker.ExeOf(pid);
        var roots = new HashSet<uint>();
        foreach (var w in wins)
            // Las apps de la Store antiguas comparten el proceso de la ventana: el suyo se reconoce por su identificador.
            if (w.ExeName is "" or "applicationframehost.exe") { if (w.Aumid != "") roots.UnionWith(all.Where(x => Same(Tracker.AumidOf(x.pid), w.Aumid)).Select(x => x.pid)); }
            else { Native.GetWindowThreadProcessId(w.H, out var pid); if (Same(PathOf(pid), w.Exe)) roots.Add(pid); }
        if (wins.Count == 0 && p != null && p.Args == "")
        {
            string file = Path.GetFileName(p.Exe); bool full = Path.IsPathRooted(p.Exe), exe = file != "" && !hosts.Contains(file.ToLowerInvariant()) && !Same(file, "explorer.exe");
            foreach (var x in all)
                if ((exe && Same(x.exe, file) && (!full || Same(PathOf(x.pid), p.Exe)) || p.Aumid.Contains('!') && Same(Tracker.AumidOf(x.pid), p.Aumid))
                    && !PathOf(x.pid).StartsWith(windows, StringComparison.OrdinalIgnoreCase) && Allowed(x.pid)) roots.Add(x.pid); // Los servicios que corren con otros permisos no son cosa del dock.
        }
        // La ventana de Steam es de un ayudante que Steam vuelve a abrir si se cierra solo: hay que cerrar los dos.
        foreach (var x in all.Where(x => Same(x.exe, "steamwebhelper.exe") && roots.Contains(x.pid)).ToList()) roots.UnionWith(all.Where(y => y.pid == x.parent && Same(y.exe, "steam.exe")).Select(y => y.pid));
        roots.RemoveWhere(x => Untouchable(x, PathOf(x)));
        bool locked = roots.Any(x => !Allowed(x)); var set = new HashSet<uint>(roots);
        for (bool more = true; more;)
        {
            more = false;
            foreach (var x in all)
                foreach (var y in all.Where(y => y.pid == x.parent && y.pid != x.pid && Same(y.exe, x.exe) && set.Contains(x.pid) != set.Contains(y.pid)))
                {
                    var add = set.Contains(x.pid) ? y.pid : x.pid;
                    if (Same(PathOf(x.pid), PathOf(y.pid)) && !Untouchable(add, PathOf(add)) && (locked || Allowed(add))) more |= set.Add(add);
                }
        }
        // Primero los padres, para que no vuelvan a abrir a los hijos.
        return [.. all.Where(x => set.Contains(x.pid)).Select(x => new Proc(x.pid, x.parent, PathOf(x.pid))).OrderBy(x => set.Contains(x.Parent))];
    }

    static bool Alive(Proc p) => Same(Tracker.ExeOf(p.Pid), p.Path) && !Gone(p.Pid);
    static bool Gone(uint pid) { var h = OpenProcess(Sync, false, pid); if (h == 0) return Marshal.GetLastWin32Error() == 87; var r = WaitForSingleObject(h, 0); CloseHandle(h); return r == 0; }
    /// <summary>Con permiso de administrador: Windows lo pide en su propia ventana.</summary>
    internal static Action<List<Proc>> Elevate = l =>
    {
        using var t = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/F " + string.Join(" ", l.Select(p => "/PID " + p.Pid))) { Verb = "runas", UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
        t?.WaitForExit(10000);
    };
    /// <summary>Devuelve los que siguen vivos; null si el usuario no ha querido dar permiso.</summary>
    public static List<Proc> End(List<Proc> l)
    {
        var held = new List<IntPtr>(); var denied = new List<Proc>();
        foreach (var p in l.Where(Alive))
        {
            var h = OpenProcess(Terminate | Sync, false, p.Pid);
            if (h != 0 && TerminateProcess(h, 1)) held.Add(h); else { if (h != 0) CloseHandle(h); denied.Add(p); }
        }
        foreach (var h in held) { WaitForSingleObject(h, 3000); CloseHandle(h); }
        denied = [.. denied.Where(Alive)];
        if (denied.Count > 0) try { Elevate(denied); } catch (Win32Exception e) when (e.NativeErrorCode == 1223) { return null; }
        return [.. l.Where(Alive)];
    }
    public static async void EndAndTell(string name, List<Proc> l)
    {
        try
        {
            var left = await Task.Run(() => End(l)); Tracker.Refresh();
            Log.Write($"Finalizar {name}: {l.Count} procesos" + (left == null ? ", sin permiso" : left.Count > 0 ? $", siguen {left.Count}" : ""));
            if (left?.Count > 0) MessageBox.Show($"Windows no deja finalizar «{name}».", "EDeskX");
        }
        catch (Exception e) { Log.Write($"Finalizar {name}: {e}"); MessageBox.Show($"No se ha podido finalizar «{name}».\n{e.Message}", "EDeskX"); }
    }
}
