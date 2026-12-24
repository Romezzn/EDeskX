using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace EDeskX;

public record Win(IntPtr H, string Title, string Exe, string Aumid, IntPtr Mon)
{
    public string Key => (Exe is "" or "applicationframehost.exe") && Aumid != "" ? Aumid : ExeName != "" ? ExeName : Aumid;
    /// <summary>App de la Store: su icono y su forma de abrirse están en su ficha de Windows, no en el .exe (que puede no llevar icono y cambia de carpeta en cada versión).</summary>
    public bool Store => Aumid.Contains('!') && Exe.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase);
    public string Icon => ExeName is "" or "applicationframehost.exe" ? "shell:AppsFolder\\" + Aumid : Store ? "shell:AppsFolder\\" + Aumid + "|" + Exe : Exe;
    public string ExeName => Path.GetFileName(Exe).ToLowerInvariant();
}

/// <summary>Ventanas abiertas y ventana activa.</summary>
public static class Tracker
{
    [DllImport("kernel32")] static extern IntPtr OpenProcess(int a, bool i, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, int f, StringBuilder s, ref int n);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref int n, StringBuilder s);
    [DllImport("shell32")] static extern int SHGetPropertyStoreForWindow(IntPtr h, ref Guid id, out IPropStore s);
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropStore { int a(); int b(); [PreserveSig] int GetValue(ref PKEY k, out PROPVAR v); }
    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PKEY { public Guid g; public int id; }
    [StructLayout(LayoutKind.Sequential)] struct PROPVAR { public short vt, a, b, c; public IntPtr p, q; }
    [DllImport("ole32")] static extern int PropVariantClear(ref PROPVAR v);

    public static List<Win> Windows = [];
    public static IntPtr Active;
    public static event Action Changed;
    static string sig = "";
    static readonly Dictionary<IntPtr, (uint pid, string exe, string aumid)> cache = [];
    static readonly uint me = (uint)Environment.ProcessId;
    static DispatcherTimer timer; static Native.WinEventProc proc;

    public static void Start()
    {
        if (timer != null) return;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        timer.Tick += (_, _) => Refresh(); timer.Start();
        proc = (_, _, _, _, _, _, _) => Refresh();
        Native.SetWinEventHook(3, 3, 0, proc, 0, 0, 0);
        Refresh();
    }
    public static string ExeOf(uint pid)
    {
        var p = OpenProcess(0x1000, false, pid); if (p == 0) return ""; var s = new StringBuilder(1024); int n = 1024;
        var ok = QueryFullProcessImageName(p, 0, s, ref n); CloseHandle(p); return ok ? s.ToString() : "";
    }
    public static string AumidOf(uint pid)
    {
        var p = OpenProcess(0x1000, false, pid); if (p == 0) return ""; var s = new StringBuilder(256); int n = 256;
        var ok = GetApplicationUserModelId(p, ref n, s) == 0; CloseHandle(p); return ok ? s.ToString() : "";
    }
    static (uint, string, string) Identify(IntPtr h)
    {
        Native.GetWindowThreadProcessId(h, out var pid);
        if (cache.TryGetValue(h, out var c) && c.pid == pid) return c;
        string exe = "", aumid = "";
        var p = OpenProcess(0x1000, false, pid);
        if (p != 0)
        {
            var s = new StringBuilder(1024); int n = 1024;
            if (QueryFullProcessImageName(p, 0, s, ref n)) exe = s.ToString();
            var a = new StringBuilder(256); n = 256;
            if (GetApplicationUserModelId(p, ref n, a) == 0) aumid = a.ToString();
            CloseHandle(p);
        }
        try
        {
            var id = typeof(IPropStore).GUID;
            if (SHGetPropertyStoreForWindow(h, ref id, out var st) == 0)
            {
                var k = new PKEY { g = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), id = 5 };
                if (st.GetValue(ref k, out var v) == 0) { if (v.vt == 31) aumid = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
                Marshal.ReleaseComObject(st);
            }
        }
        catch { }
        if (exe.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) exe = "applicationframehost.exe";
        return cache[h] = (pid, exe, aumid);
    }
    public static bool IsAppWindow(IntPtr h)
    {
        if (!Native.IsWindowVisible(h)) return false;
        long ex = Native.GetLong(h, -20).ToInt64();
        if ((ex & 0x80) != 0) return false;
        if ((ex & 0x40000) == 0 && (Native.GetWindow(h, 4) != 0 || (ex & 0x08000000) != 0)) return false;
        return (!Native.Cloaked(h) || WindowFx.Holds(h)) && Native.Title(h) is not ("" or WindowFx.ProbeTitle);
    }
    public static void Refresh()
    {
        var l = new List<Win>();
        Native.EnumWindows((h, _) =>
        {
            if (!IsAppWindow(h) || Native.Class(h) is "Progman" or "Shell_TrayWnd") return true;
            var (_, exe, aumid) = Identify(h);
            l.Add(new Win(h, Native.Title(h), exe, aumid, Native.MonitorFromWindow(h, 2))); WindowFx.Note(h);
            return true;
        }, 0);
        var fg = Native.GetForegroundWindow();
        Native.GetWindowThreadProcessId(fg, out var pid);
        // Al usar un panel, la "ventana activa" sigue siendo la de la app anterior.
        if (pid != me || l.Any(w => w.H == fg)) Active = fg;
        l.Sort((a, b) => a.H.CompareTo(b.H));
        var s = Active + string.Concat(l.Select(w => $"|{w.H}{w.Title}{w.Mon}"));
        Windows = l;
        foreach (var k in cache.Keys.Except(l.Select(w => w.H)).ToList()) cache.Remove(k);
        overlays.RemoveWhere(h => l.All(w => w.H != h));
        if (s == sig) return;
        sig = s; Changed?.Invoke();
    }
    static readonly HashSet<IntPtr> overlays = [];
    /// <summary>Capa transparente que deja pasar los clics (mascotas y juegos de escritorio, marcadores). Algunas los recogen un momento al pasar
    /// el ratón por su dibujo, así que una ventana sin marco que ya se vio así lo sigue siendo.</summary>
    static bool Overlay(IntPtr h)
    {
        if ((Native.GetLong(h, -16).ToInt64() & 0xC00000) == 0xC00000) return (Native.GetLong(h, -20).ToInt64() & 0x20) != 0;
        if ((Native.GetLong(h, -20).ToInt64() & 0x20) != 0) { overlays.Add(h); return true; }
        return overlays.Contains(h);
    }
    /// <summary>Si alguna ventana ocupa de verdad ese sitio de la pantalla.</summary>
    public static bool Occupied(RECT r) => Occupant(r) != null;
    public static Win Occupant(RECT r) => Windows.FirstOrDefault(w => !Native.IsIconic(w.H) && Native.Seen(w.H, out var q) && q.Hits(r) && !Overlay(w.H));
    public static Win Describe(IntPtr h) { var (_, exe, aumid) = Identify(h); return new Win(h, Native.Title(h), exe, aumid, 0); }
    public static bool Matches(Pin p, Win w) =>
        (p.Aumid != "" && p.Aumid.Equals(w.Aumid, StringComparison.OrdinalIgnoreCase)) ||
        (p.Exe != "" && Path.GetFileName(p.Exe).Equals(w.ExeName, StringComparison.OrdinalIgnoreCase));
    public static void Activate(IntPtr h) { if (Native.IsIconic(h)) { if (WindowFx.Restore(h)) return; Native.ShowWindowAsync(h, 9); } Native.SetForegroundWindow(h); }
}

