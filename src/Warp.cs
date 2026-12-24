using System.Runtime.InteropServices;
using static EDeskX.Glass;
namespace EDeskX;

/// <summary>
/// La imagen de una ventana dibujada con la tarjeta gráfica en una capa propia, para poder deformarla con bordes suaves.
/// La imagen llega de Windows.Graphics.Capture, que sigue funcionando con la ventana oculta. De una minimizada no hay imagen, pero Windows
/// conserva su miniatura: se pone en una ventanita fuera de la pantalla y se captura esa. Todo ocurre en el hilo de las animaciones.
/// </summary>
sealed unsafe class Warp : IDisposable
{
    // ---------- Motor, común a todas ----------
    static IntPtr dev, ctx, dx, rt, vs, ps, cb, smp, dcomp, factory; static int fails;
    public static bool Ready()
    {
        if (dev != 0) return true; if (fails > 2 || Environment.GetEnvironmentVariable("EDESKX_SIN_CRISTAL") == "1") return false;
        try { Init(); return true; } catch (Exception e) { fails++; Log.Write("Animaciones con la tarjeta gráfica: " + e.Message); Drop(); return false; }
    }
    static void Init()
    {
        int lvl = 0xB000, got; IntPtr d, c, o; Ok(D3D11CreateDevice(0, 1, 0, 0x20, &lvl, 1, 7, &d, &got, &c), "Direct3D"); (dev, ctx) = (d, c);
        var src = new StreamReader(typeof(Warp).Assembly.GetManifestResourceStream("warp.hlsl")).ReadToEnd(); vs = Shader(dev, src, "vs", "vs_5_0", 12); ps = Shader(dev, src, "ps", "ps_5_0", 15);
        var bd = stackalloc int[6] { 28 * 4, 0, 4, 0, 0, 0 }; Ok(((delegate* unmanaged<IntPtr, int*, IntPtr, IntPtr*, int>)V(dev, 3))(dev, bd, 0, &o), "búfer"); cb = o;
        var sd = stackalloc int[13]; sd[0] = 0x55; sd[1] = sd[2] = sd[3] = 3; sd[5] = 16; sd[6] = 1; ((float*)sd)[12] = float.MaxValue;   // anisótropo: nítida aunque se estreche mucho
        Ok(((delegate* unmanaged<IntPtr, int*, IntPtr*, int>)V(dev, 23))(dev, sd, &o), "muestreo"); smp = o;
        dx = QI(dev, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); IntPtr ad; Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(dx, 7))(dx, &ad), "adaptador");
        var g = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); int hr = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(ad, 6))(ad, &g, &o); Rel(ref ad); Ok(hr, "DXGI"); factory = o;
        g = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3"); Ok(DCompositionCreateDevice(dx, &g, &o), "composición"); dcomp = o;
        Ok(CreateDirect3D11DeviceFromDXGIDevice(dx, &d), "captura"); rt = QI(d, "a37624ab-8d5f-4650-9d3e-9eae3d9bc670"); Rel(ref d);
    }
    /// <summary>Suelta el motor (al parar, o si se reinicia el controlador gráfico). Se vuelve a crear cuando haga falta.</summary>
    public static void Drop() { Rel(ref rt); Rel(ref dcomp); Rel(ref factory); Rel(ref dx); Rel(ref smp); Rel(ref cb); Rel(ref ps); Rel(ref vs); Rel(ref ctx); Rel(ref dev); }

    // ---------- Una ventana ----------
    public IntPtr Hwnd { get; private set; } public bool Has { get; private set; } public float Radius;
    readonly IntPtr source; readonly bool still; IntPtr stage, thumb, item, pool, session, tex, srv, swap, rtv, target, visual; int tw, th, pw, ph; RECT area;
    /// <summary>still: la ventana está minimizada, se usa la última imagen que guarda Windows. Null si esta ventana no se puede capturar.</summary>
    public static Warp Open(IntPtr h, bool still)
    {
        // Las que piden no salir en capturas (gestores de contraseñas, vídeo protegido) se animan con su miniatura, que Windows sí respeta.
        if (GetWindowDisplayAffinity(h, out var aff) && aff != 0 || !Ready()) return null;
        var w = new Warp(h, still); try { w.Capture(); return w; } catch (Exception e) { w.Dispose(); Check(e); return null; }
    }
    /// <summary>Si lo que ha fallado es la tarjeta gráfica, se rehace todo la próxima vez.</summary>
    static void Check(Exception e) { if (dev != 0 && ((delegate* unmanaged<IntPtr, int>)V(dev, 38))(dev) < 0) { Log.Write("Animaciones: se reinició la tarjeta gráfica: " + e.Message); Drop(); } }
    Warp(IntPtr h, bool still) { source = h; this.still = still; }

    void Capture()
    {
        IntPtr h = source, o;
        if (still)
        {
            if (stage == 0) { stage = Layer("EDeskX miniatura", 0x80000 | 0x20); SetLayeredWindowAttributes(stage, 0, 255, 2); Ok(DwmRegisterThumbnail(stage, source, out thumb), "miniatura"); }
            long s = 0; DwmQueryThumbnailSourceSize(thumb, &s); (pw, ph) = ((int)s, (int)(s >> 32)); if (pw < 8 || ph < 8) throw new InvalidOperationException("sin imagen");
            Native.SetWindowPos(stage, 0, -32000, -32000, pw, ph, 0x14); var p = stackalloc byte[45]; *(int*)p = 0x1F; var q = (int*)(p + 4); q[2] = q[6] = pw; q[3] = q[7] = ph; p[36] = 255; *(int*)(p + 37) = 1; *(int*)(p + 41) = 0;
            Ok(DwmUpdateThumbnailProperties(thumb, p), "miniatura"); Native.ShowWindow(stage, 8); h = stage;
        }
        var fac = Factory("Windows.Graphics.Capture.GraphicsCaptureItem", "3628e81b-3cac-4c60-b7f4-23ce0e0c3356"); var g = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
        int hr = ((delegate* unmanaged<IntPtr, IntPtr, Guid*, IntPtr*, int>)V(fac, 3))(fac, h, &g, &o); Rel(ref fac); Ok(hr, "captura de la ventana"); item = o;
        if (!still) { long s; Ok(((delegate* unmanaged<IntPtr, long*, int>)V(item, 7))(item, &s), "captura"); (pw, ph) = ((int)s, (int)(s >> 32)); } if (pw < 8 || ph < 8) throw new InvalidOperationException("sin tamaño");
        fac = Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", "589b103f-6bbc-5df5-a991-02e28b3b66d5");
        hr = ((delegate* unmanaged<IntPtr, IntPtr, int, int, POINT, IntPtr*, int>)V(fac, 6))(fac, rt, 87, 2, new POINT { X = pw, Y = ph }, &o); Rel(ref fac); Ok(hr, "captura"); pool = o;
        Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)V(pool, 10))(pool, item, &o), "captura"); session = o;
        foreach (var id in new[] { "2c39ae40-7d2e-5044-804e-8b6799d4cf9e", "f2cdd966-22ae-5ea1-9596-3a289344c3be" })   // sin puntero y sin marco amarillo
            if (TryQI(session, id, out var s2)) { ((delegate* unmanaged<IntPtr, byte, int>)V(s2, 7))(s2, 0); Rel(ref s2); }
        Ok(((delegate* unmanaged<IntPtr, int>)V(session, 6))(session), "captura");
    }
    void Uncapture() { Close(session); Rel(ref session); Close(pool); Rel(ref pool); Rel(ref item); }

    /// <summary>Recoge la última imagen que haya. Devuelve true si ya se puede dibujar.</summary>
    public bool Pull()
    {
        IntPtr f = 0, n; while (pool != 0) { n = 0; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(pool, 7))(pool, &n) < 0 || n == 0) break; Close(f); Rel(ref f); f = n; }
        if (f == 0) return Has;
        try
        {
            long s; Ok(((delegate* unmanaged<IntPtr, long*, int>)V(f, 8))(f, &s), "imagen"); int w = (int)s, h = (int)(s >> 32); if (w < 8 || h < 8) return Has;
            if (w != pw || h != ph) { Close(f); Rel(ref f); Uncapture(); Capture(); return Has; }   // la ventana ha cambiado de tamaño
            if (tex == 0 || tw != w || th != h)
            {
                Rel(ref srv); Rel(ref tex); IntPtr o; var d = stackalloc int[11] { w, h, 0, 1, 87, 1, 0, 0, 0x28, 0, 1 };
                Ok(((delegate* unmanaged<IntPtr, int*, IntPtr, IntPtr*, int>)V(dev, 5))(dev, d, 0, &o), "textura"); tex = o; Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, int>)V(dev, 7))(dev, tex, 0, &o), "textura"); srv = o; (tw, th) = (w, h);
            }
            IntPtr sf, t; Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(f, 6))(f, &sf), "imagen"); var a = QI(sf, "a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"); Rel(ref sf);
            var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); int hr = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(a, 3))(a, &g, &t); Rel(ref a); Ok(hr, "imagen");
            var b = stackalloc int[6] { 0, 0, 0, w, h, 1 }; ((delegate* unmanaged<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, int*, void>)V(ctx, 46))(ctx, tex, 0, 0, 0, 0, t, 0, b); Rel(ref t);
            ((delegate* unmanaged<IntPtr, IntPtr, void>)V(ctx, 54))(ctx, srv); return Has = true;
        }
        finally { Close(f); Rel(ref f); }
    }

    /// <summary>Zona de la pantalla que ocupa la capa.</summary>
    public void Place(RECT r, IntPtr under)
    {
        if (Hwnd == 0) Hwnd = Layer("EDeskX animación", 0x20 | 0x80000 | 8);
        if (!r.Equals(area)) { Native.SetWindowPos(Hwnd, 0, r.L, r.T, r.W, r.H, 0x14); if (r.W != area.W || r.H != area.H) { Rel(ref rtv); Rel(ref swap); } area = r; }
        if (under != 0) Native.SetWindowPos(Hwnd, under, 0, 0, 0, 0, 0x13);
    }
    /// <summary>Los 24 números van en el mismo orden que en el sombreador, a partir de "win".</summary>
    public void Draw(ReadOnlySpan<float> shape)
    {
        bool made = false; IntPtr o;
        if (swap == 0)
        {
            if (target == 0)
            {
                SetLayeredWindowAttributes(Hwnd, 0, 255, 2); Ok(((delegate* unmanaged<IntPtr, IntPtr, int, IntPtr*, int>)V(dcomp, 6))(dcomp, Hwnd, 1, &o), "composición"); target = o;
                Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(dcomp, 7))(dcomp, &o), "composición"); visual = o; Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)V(target, 3))(target, visual), "composición");
            }
            var d = stackalloc int[12] { area.W, area.H, 87, 0, 1, 0, 0x20, 2, 0, 3, 1, 0 }; IntPtr t;
            Ok(((delegate* unmanaged<IntPtr, IntPtr, int*, IntPtr, IntPtr*, int>)V(factory, 24))(factory, dev, d, 0, &o), "imagen"); swap = o; var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
            Ok(((delegate* unmanaged<IntPtr, uint, Guid*, IntPtr*, int>)V(swap, 9))(swap, 0, &g, &t), "imagen"); int hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, int>)V(dev, 9))(dev, t, 0, &o); Rel(ref t); Ok(hr, "imagen"); rtv = o; made = true;
        }
        var c = stackalloc float[28]; c[0] = area.L; c[1] = area.T; shape.CopyTo(new Span<float>(c + 4, 24)); c[24] = tw; c[25] = th;
        ((delegate* unmanaged<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)V(ctx, 48))(ctx, cb, 0, 0, c, 0, 0);
        IntPtr target0 = rtv, view = srv, buf = cb, sam = smp, none = 0; var zero = stackalloc float[4]; var vp = stackalloc float[6] { 0, 0, area.W, area.H, 0, 1 };
        ((delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)V(ctx, 33))(ctx, 1, &target0, 0); ((delegate* unmanaged<IntPtr, IntPtr, float*, void>)V(ctx, 50))(ctx, rtv, zero); ((delegate* unmanaged<IntPtr, uint, float*, void>)V(ctx, 44))(ctx, 1, vp);
        ((delegate* unmanaged<IntPtr, int, void>)V(ctx, 24))(ctx, 4); ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)V(ctx, 11))(ctx, vs, 0, 0); ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)V(ctx, 9))(ctx, ps, 0, 0);
        ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 16))(ctx, 0, 1, &buf); ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 10))(ctx, 0, 1, &sam); ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 8))(ctx, 0, 1, &view);
        ((delegate* unmanaged<IntPtr, uint, uint, void>)V(ctx, 13))(ctx, 3, 0);
        ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 8))(ctx, 0, 1, &none); ((delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)V(ctx, 33))(ctx, 1, &none, 0);
        try { Ok(((delegate* unmanaged<IntPtr, uint, uint, int>)V(swap, 8))(swap, 0, 0), "presentar"); } catch (Exception e) { Dispose(); Check(e); throw; }
        if (made) { Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)V(visual, 15))(visual, swap), "composición"); Ok(((delegate* unmanaged<IntPtr, int>)V(dcomp, 3))(dcomp), "composición"); Native.ShowWindow(Hwnd, 8); }
    }
    public void Dispose()
    {
        Uncapture(); Rel(ref srv); Rel(ref tex); Has = false;
        if (Hwnd != 0) { Native.ShowWindow(Hwnd, 0); Rel(ref rtv); Rel(ref visual); Rel(ref target); Rel(ref swap); DestroyWindow(Hwnd); Hwnd = 0; }
        if (thumb != 0) { DwmUnregisterThumbnail(thumb); thumb = 0; } if (stage != 0) { DestroyWindow(stage); stage = 0; }
    }
    static IntPtr Layer(string title, int ex) { var h = CreateWindowEx(0x08000000 | 0x80 | (title.EndsWith("ón") ? 0x200000 : 0) | ex, "Static", title, unchecked((int)0x88000000), 0, 0, 8, 8, 0, 0, 0, 0); if (h == 0) throw new InvalidOperationException("no se pudo crear la capa"); return h; }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("user32")] static extern bool GetWindowDisplayAffinity(IntPtr h, out uint a);
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr d, IntPtr s, out IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr t, void* p);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, long* s);
}
