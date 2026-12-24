using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using static EDeskX.Glass;
namespace EDeskX;

/// <summary>
/// Lo que hay de verdad detrás de una pieza de cristal: fondo y ventanas. Windows no deja leerlo, así que se recompone: una ventanita nuestra fuera de la
/// pantalla enseña las miniaturas en vivo de todo lo que queda por debajo, en su orden, y se captura esa. Los paneles siguen saliendo en las capturas y
/// grabaciones de pantalla, cosa que no pasaría excluyéndolos de una captura normal. Solo lo usa el hilo del cristal.
/// </summary>
sealed unsafe class Behind : IDisposable
{
    public readonly record struct Item(IntPtr H, RECT R, byte Alpha, bool Solid);
    /// <summary>Paneles y sus cristales: marcan la altura de cada pieza, pero no se ven a través de otra.</summary>
    public static readonly ConcurrentDictionary<IntPtr, bool> Own = [];
    static readonly List<Item> seen = []; static readonly EnumProc each = Each; static RECT[] zones = [];
    /// <summary>Hasta cuándo dibujar a toda velocidad: algo se está moviendo detrás.</summary>
    public static double Busy;

    /// <summary>Mira una vez por fotograma qué ventanas pasan por detrás de alguna pieza, de arriba abajo.</summary>
    public static void Scan(RECT[] of) { seen.Clear(); zones = of; if (of.Length > 0) EnumWindows(each, 0); }
    static bool Each(IntPtr h, IntPtr _)
    {
        if (!IsWindowVisible(h)) return true;
        if (Own.ContainsKey(h)) { seen.Add(new(h, default, 0, false)); return true; }
        if (Native.IsIconic(h) || !Native.GetWindowRect(h, out var r) || !zones.Any(z => z.Hits(r)) || WindowFx.Holds(h) || Native.Cloaked(h)) return true;
        var c = stackalloc char[24]; int n = GetClassName(h, c, 24); var name = new ReadOnlySpan<char>(c, n); if (name is "Progman" or "WorkerW") return true;
        if (GetWindowDisplayAffinity(h, out var aff) && aff != 0) return true;   // pide no salir en capturas
        long ex = Native.GetLong(h, -20).ToInt64(); uint key, f = 0; byte al = 255; if ((ex & 0x80000) != 0 && (!GetLayeredWindowAttributes(h, &key, &al, &f) || (f & 2) == 0)) al = 255; if (al < 4) return true;
        RECT e; if (DwmGetWindowAttribute(h, 9, &e, 16) == 0 && e.W > 0) r = e;
        seen.Add(new(h, r, al, (ex & 0x280000) == 0)); return true;
    }
    /// <summary>Ventanas por debajo de la pieza que tocan la zona, de arriba abajo; se para en la primera que lo tapa todo.</summary>
    public static List<Item> Under(IntPtr glass, RECT zone, RECT all)
    {
        var o = new List<Item>(); int i = seen.FindIndex(s => s.H == glass); if (i < 0) return o;
        for (i++; i < seen.Count; i++) { var s = seen[i]; if (s.R.W < 1 || !s.R.Hits(all)) continue; o.Add(s); if (s.Solid && s.R.L <= all.L && s.R.T <= all.T && s.R.R >= all.R && s.R.B >= all.B) break; }
        return o.Any(s => s.R.Hits(zone)) ? o : [];
    }

