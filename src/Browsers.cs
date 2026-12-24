using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Icon: dónde está su icono dentro de la ventana, en píxeles de pantalla (vacío si no se ve).</summary>
public record Tab(string Id, string Name, bool On, RECT Icon, AutomationElement El);
/// <summary>Top: a qué altura de la ventana empieza la página, por debajo de pestañas y botones.</summary>
public record Strip(List<Tab> Tabs, int Top);

/// <summary>Pestañas de un navegador, leídas con la accesibilidad de Windows (lo mismo que usa un lector de pantalla). Nunca desde el hilo de la interfaz.</summary>
public static class Browsers
{
    static readonly HashSet<string> firefox = ["firefox.exe", "zen.exe", "librewolf.exe", "waterfox.exe", "floorp.exe"], chromium = ["msedge.exe", "chrome.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe"];
    public static bool Is(Win w) => firefox.Contains(w.ExeName) || chromium.Contains(w.ExeName);
    /// <summary>De una ventana privada no se guarda ninguna imagen.</summary>
    public static bool Private(string title) => Regex.IsMatch(title.Length > 60 ? title[^60..] : title, @"InPrivate|inc[oó]gnit|(navegaci[oó]n|ventana)\s+privada|private\s+(browsing|window)", RegexOptions.IgnoreCase);

    public static Strip Read(Win w)
    {
        var root = AutomationElement.FromHandle(w.H); bool fox = firefox.Contains(w.ExeName); AutomationElement bar = null; int top = 0; Native.GetWindowRect(w.H, out var r); double k = GetDpiForWindow(w.H) / 96.0;
        void Below(AutomationElement e) { var b = e.Current.BoundingRectangle; if (!b.IsEmpty && b.Width > r.W * .5 && b.Bottom - r.T is > 0 and < 260) top = Math.Max(top, (int)b.Bottom - r.T); }
        if (fox)
        {
            bar = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "tabbrowser-tabs"));
            if (bar != null) foreach (AutomationElement e in root.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ToolBar))) Below(e);
        }
        else
        {
            // Solo se recorre la interfaz del navegador, sin entrar en la página.
            var q = new Queue<AutomationElement>(); q.Enqueue(root); int seen = 0; var walk = TreeWalker.ControlViewWalker;
            while (q.Count > 0 && seen < 400)
                for (var e = walk.GetFirstChild(q.Dequeue()); e != null && seen++ < 400; e = walk.GetNextSibling(e))
                {
                    var t = e.Current.ControlType; if (t == ControlType.Document || e.Current.ClassName is "Chrome_RenderWidgetHostHWND") continue;
                    if (t == ControlType.Tab && bar == null) { bar = e; continue; } if (t == ControlType.ToolBar) { Below(e); continue; } if (t != ControlType.Button && t != ControlType.MenuItem) q.Enqueue(e);
                }
        }
        if (bar == null) return new([], 0);
        var c = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Children }; foreach (var p in new[] { AutomationElement.NameProperty, AutomationElement.RuntimeIdProperty, AutomationElement.BoundingRectangleProperty, AutomationElement.ControlTypeProperty, SelectionItemPattern.IsSelectedProperty }) c.Add(p);
        var l = new List<Tab>(); var strip = bar.Current.BoundingRectangle;
        using (c.Activate())
            foreach (AutomationElement e in bar.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)))
            {
                var b = e.Cached.BoundingRectangle; var name = Clean(e.Cached.Name); RECT icon = default;
                if (!b.IsEmpty && !double.IsInfinity(b.X) && b.Width > 20 * k && b.X >= strip.X - 2 && b.X + 34 * k <= strip.Right)
                {
                    // Firefox pone el icono justo antes del título; Chromium, a una distancia fija del borde. Una pestaña fijada lo tiene en el centro.
                    double x = fox ? b.X + 9 * k : b.X + (w.ExeName == "msedge.exe" ? 16 : 20) * k, first = double.MaxValue; foreach (AutomationElement ch in e.CachedChildren) { var q = ch.Cached.BoundingRectangle; if (!q.IsEmpty && !double.IsInfinity(q.X)) first = Math.Min(first, q.X); }
                    if (b.Width < 56 * k) x = b.X + (b.Width - 16 * k) / 2; else if (fox && first < b.X + 60 * k) x = first - 21.5 * k;
                    double y = b.Y + b.Height / 2 - 8 * k; icon = new RECT { L = (int)Math.Round(x - k), T = (int)Math.Round(y - k), R = (int)Math.Round(x + 17 * k), B = (int)Math.Round(y + 17 * k) };
                }
                object on = e.GetCachedPropertyValue(SelectionItemPattern.IsSelectedProperty, true); l.Add(new(string.Join('.', e.GetRuntimeId()), name, on is true, icon, e));
            }
        return new(l, top);
    }
    /// <summary>Edge y Chrome añaden al nombre cuánta memoria gasta la pestaña.</summary>
    internal static string Clean(string n) => Regex.Replace(Regex.Replace(n, @"^(?:Uso de memoria de|Memory usage of) (.+): [\d.,]+\s?[KMG]B$", "$1"), @" - (?:Uso de memoria|Memory usage) - [\d.,]+\s?[KMG]B$", "");
    public static void Select(Tab t) => Task.Run(() => { try { ((SelectionItemPattern)t.El.GetCurrentPattern(SelectionItemPattern.Pattern)).Select(); } catch (Exception e) { Log.Write("Pestaña: " + e.Message); } });
    [DllImport("user32")] static extern uint GetDpiForWindow(IntPtr h);
}