/// <summary>Iconos en alta resolución, cargados en segundo plano y cacheados.</summary>
public static class Icons
{
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFactory { [PreserveSig] int GetImage(long size, int flags, out IntPtr hbm); }
    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string n, IntPtr c, ref Guid id, out IFactory f);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
    [DllImport("gdi32")] static extern int GetDIBits(IntPtr dc, IntPtr h, uint s, uint n, byte[] bits, ref BMI i, uint u);
    [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int type, w, h, stride; public short planes, bpp; public IntPtr bits; }
    [StructLayout(LayoutKind.Sequential)] struct BMI { public int size, w, h; public short planes, bpp; public int comp, img, x, y, used, imp, pad; }

    static readonly ConcurrentDictionary<string, BitmapSource> cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly BlockingCollection<(string key, Action<BitmapSource> cb)> queue = [];
    static Thread worker;

    /// <summary>Prefijo para pedir la versión de 128 px (lanzador): menos memoria y carga más rápida.</summary>
    public const string Small = "128|";
    public static void Load(Image img, string source)
    {
        if (string.IsNullOrEmpty(source)) return;
        if (cache.TryGetValue(source, out var c)) { img.Source = c; return; }
        var d = img.Dispatcher; Enqueue(source, b => d.BeginInvoke(() => img.Source = b));
    }
    static void Enqueue(string source, Action<BitmapSource> cb)
    {
        lock (queue) if (worker == null) { worker = new Thread(Work) { IsBackground = true, Name = "iconos" }; worker.SetApartmentState(ApartmentState.STA); worker.Start(); }
        queue.Add((source, cb));
    }
    /// <summary>Precarga los iconos del lanzador para que se abra ya completo.</summary>
    public static async void Warm() { try { foreach (var p in await Catalog.Load()) Enqueue(Small + p.Target, _ => { }); } catch (Exception e) { Log.Write(e.Message); } }
    static void Work()
    {
        foreach (var (key, cb) in queue.GetConsumingEnumerable())
        {
            try
            {
                if (!cache.TryGetValue(key, out var b) && (b = Get(key)) != null) cache[key] = b;
                if (b != null) cb(b);
            }
            catch (Exception e) { Log.Write($"Icono {key}: {e.Message}"); }
        }
    }
    /// <summary>Admite varios orígenes separados por «|»: vale el primero que tenga icono.</summary>
    internal static BitmapSource Get(string src)
    {
        int N = 256; if (src.StartsWith(Small)) { src = src[Small.Length..]; N = 128; }
        foreach (var s in src.Split('|')) if (One(s, N) is { } b) return b;
        return null;
    }
    static BitmapSource One(string src, int N)
    {
        if (Path.GetExtension(src).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".ico" && File.Exists(src))
        {
            var fr = BitmapDecoder.Create(new Uri(src), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First();
            fr.Freeze(); return fr;
        }
        if (!src.Contains('\\') && !src.Contains(':')) src = FindOnPath(src);
        var id = typeof(IFactory).GUID;
        if (SHCreateItemFromParsingName(src, 0, ref id, out var f) != 0) return null;
        var b = Image(f, N);
        // Si el icono solo existe en pequeño, Windows lo devuelve diminuto dentro de un marco: se pide a su tamaño real.
        if (b != null && Framed(b)) b = Image(f, 48) ?? b;
        return b;
    }
    static bool Framed(BitmapSource b)
    {
        int n = b.PixelWidth, h = b.PixelHeight; if (n < 100 || h < 100) return false;
        var px = new byte[n * h * 4]; b.CopyPixels(px, n * 4, 0); int A(int x, int y) => px[(y * n + x) * 4 + 3];
        bool Edge(Func<int, int> a) => Enumerable.Range(0, 5).Any(i => a(i) > 0);
        return Edge(i => A(i, h / 2)) && Edge(i => A(n - 1 - i, h / 2)) && Edge(i => A(n / 2, i)) && A(n / 5, h / 2) == 0 && A(n * 4 / 5, h / 2) == 0 && A(n / 2, h / 5) == 0 && A(n / 2, h * 4 / 5) == 0;
    }
    static BitmapSource Image(IFactory f, int N)
    {
        if (f.GetImage((uint)N | ((long)N << 32), 4, out var hb) != 0) return null;
        try
        {
            GetObject(hb, Marshal.SizeOf<BITMAP>(), out var bm);
            var i = new BMI { size = 40, w = bm.w, h = -bm.h, planes = 1, bpp = 32 };
            var px = new byte[bm.w * bm.h * 4];
            var dc = GetDC(0); GetDIBits(dc, hb, 0, (uint)bm.h, px, ref i, 0); ReleaseDC(0, dc);
            bool alpha = false; for (int k = 3; k < px.Length; k += 4) if (px[k] != 0) { alpha = true; break; }
            if (!alpha) for (int k = 3; k < px.Length; k += 4) px[k] = 255;
            var b = BitmapSource.Create(bm.w, bm.h, 96, 96, PixelFormats.Pbgra32, null, px, bm.w * 4);
            b.Freeze(); return b;
        }
        finally { DeleteObject(hb); }
    }
    static string FindOnPath(string exe)
    {
        foreach (var d in (Environment.GetFolderPath(Environment.SpecialFolder.Windows) + ";" + Environment.GetEnvironmentVariable("PATH")).Split(';'))
            try { var p = Path.Combine(d, exe); if (File.Exists(p)) return p; } catch { }
        return exe;
    }
}