    // ---------- La recomposición de una pieza ----------
    IntPtr stage, item, pool, session, frame; IntPtr desk; List<Item> now = []; readonly List<(IntPtr t, IntPtr h, int w, int hh)> thumbs = []; RECT area, deskRc; public double Used; public RECT Area => area;
    public bool Has => frame != 0;
    /// <summary>Pone al día la composición. Devuelve true si hay una imagen nueva.</summary>
    public bool Update(RECT all, List<Item> items, IntPtr desktop, RECT desktopRc, double t)
    {
        Used = t;
        if (stage == 0 || all.W != area.W || all.H != area.H) { Dispose(); Open(all.W, all.H); }
        bool same = desk == desktop && deskRc.Equals(desktopRc) && items.Count == now.Count; for (int i = 0; same && i < items.Count; i++) same = items[i].H == now[i].H;
        if (!same) { Rebuild(all, items, desktop, desktopRc); Busy = t + .4; }
        else if (!all.Equals(area) || !items.SequenceEqual(now)) { area = all; Put(items); Busy = t + .4; }
        now = items; bool fresh = false;
        while (true) { IntPtr f = 0; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(pool, 7))(pool, &f) < 0 || f == 0) return fresh; Close(frame); Rel(ref frame); frame = f; fresh = true; }
    }
    public IntPtr Texture() => Glass.FrameTexture(frame);
    void Open(int w, int h)
    {
        stage = CreateWindowEx(0x08000000 | 0x80 | 0x20 | 0x80000, "Static", "EDeskX detrás", unchecked((int)0x88000000), -32000, -32000, w, h, 0, 0, 0, 0); if (stage == 0) throw new InvalidOperationException("no se pudo crear la composición");
        SetLayeredWindowAttributes(stage, 0, 255, 2); Native.ShowWindow(stage, 8); Glass.Capture(stage, w, h, out item, out pool, out session);
    }
    void Rebuild(RECT all, List<Item> items, IntPtr desktop, RECT desktopRc)
    {
        // Las nuevas quedan por encima de las viejas y se enseñan de arriba abajo: así no hay ningún instante en que falte algo.
        var old = thumbs.ToArray(); thumbs.Clear(); (area, desk, deskRc) = (all, desktop, desktopRc);
        Add(desktop); for (int i = items.Count - 1; i >= 0; i--) Add(items[i].H);
        Put(items); foreach (var o in old) if (o.t != 0) DwmUnregisterThumbnail(o.t);
    }
    void Add(IntPtr h) { long s = 0; if (DwmRegisterThumbnail(stage, h, out var t) < 0) t = 0; else DwmQueryThumbnailSourceSize(t, &s); thumbs.Add((t, h, (int)s, (int)(s >> 32))); }
    void Put(List<Item> items)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var (t, h, w, hh) = thumbs[items.Count - i]; if (t == 0) continue; var r = items[i].R; long s = 0; DwmQueryThumbnailSourceSize(t, &s); (w, hh) = ((int)s, (int)(s >> 32));
            // Según la ventana, la miniatura incluye o no el borde invisible con el que se cambia de tamaño.
            if ((w != r.W || hh != r.H) && Native.GetWindowRect(h, out var q) && q.W == w && q.H == hh) r = q;
            Set(t, new RECT { L = r.L - area.L, T = r.T - area.T, R = r.R - area.L, B = r.B - area.T }, new RECT { R = w, B = hh }, items[i].Alpha);
        }
        int L = Math.Max(area.L, deskRc.L), T = Math.Max(area.T, deskRc.T), R = Math.Min(area.R, deskRc.R), B = Math.Min(area.B, deskRc.B); if (R <= L || B <= T || thumbs[0].t == 0) return;
        Set(thumbs[0].t, new RECT { L = L - area.L, T = T - area.T, R = R - area.L, B = B - area.T }, new RECT { L = L - deskRc.L, T = T - deskRc.T, R = R - deskRc.L, B = B - deskRc.T }, 255);
    }
    static void Set(IntPtr t, RECT dst, RECT src, byte alpha) { var p = stackalloc byte[45]; *(int*)p = 0x1F; *(RECT*)(p + 4) = dst; *(RECT*)(p + 20) = src; p[36] = alpha; *(int*)(p + 37) = 1; *(int*)(p + 41) = 0; DwmUpdateThumbnailProperties(t, p); }
    public void Dispose()
    {
        Close(frame); Rel(ref frame); Close(session); Rel(ref session); Close(pool); Rel(ref pool); Rel(ref item);
        foreach (var o in thumbs) if (o.t != 0) DwmUnregisterThumbnail(o.t); thumbs.Clear(); now = []; desk = 0; if (stage != 0) { DestroyWindow(stage); stage = 0; }
    }

    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, char* s, int n);
    [DllImport("user32")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint a);
    [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, uint* key, byte* alpha, uint* f);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, void* v, int n);
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr d, IntPtr s, out IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr t, void* p);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, long* s);
}