/// <summary>
/// Imágenes de las pestañas. El navegador solo dibuja la que está delante, así que la de cada pestaña se toma mientras se usa. Se quedan en la memoria,
/// pequeñas, y se olvidan al cerrar la pestaña o EDeskX; de las ventanas privadas no se guarda nada.
/// </summary>
public static class Shots
{
    public sealed class Shot { public BitmapSource Page, Icon; public DateTime At; }
    static readonly ConcurrentDictionary<(IntPtr h, string id), Shot> store = []; static readonly ConcurrentDictionary<IntPtr, int> tops = [];
    public static bool Wanted; static DispatcherTimer soon; static bool busy; static DateTime last; const int Max = 60;
    public static Shot Get(IntPtr h, string id) => store.GetValueOrDefault((h, id)); public static int Top(IntPtr h) => tops.GetValueOrDefault(h); public static int Count => store.Count(s => s.Value.Page != null);

    public static void Start()
    {
        if (soon != null) return; soon = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.3) }; soon.Tick += (_, _) => { soon.Stop(); Look(); };
        Tracker.Changed += () => { Forget(); if (Wanted && !soon.IsEnabled && Tracker.Windows.Any(w => w.H == Tracker.Active && Browsers.Is(w))) soon.Start(); };
        new DispatcherTimer(TimeSpan.FromSeconds(20), DispatcherPriority.Background, (_, _) => { if ((DateTime.Now - last).TotalSeconds > 15) Look(); }, Dispatcher.CurrentDispatcher).Start();
    }
    static void Forget() { var on = Tracker.Windows.Select(w => w.H).ToHashSet(); if (!Wanted) on.Clear(); foreach (var k in store.Keys) if (!on.Contains(k.h)) store.TryRemove(k, out _); foreach (var k in tops.Keys) if (!on.Contains(k)) tops.TryRemove(k, out _); }
    static async void Look()
    {
        var w = Tracker.Windows.FirstOrDefault(x => x.H == Tracker.Active); if (busy || !Wanted || w == null || !Browsers.Is(w) || Native.IsIconic(w.H) || Native.GetForegroundWindow() != w.H) return;
        busy = true; last = DateTime.Now; try { await Task.Run(() => Read(w)); } catch (Exception e) { if (!told) { told = true; Log.Write("Pestañas: " + e.Message); } } finally { busy = false; }
    }
    static bool told;
    /// <summary>Lee las pestañas y, si la ventana se ve, renueva sus iconos y la imagen de la que está delante.</summary>
    public static Strip Read(Win w)
    {
        var s = Browsers.Read(w); if (s.Tabs.Count == 0) return s; if (!Native.IsIconic(w.H)) { tops[w.H] = s.Top; Take(w, s); }
        var ids = s.Tabs.Select(t => t.Id).ToHashSet(); foreach (var k in store.Keys) if (k.h == w.H && !ids.Contains(k.id)) store.TryRemove(k, out _);
        foreach (var o in store.Where(x => x.Value.Page != null).OrderByDescending(x => x.Value.At).Skip(Max)) o.Value.Page = null; return s;
    }
    static unsafe void Take(Win w, Strip s)
    {
        if (!Native.GetWindowRect(w.H, out var r) || r.W < 80 || r.H < 80 || r.W > 16000 || r.H > 16000) return; IntPtr dc = CreateCompatibleDC(0), sm = CreateCompatibleDC(0), a = 0, b = 0;
        try
        {
            a = Dib(dc, r.W, r.H, out var px); if (a == 0 || !PrintWindow(w.H, dc, 2)) return; bool secret = Browsers.Private(w.Title);
            foreach (var t in s.Tabs)
            {
                var e = store.GetOrAdd((w.H, t.Id), _ => new()); var q = new RECT { L = t.Icon.L - r.L, T = t.Icon.T - r.T, R = t.Icon.R - r.L, B = t.Icon.B - r.T };
                if (q.W > 0 && q.L >= 0 && q.T >= 0 && q.R <= r.W && q.B <= r.H && Icon(px, r.W, q) is { } i) e.Icon = i;
                if (!t.On || secret) continue; RECT f; if (DwmGetWindowAttribute(w.H, 9, &f, 16) != 0) f = r; int x = f.L - r.L, y = Math.Max(f.T - r.T, s.Top), fw = Math.Min(f.W, r.W - x), fh = f.B - r.T - y; if (fw < 40 || fh < 40) continue;
                int sw = Math.Min(560, fw), sh = Math.Max(1, sw * fh / fw); b = Dib(sm, sw, sh, out var sp); if (b == 0) continue; SetStretchBltMode(sm, 4); SetBrushOrgEx(sm, 0, 0, 0); StretchBlt(sm, 0, 0, sw, sh, dc, x, y, fw, fh, 0xCC0020); GdiFlush();
                bool flat = true; for (int n = 97; n < sw * sh && flat; n += 97) flat = ((sp[n] ^ sp[0]) & 0xFFFFFF) == 0; if (flat) continue;   // en blanco: contenido protegido o aún sin dibujar
                var m = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, (IntPtr)sp, sw * sh * 4, sw * 4); m.Freeze(); e.Page = m; e.At = DateTime.Now;
            }
        }
        finally { DeleteDC(dc); DeleteDC(sm); if (a != 0) DeleteObject(a); if (b != 0) DeleteObject(b); }
    }
    /// <summary>Recorta el icono y quita el color de la pestaña que lo rodea, entrando desde los bordes.</summary>
    static unsafe BitmapSource Icon(uint* px, int stride, RECT q)
    {
        int w = q.W, h = q.H; var o = new uint[w * h]; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) o[y * w + x] = px[(q.T + y) * stride + q.L + x] | 0xFF000000;
        var edge = Enumerable.Range(0, w * h).Where(i => i < w || i >= w * (h - 1) || i % w == 0 || i % w == w - 1).ToList(); uint bg = edge.GroupBy(i => o[i]).MaxBy(g => g.Count()).Key;
        static int Far(uint a, uint b) => Math.Max(Math.Abs((int)(a >> 16 & 255) - (int)(b >> 16 & 255)), Math.Max(Math.Abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)), Math.Abs((int)(a & 255) - (int)(b & 255))));
        var todo = new Stack<int>(edge); var done = new bool[w * h]; int left = w * h;
        while (todo.Count > 0) { int i = todo.Pop(); if (done[i] || Far(o[i], bg) > 26) continue; done[i] = true; o[i] = 0; left--; if (i % w > 0) todo.Push(i - 1); if (i % w < w - 1) todo.Push(i + 1); if (i >= w) todo.Push(i - w); if (i < w * (h - 1)) todo.Push(i + w); }
        if (left < w * h / 14) return null; var b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, o, w * 4); b.Freeze(); return b;
    }
    /// <summary>Imagen entera de una ventana (autoprueba).</summary>
    internal static unsafe BitmapSource Print(IntPtr h)
    {
        Native.GetWindowRect(h, out var r); var dc = CreateCompatibleDC(0); var a = Dib(dc, r.W, r.H, out var px);
        try { if (a == 0 || !PrintWindow(h, dc, 2)) return null; GdiFlush(); var b = BitmapSource.Create(r.W, r.H, 96, 96, PixelFormats.Bgr32, null, (IntPtr)px, r.W * r.H * 4, r.W * 4); b.Freeze(); return b; } finally { DeleteDC(dc); DeleteObject(a); }
    }
    [StructLayout(LayoutKind.Sequential)] struct BMI { public int size, w, h; public short planes, bpp; public int comp, img, x, y, used, imp, pad; }
    static unsafe IntPtr Dib(IntPtr dc, int w, int h, out uint* bits) { var i = new BMI { size = 40, w = w, h = -h, planes = 1, bpp = 32 }; uint* p; var b = CreateDIBSection(dc, &i, 0, &p, 0, 0); bits = p; if (b != 0) SelectObject(dc, b); return b; }
    [DllImport("gdi32")] static unsafe extern IntPtr CreateDIBSection(IntPtr dc, BMI* i, uint u, uint** bits, IntPtr s, uint o);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32")] static extern int SetStretchBltMode(IntPtr dc, int m);
    [DllImport("gdi32")] static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr p);
    [DllImport("gdi32")] static extern bool StretchBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int sw, int sh, int op);
    [DllImport("gdi32")] static extern bool GdiFlush();
    [DllImport("user32")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("dwmapi")] static unsafe extern int DwmGetWindowAttribute(IntPtr h, int a, void* v, int n);
}