/// <summary>Todas las apps instaladas (incluidas las de la Store) y utilidades para anclar.</summary>
public static class Catalog
{
    public static Task<List<Pin>> All { get; private set; }
    public static Task<List<Pin>> Load(bool force = false) => !force && All != null ? All : All = Sta(Read);

    static DateTime read;
    /// <summary>Relee en segundo plano, para que lo recién instalado aparezca la próxima vez que se abra el lanzador.</summary>
    public static async void Refresh()
    {
        if (All?.IsCompleted != true || (DateTime.Now - read).TotalMinutes < 2) return;
        try { var t = Sta(Read); await t; All = t; Icons.Warm(); } catch (Exception e) { Log.Write("Catálogo: " + e.Message); }
    }
    static Task<T> Sta<T>(Func<T> f)
    {
        var t = new TaskCompletionSource<T>();
        var th = new Thread(() => { try { t.SetResult(f()); } catch (Exception e) { t.SetException(e); } }) { IsBackground = true };
        th.SetApartmentState(ApartmentState.STA); th.Start(); return t.Task;
    }
    static List<Pin> Read()
    {
        var l = new List<Pin>(); read = DateTime.Now;
        // De qué carpeta del menú Inicio sale cada una: dice mucho sobre qué es.
        var menu = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var r in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs }.Select(Environment.GetFolderPath))
            try { foreach (var f in Directory.EnumerateFiles(r, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) menu[Path.GetFileNameWithoutExtension(f)] = Path.GetDirectoryName(f)![r.Length..].Trim('\\'); } catch { }
        try
        {
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach (dynamic i in sh.NameSpace("shell:AppsFolder").Items())
            {
                string id = i.Path, exe = "";
                try { exe = i.ExtendedProperty("System.Link.TargetParsingPath") as string ?? ""; } catch { }
                string nm = i.Name;
                if (id.StartsWith("http", StringComparison.OrdinalIgnoreCase) || Folders.Skip(nm, exe != "" ? exe : id)) continue;
                var (folder, group) = Folders.Classify(nm, id, exe, menu.GetValueOrDefault(nm, ""));
                l.Add(new Pin { Name = nm, Target = "shell:AppsFolder\\" + id, Aumid = id, Exe = exe, Folder = folder, Group = group });
            }
        }
        catch (Exception e) { Log.Write("Catálogo: " + e); }
        return [.. l.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
    public static Pin FromFile(string path)
    {
        var p = new Pin { Name = Path.GetFileNameWithoutExtension(path), Target = path };
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                dynamic w = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic s = w.CreateShortcut(path);
                p.Exe = s.TargetPath; string a = s.Arguments;
                int i = a.IndexOf("--processStart", StringComparison.OrdinalIgnoreCase);
                if (i >= 0) p.Exe = a[(i + 14)..].Trim().Split(' ')[0].Trim('"');
            }
            catch { }
            if (p.Exe == "" && p.Name.Contains("Explorer", StringComparison.OrdinalIgnoreCase)) return Explorer();
        }
        else if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p.Exe = path;
        return p;
    }
    public static Pin Explorer() => new() { Name = "Explorador", Target = "explorer.exe", Exe = "explorer.exe" };
    public static Pin FromWindow(Win w) => w.ExeName is "" or "applicationframehost.exe"
        ? new Pin { Name = w.Title, Target = "shell:AppsFolder\\" + w.Aumid, Aumid = w.Aumid }
        : w.Store ? new Pin { Name = (All?.IsCompletedSuccessfully == true ? All.Result.FirstOrDefault(p => p.Aumid.Equals(w.Aumid, StringComparison.OrdinalIgnoreCase))?.Name : null) ?? AppName(w), Target = "shell:AppsFolder\\" + w.Aumid, Aumid = w.Aumid, Exe = w.Exe }
        : new Pin { Name = AppName(w), Target = w.Exe, Exe = w.Exe };
    public static string AppName(Win w)
    {
        if (w.ExeName is "" or "applicationframehost.exe") return w.Title;
        try { var d = FileVersionInfo.GetVersionInfo(w.Exe).FileDescription; if (!string.IsNullOrWhiteSpace(d)) return d; } catch { }
        return Path.GetFileNameWithoutExtension(w.Exe);
    }
    /// <summary>Punto de partida: lo que ya está anclado en la barra de Windows.</summary>
    public static List<Pin> TaskbarPins()
    {
        var l = new List<Pin> { Explorer() };
        var d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        try { foreach (var f in Directory.GetFiles(d, "*.lnk")) { var p = FromFile(f); if (l.All(x => x.Name != p.Name && !(p.Exe != "" && x.Exe.Equals(p.Exe, StringComparison.OrdinalIgnoreCase)))) l.Add(p); } } catch { }
        return l;
    }
    public static void Launch(string target, string args = "")
    {
        if (string.IsNullOrWhiteSpace(target)) return;
        try
        {
            if (target.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{target}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(Environment.ExpandEnvironmentVariables(target), args ?? "")
            { UseShellExecute = true, WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) });
        }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 1223) { }
        catch (Exception e) { Log.Write($"Abrir {target}: {e.Message}"); MessageBox.Show($"No se pudo abrir «{target}».\n{e.Message}", "EDeskX"); }
    }
}
