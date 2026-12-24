using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
namespace EDeskX;

/// <summary>Un recipiente de líquido dentro de un panel de cristal, en unidades de la ventana.</summary>
public readonly record struct LiquidIn(string Id, float X, float Y, float W, float H, float Radius, float Level, bool Right, Color Top, Color Deep);

/// <summary>Pieza de cristal dentro de otra (botón, carpeta, selección). Clip: por encima de esa altura no se ve, para lo que se desplaza.</summary>
public readonly record struct Lens(float X, float Y, float W, float H, float Radius, float Show, float White, float Clip);

/// <summary>Una pieza de cristal: o bien una ventana propia bajo el panel, o una imagen para el editor.</summary>
public sealed class GlassSurface : IDisposable
{
    public IntPtr Hwnd; public Action<byte[], int, int> Ready;            // Ready: solo en el editor (llega desde el hilo de dibujo)
    internal RECT Win; internal float Scale = 1, X, Y, W, H, Radius, Blur, Refraction, Flow, Shadow, Opacity = 1, Dim = 1; internal Color Tint; internal LiquidIn[] Liquids = []; internal Lens[] Lenses = [];
    /// <summary>El editor aún no ha pintado la imagen anterior: no se prepara otra.</summary>
    public volatile bool Busy; internal byte[] Px;
    /// <summary>Enseña también las ventanas que tenga detrás, no solo el fondo de pantalla.</summary>
    public bool Through = true; internal Behind Back; internal bool Real; internal double Retry;
    internal bool Visible = true, Closed, Dirty = true; internal readonly List<(float x, float y, double t)> Ripples = [];
    // Solo los toca el hilo de dibujo:
    internal IntPtr Tex, Srv, Swap, Rtv, Target, Visual, Out, Staging; internal int Tw, Th, Sw, Sh; internal RECT Crop; internal double Born = -1;
    internal readonly Dictionary<string, Vessel> Vessels = [];
    internal class Vessel { public float Level, Pour, Energy, Clock; }

    public void Set(RECT win, double scale, Rect r, double radius, PanelConfig p, double opacity, LiquidIn[] liquids) => Set(win, scale, r, radius, p.GlassBlur, p.Refraction, p.GlassFlow, p.Shadow, Ui.Col(p.Background), opacity, liquids, null, p.GlassDim / 100);
    public void Set(RECT win, double scale, Rect r, double radius, double blur, double refraction, double flow, double shadow, Color tint, double opacity, LiquidIn[] liquids, Lens[] lenses = null, double dim = 1)
    {
        lenses ??= []; lock (Glass.Sync)
        {
            float x = (float)(r.X + r.Width / 2), y = (float)(r.Y + r.Height / 2), w = (float)r.Width / 2, h = (float)r.Height / 2;
            if (win.Equals(Win) && Scale == (float)scale && x == X && y == Y && w == W && h == H && Radius == (float)radius && Blur == (float)blur && Refraction == (float)refraction && Flow == (float)flow
                && Shadow == (float)shadow && Dim == (float)dim && Tint == tint && Opacity == (float)opacity && liquids.AsSpan().SequenceEqual(Liquids) && lenses.AsSpan().SequenceEqual(Lenses)) return;
            (Win, Scale, X, Y, W, H, Radius, Blur, Refraction, Flow, Shadow, Tint, Opacity, Liquids) = (win, (float)scale, x, y, w, h, (float)radius, (float)blur, (float)refraction, (float)flow, (float)shadow, tint, (float)opacity, liquids); Lenses = lenses; Dim = (float)dim;
            Dirty = true;
        }
        Glass.Wake();
    }
    public void Show(bool on) { lock (Glass.Sync) { if (Visible == on) return; Visible = on; Dirty = true; } if (Hwnd != 0) Native.ShowWindow(Hwnd, on ? 8 : 0); Glass.Wake(); }
    public void Ripple(double x, double y) { lock (Glass.Sync) { if (Ripples.Count >= 4) Ripples.RemoveAt(0); Ripples.Add(((float)x, (float)y, Glass.Now)); } Glass.Wake(); }
    public void Dispose() { lock (Glass.Sync) Closed = true; if (Hwnd != 0) { Behind.Own.TryRemove(Hwnd, out _); Native.ShowWindow(Hwnd, 0); Glass.DestroyWindow(Hwnd); Hwnd = 0; } Glass.Wake(); }
}

/// <summary>
/// Motor de cristal líquido. Un único hilo dibuja con Direct3D 11 todas las piezas, sobre el fondo de escritorio capturado en vivo
/// (Windows.Graphics.Capture, todo dentro de la tarjeta gráfica). Si no puede arrancar, los paneles usan el desenfoque normal.
/// </summary>
public static unsafe class Glass
{
    internal static readonly object Sync = new();
    public static bool Failed { get; private set; }
    public static event Action Broken;
    /// <summary>Fondo fijo en lugar del escritorio (solo lo usa la autoprueba).</summary>
    public static (RECT area, byte[] bgra)? Picture;
    public static int Frames, Fps = 30; public static bool Live { get; private set; }
    static readonly List<GlassSurface> surfaces = []; static readonly Queue<(RECT r, TaskCompletionSource<byte[]> t)> snaps = [];
    static readonly Stopwatch clock = Stopwatch.StartNew(); static Thread thread; static IntPtr wake, timer;
    public static double Now => clock.Elapsed.TotalSeconds;

    // ---------- Para el resto del programa ----------
    public static GlassSurface Create(bool window, bool top, string title = "EDeskX cristal")
    {
        var s = new GlassSurface();
        if (window)
        {
            Register();
            // Deja pasar los clics (0x20 + 0x80000) y no tiene imagen propia (0x200000): la pone DirectComposition.
            s.Hwnd = CreateWindowEx(0x08000000 | 0x80 | 0x20 | 0x80000 | 0x200000 | (top ? 8 : 0), "EDeskX.Cristal", title, unchecked((int)0x88000000), 0, 0, 8, 8, 0, 0, 0, 0);
            SetLayeredWindowAttributes(s.Hwnd, 0, 255, 2); Behind.Own[s.Hwnd] = true;
        }
        lock (Sync)
        {
            surfaces.Add(s);
            if (thread == null)
            {
                wake = CreateEvent(0, false, false, null); timer = CreateWaitableTimerEx(0, null, 2, 0x1F0003);
                thread = new Thread(Loop) { IsBackground = true, Name = "cristal", Priority = ThreadPriority.AboveNormal }; thread.Start();
            }
        }
        return s;
    }
    internal static void Wake() { if (wake != 0) SetEvent(wake); }
    /// <summary>Imagen BGRA de una zona del escritorio, sin ventanas. Null si no hay captura.</summary>
    public static Task<byte[]> Snapshot(RECT r)
    {
        var t = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously); lock (Sync) snaps.Enqueue((r, t)); Wake();
        Task.Delay(3000).ContinueWith(_ => t.TrySetResult(null)); return t.Task;
    }

    // ---------- Hilo de dibujo ----------
    static IntPtr dev, ctx, vs, ps, cb, smp, dcomp, factory, dx;
    static IntPtr pool, session, frame, item; static IntPtr desk; static RECT deskRc; static double looked = -10;
    static readonly float[] scene = new float[SceneFloats]; const int Max = 12, MaxLens = 40, SceneFloats = 40 + Max * 16 + 4 + MaxLens * 8;

    static void Loop()
    {
        RoInitialize(1); int fails = 0; bool worked = false; double last = Now;
        while (true)
        {
            try
            {
                if (dev == 0) { Init(); looked = -10; }
                GlassSurface[] all; lock (Sync) all = [.. surfaces];
                foreach (var s in all.Where(s => s.Closed)) { Free(s); lock (Sync) surfaces.Remove(s); }
                all = [.. all.Where(s => !s.Closed)];
                foreach (var s in all) if (!s.Visible && s.Back != null) { s.Back.Dispose(); s.Back = null; }   // oculto (p. ej. con un juego): que no gaste nada
                bool any = all.Any(s => s.Visible) || snaps.Count > 0; double now = Now; float dt = (float)Math.Min(now - last, .1); last = now;
                bool fresh = any && Backdrop(now), moving = false;
                if (any && Live) Snaps();
                Behind.Scan([.. all.Where(Sees).Select(s => Zone(s, 80))]);
                foreach (var s in all) if (s.Visible && Live) try { moving |= Draw(s, now, dt, fresh); } catch when (s.Closed) { }   // se cerró a medio dibujar
                fails = 0; worked |= Live;
                // Quieto y sin cambios: solo se mira de vez en cuando si el fondo ha cambiado.
                bool rush = now < Behind.Busy;   // con una ventana moviéndose detrás, al ritmo de la pantalla
                if (!any) Wait(1, 0xFFFFFFFF);
                else if (!moving && !rush) Wait(1, Live ? 60u : 15u);
                else Pause(1.0 / (rush ? 60 : Math.Clamp(Fps, 5, 60)) - (Now - now));
            }
            catch (Exception e)
            {
                // Lo normal aquí es que se haya reiniciado el controlador gráfico: se rehace todo.
                Log.Write("Cristal: " + e.Message); Drop();
                if (++fails >= (worked ? 30 : 4)) { Failed = true; Live = false; lock (Sync) { while (snaps.TryDequeue(out var q)) q.t.TrySetResult(null); } Broken?.Invoke(); return; }
                Thread.Sleep(Math.Min(150 * fails, 2000));
            }
        }
    }
    static void Pause(double sec)
    {
        if (sec <= 0) return; long due = -(long)(sec * 1e7); SetWaitableTimer(timer, &due, 0, 0, 0, false);
        Wait(2, 200);   // un cambio (p. ej. el dock creciendo) se dibuja sin esperar
    }
    /// <summary>Espera atendiendo los mensajes de las ventanas de este hilo (Behind): si no, los avisos generales de Windows se quedarían colgados.</summary>
    static void Wait(uint n, uint ms)
    {
        var h = stackalloc IntPtr[2]; h[0] = wake; h[1] = timer; MsgWaitForMultipleObjectsEx(n, h, ms, 0x4FF, 4);
        var m = stackalloc long[8]; while (PeekMessage(m, 0, 0, 0, 1)) DispatchMessage(m);
    }
    static bool Sees(GlassSurface s) => s.Through && s.Hwnd != 0 && s.Visible && Picture == null;
    static RECT Zone(GlassSurface s, int m) { lock (Sync) return new RECT { L = s.Win.L - m, T = s.Win.T - m, R = s.Win.R + m, B = s.Win.B + m }; }

    static void Init()
    {
        if (Environment.GetEnvironmentVariable("EDESKX_SIN_CRISTAL") == "1") throw new InvalidOperationException("desactivado a mano");
        int lvl = 0xB000, got; IntPtr d, c;
        if (D3D11CreateDevice(0, 1, 0, 0x20, &lvl, 1, 7, &d, &got, &c) < 0) Ok(D3D11CreateDevice(0, 5, 0, 0x20, &lvl, 1, 7, &d, &got, &c), "Direct3D"); (dev, ctx) = (d, c);
        var src = new StreamReader(typeof(Glass).Assembly.GetManifestResourceStream("glass.hlsl")).ReadToEnd();
        vs = Shader(dev, src, "vs", "vs_5_0", 12); ps = Shader(dev, src, "ps", "ps_5_0", 15);
        var bd = stackalloc int[6] { SceneFloats * 4, 0, 4, 0, 0, 0 }; IntPtr o; Ok(((delegate* unmanaged<IntPtr, int*, IntPtr, IntPtr*, int>)V(dev, 3))(dev, bd, 0, &o), "búfer"); cb = o;
        var sd = stackalloc int[13]; sd[0] = 0x15; sd[1] = sd[2] = sd[3] = 2; sd[5] = 1; sd[6] = 1; ((float*)sd)[12] = float.MaxValue;   // lineal con espejo en los bordes
        Ok(((delegate* unmanaged<IntPtr, int*, IntPtr*, int>)V(dev, 23))(dev, sd, &o), "muestreo"); smp = o;
        dx = QI(dev, "54ec77fa-1377-44e6-8c32-88fd5f44c84c"); IntPtr ad; Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(dx, 7))(dx, &ad), "adaptador");
        var g = new Guid("50c83a1c-e072-4c48-87b0-3630fa36a6d0"); int hr = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(ad, 6))(ad, &g, &o); Rel(ref ad); Ok(hr, "DXGI"); factory = o;
        g = new Guid("c37ea93a-e7aa-450d-b16f-9746cb0407f3"); Ok(DCompositionCreateDevice(dx, &g, &o), "composición"); dcomp = o;
    }
    internal static IntPtr Shader(IntPtr dev, string src, string entry, string target, int slot)
    {
        var b = Encoding.UTF8.GetBytes(src); IntPtr code, err, sh; int hr;
        fixed (byte* p = b) hr = D3DCompile(p, b.Length, "glass.hlsl", 0, 0, entry, target, 1 << 15, 0, &code, &err);
        if (hr < 0) { var m = err != 0 ? Marshal.PtrToStringAnsi((IntPtr)((delegate* unmanaged<IntPtr, void*>)V(err, 3))(err)) : ""; throw new InvalidOperationException("sombreador: " + m); }
        var data = ((delegate* unmanaged<IntPtr, void*>)V(code, 3))(code); var n = ((delegate* unmanaged<IntPtr, nint>)V(code, 4))(code);
        hr = ((delegate* unmanaged<IntPtr, void*, nint, IntPtr, IntPtr*, int>)V(dev, slot))(dev, data, n, 0, &sh); Rel(ref code); Rel(ref err); Ok(hr, "sombreador"); return sh;
    }
    static IntPtr Texture(int w, int h, bool mips, int bind, bool read, byte[] px = null)
    {
        var d = stackalloc int[11] { w, h, mips ? 0 : 1, 1, 87, 1, 0, read ? 3 : 0, bind, read ? 0x20000 : 0, mips ? 1 : 0 };
        IntPtr t; Ok(((delegate* unmanaged<IntPtr, int*, IntPtr, IntPtr*, int>)V(dev, 5))(dev, d, 0, &t), "textura");
        if (px != null) fixed (byte* p = px) ((delegate* unmanaged<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)V(ctx, 48))(ctx, t, 0, 0, p, (uint)w * 4, 0);
        return t;
    }
    static void Copy(IntPtr dst, IntPtr src, RECT r) { var b = stackalloc int[6] { r.L, r.T, 0, r.R, r.B, 1 }; ((delegate* unmanaged<IntPtr, IntPtr, uint, uint, uint, uint, IntPtr, uint, int*, void>)V(ctx, 46))(ctx, dst, 0, 0, 0, 0, src, 0, b); }

    // ---------- Fondo del escritorio ----------
    /// <summary>Recoge la última imagen del escritorio. Devuelve true si hay una nueva.</summary>
    static bool Backdrop(double now)
    {
        if (Picture is { } pic)
        {
            if (Live && frame != 0) return false;
            deskRc = pic.area; frame = Texture(pic.area.W, pic.area.H, false, 8, false, pic.bgra); return Live = true;
        }
        if (now - looked > 2)
        {
            looked = now; var h = Native.FindWindow("Progman", null);
            if (h == 0 || !Native.GetWindowRect(h, out var r)) { StopCapture(); return false; }
            if (h != desk || !r.Equals(deskRc) || pool == 0) { StopCapture(); StartCapture(h, r); }
        }
        bool fresh = false;
        while (pool != 0)
        {
            IntPtr f = 0; if (((delegate* unmanaged<IntPtr, IntPtr*, int>)V(pool, 7))(pool, &f) < 0 || f == 0) break;
            CloseFrame(); frame = f; fresh = true;
        }
        if (fresh) Live = true; return fresh;
    }
    static void StartCapture(IntPtr h, RECT r) { Capture(h, r.W, r.H, out item, out pool, out session); (desk, deskRc) = (h, r); }
    internal static void Capture(IntPtr h, int w, int hh, out IntPtr item, out IntPtr pool, out IntPtr session)
    {
        item = pool = session = 0;
        IntPtr d, o; Ok(CreateDirect3D11DeviceFromDXGIDevice(dx, &d), "captura"); var rt = QI(d, "a37624ab-8d5f-4650-9d3e-9eae3d9bc670"); Rel(ref d);
        var fac = Factory("Windows.Graphics.Capture.GraphicsCaptureItem", "3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
        var g = new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760"); int hr = ((delegate* unmanaged<IntPtr, IntPtr, Guid*, IntPtr*, int>)V(fac, 3))(fac, h, &g, &o); Rel(ref fac); Ok(hr, "captura de la ventana"); item = o;
        fac = Factory("Windows.Graphics.Capture.Direct3D11CaptureFramePool", "589b103f-6bbc-5df5-a991-02e28b3b66d5");
        hr = ((delegate* unmanaged<IntPtr, IntPtr, int, int, POINT, IntPtr*, int>)V(fac, 6))(fac, rt, 87, 2, new POINT { X = w, Y = hh }, &o); Rel(ref fac); Rel(ref rt); Ok(hr, "captura"); pool = o;
        Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)V(pool, 10))(pool, item, &o), "captura"); session = o;
        // Sin puntero del ratón y sin el marco amarillo que Windows pone a lo capturado.
        foreach (var id in new[] { "2c39ae40-7d2e-5044-804e-8b6799d4cf9e", "f2cdd966-22ae-5ea1-9596-3a289344c3be" })
            if (TryQI(session, id, out var s2)) { ((delegate* unmanaged<IntPtr, byte, int>)V(s2, 7))(s2, 0); Rel(ref s2); }
        Ok(((delegate* unmanaged<IntPtr, int>)V(session, 6))(session), "captura");
    }
    internal static void Close(IntPtr o) { if (o != 0 && TryQI(o, "30d5a829-7fa4-4026-83bb-d75bae4ea99e", out var c)) { ((delegate* unmanaged<IntPtr, int>)V(c, 6))(c); Rel(ref c); } }
    static void CloseFrame() { if (Picture == null) Close(frame); Rel(ref frame); }
    static void StopCapture() { CloseFrame(); Close(session); Rel(ref session); Close(pool); Rel(ref pool); Rel(ref item); desk = 0; }
    static IntPtr FrameTexture() { if (Picture == null) return FrameTexture(frame); ((delegate* unmanaged<IntPtr, uint>)V(frame, 1))(frame); return frame; }
    internal static IntPtr FrameTexture(IntPtr frame)
    {
        IntPtr s, t; Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(frame, 6))(frame, &s), "imagen"); var a = QI(s, "a9b3d012-3df2-4ee3-b8d1-8695f457d3c1"); Rel(ref s);
        var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); int hr = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(a, 3))(a, &g, &t); Rel(ref a); Ok(hr, "imagen"); return t;
    }
    static RECT Clip(RECT r)
    {
        int W = deskRc.W, H = deskRc.H; var q = new RECT { L = Math.Clamp(r.L - deskRc.L, 0, W), T = Math.Clamp(r.T - deskRc.T, 0, H), R = Math.Clamp(r.R - deskRc.L, 0, W), B = Math.Clamp(r.B - deskRc.T, 0, H) }; return q;
    }
    static void Snaps()
    {
        while (true)
        {
            (RECT r, TaskCompletionSource<byte[]> t) q; lock (Sync) if (!snaps.TryDequeue(out q)) return;
            var c = Clip(q.r); if (c.W < 1 || c.H < 1) { q.t.TrySetResult(null); continue; }
            var st = Texture(c.W, c.H, false, 0, true); var f = FrameTexture(); Copy(st, f, c); Rel(ref f); q.t.TrySetResult(Read(st, c.W, c.H)); Rel(ref st);
        }
    }
    static byte[] Read(IntPtr tex, int w, int h, byte[] reuse = null)
    {
        var m = stackalloc long[2]; Ok(((delegate* unmanaged<IntPtr, IntPtr, uint, int, uint, void*, int>)V(ctx, 14))(ctx, tex, 0, 1, 0, m), "lectura");
        var o = reuse?.Length == w * h * 4 ? reuse : new byte[w * h * 4]; int pitch = (int)(m[1] & 0xFFFFFFFF); fixed (byte* p = o) for (int y = 0; y < h; y++) Buffer.MemoryCopy((byte*)m[0] + (long)y * pitch, p + (long)y * w * 4, w * 4, w * 4);
        ((delegate* unmanaged<IntPtr, IntPtr, uint, void>)V(ctx, 15))(ctx, tex, 0); return o;
    }

    // ---------- Dibujo de una pieza ----------
    /// <summary>Devuelve true si hay algo en movimiento y conviene seguir dibujando.</summary>
    static bool Draw(GlassSurface s, double now, float dt, bool fresh)
    {
        RECT win; float sc, x, y, w, h, rad, blur, refr, flow, shadow, op, dim; Color tint; LiquidIn[] liq; Lens[] len; bool dirty; (float x, float y, double t)[] rip;
        lock (Sync)
        {
            (win, sc, x, y, w, h, rad, blur, refr, flow, shadow, op, tint, liq, dirty) = (s.Win, s.Scale, s.X, s.Y, s.W, s.H, s.Radius, s.Blur, s.Refraction, s.Flow, s.Shadow, s.Opacity, s.Tint, s.Liquids, s.Dirty); s.Dirty = false; len = s.Lenses; dim = s.Dim;
            s.Ripples.RemoveAll(r => now - r.t > 3); rip = [.. s.Ripples];
        }
        if (win.W < 1 || win.H < 1 || s.Closed) return false;
        if (s.Busy) { lock (Sync) s.Dirty |= dirty; return true; }
        if (s.Born < 0) s.Born = now; float life = s.Ready != null ? 1 : (float)Math.Min(1, (now - s.Born) / .25);
        bool moving = flow > 0 || liq.Length > 0 || rip.Length > 0 || life < 1;
        // Si hay ventanas detrás, la imagen buena es la recompuesta; si no, basta con el fondo de pantalla.
        const int M = 80; bool real = false, news = false;
        if (Sees(s) && now > s.Retry) try
        {
            var all = Zone(s, M); int near = (int)(16 * sc); var items = Behind.Under(s.Hwnd, new RECT { L = win.L + (int)((x - w) * sc) - near, T = win.T + (int)((y - h) * sc) - near, R = win.L + (int)((x + w) * sc) + near, B = win.T + (int)((y + h) * sc) + near }, all);
            if (items.Count > 0) { news = (s.Back ??= new()).Update(all, items, desk, deskRc, now); real = s.Back.Has; }
            else if (s.Back != null && now - s.Back.Used > 3) { s.Back.Dispose(); s.Back = null; }
        }
        catch (Exception e) { Log.Write("Cristal, ventanas de detrás: " + e.Message); s.Back?.Dispose(); s.Back = null; s.Retry = now + 10; }
        if (real) fresh = news; if (real != s.Real) { s.Real = real; fresh = true; }
        if (!dirty && !fresh && !moving) return false;

        // El trozo de escritorio que hay detrás, con margen para lo que se curva hacia dentro.
        var crop = Clip(new RECT { L = win.L - M, T = win.T - M, R = win.R + M, B = win.B + M });
        if (crop.W < 1 || crop.H < 1) return false;
        if (fresh || !crop.Equals(s.Crop) || s.Tex == 0)
        {
            if (s.Tex == 0 || s.Tw != crop.W || s.Th != crop.H)
            {
                Rel(ref s.Srv); Rel(ref s.Tex); s.Tex = Texture(crop.W, crop.H, true, 0x28, false); (s.Tw, s.Th) = (crop.W, crop.H);
                IntPtr v; Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, int>)V(dev, 7))(dev, s.Tex, 0, &v), "textura"); s.Srv = v;
            }
            IntPtr f; if (real) { int ox = deskRc.L - s.Back.Area.L, oy = deskRc.T - s.Back.Area.T; f = s.Back.Texture(); Copy(s.Tex, f, new RECT { L = crop.L + ox, T = crop.T + oy, R = crop.R + ox, B = crop.B + oy }); }
            else { f = FrameTexture(); Copy(s.Tex, f, crop); }
            Rel(ref f); ((delegate* unmanaged<IntPtr, IntPtr, void>)V(ctx, 54))(ctx, s.Srv); s.Crop = crop;
        }
        bool resized = Targets(s, win.W, win.H); Frames++;

        float t = (float)(now % 21600); var c = scene; Array.Clear(c); int i = 0;
        void F(float a, float b, float d, float e) { c[i++] = a; c[i++] = b; c[i++] = d; c[i++] = e; }
        void Col(Color q, float a) => F(q.R / 255f, q.G / 255f, q.B / 255f, a);
        int n = Math.Min(liq.Length, Max);
        F(t, sc, flow, life * op); F(win.L - deskRc.L - crop.L, win.T - deskRc.T - crop.T, crop.W, crop.H); F(x, y, w, h); F(rad, blur, refr, 1); Col(tint, tint.A / 255f);
        F(shadow, n, -2.2f + .35f * MathF.Sin(t * .23f), .35f * Math.Min(flow, 2));
        for (int k = 0; k < 4; k++) if (k < rip.Length) F(rip[k].x, rip[k].y, (float)(now - rip[k].t), 1); else F(0, 0, 0, 0);
        foreach (var l in liq.Take(n))
        {
            var v = Step(s, l, dt); F(l.X, l.Y, l.W, l.H); F(l.Radius, v.Level, v.Energy, l.Right ? 1 : 0); Col(l.Top, l.Top.A / 255f); Col(l.Deep, v.Clock);
        }
        i = 40 + Max * 16; int nl = Math.Min(len.Length, MaxLens); F(nl, dim, 0, 0); foreach (var l in len.Take(nl)) { F(l.X, l.Y, l.W, l.H); F(l.Radius, l.Show, l.White, l.Clip); }
        fixed (float* p = c) ((delegate* unmanaged<IntPtr, IntPtr, uint, IntPtr, void*, uint, uint, void>)V(ctx, 48))(ctx, cb, 0, 0, p, 0, 0);
        IntPtr rtv = s.Rtv, srv = s.Srv, b0 = cb, s0 = smp, none = 0; var zero = stackalloc float[4];
        ((delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)V(ctx, 33))(ctx, 1, &rtv, 0); ((delegate* unmanaged<IntPtr, IntPtr, float*, void>)V(ctx, 50))(ctx, rtv, zero);
        // Solo se dibuja la zona de la pieza y su sombra, no toda la ventana.
        float g = shadow * 1.3f + 3; float vx = MathF.Max(0, MathF.Floor((x - w - g) * sc)), vy = MathF.Max(0, MathF.Floor((y - h - g) * sc)), vr = MathF.Min(win.W, MathF.Ceiling((x + w + g) * sc)), vb = MathF.Min(win.H, MathF.Ceiling((y + h + g) * sc));
        if (vr > vx && vb > vy && op > 0)
        {
            // El triángulo cubre el recorte; SV_Position sigue siendo la posición en la ventana.
            var vp = stackalloc float[6] { vx, vy, vr - vx, vb - vy, 0, 1 }; ((delegate* unmanaged<IntPtr, uint, float*, void>)V(ctx, 44))(ctx, 1, vp);
            ((delegate* unmanaged<IntPtr, int, void>)V(ctx, 24))(ctx, 4); ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)V(ctx, 11))(ctx, vs, 0, 0); ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, uint, void>)V(ctx, 9))(ctx, ps, 0, 0);
            ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 16))(ctx, 0, 1, &b0); ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 10))(ctx, 0, 1, &s0); ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 8))(ctx, 0, 1, &srv);
            ((delegate* unmanaged<IntPtr, uint, uint, void>)V(ctx, 13))(ctx, 3, 0);
            ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)V(ctx, 8))(ctx, 0, 1, &none);
        }
        ((delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)V(ctx, 33))(ctx, 1, &none, 0);
        if (s.Hwnd != 0 && s.Swap != 0)
        {
            Ok(((delegate* unmanaged<IntPtr, uint, uint, int>)V(s.Swap, 8))(s.Swap, 0, 0), "presentar");
            if (resized) { Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)V(s.Visual, 15))(s.Visual, s.Swap), "composición"); Ok(((delegate* unmanaged<IntPtr, int>)V(dcomp, 3))(dcomp), "composición"); }
        }
        else if (s.Ready != null && s.Out != 0) { Copy(s.Staging, s.Out, new RECT { R = win.W, B = win.H }); s.Busy = true; s.Ready(s.Px = Read(s.Staging, win.W, win.H, s.Px), win.W, win.H); }
        return moving;
    }
    /// <summary>Como en Monix: el líquido pesa. Arranca suave, nunca corre y se asienta sin rebotar.</summary>
    static GlassSurface.Vessel Step(GlassSurface s, LiquidIn l, float dt)
    {
        float goal = Math.Clamp(l.Level, 0, 1), want = .15f + goal * .7f;
        if (!s.Vessels.TryGetValue(l.Id, out var v)) s.Vessels[l.Id] = v = new() { Level = goal, Energy = want };
        int n = Math.Max(1, (int)MathF.Ceiling(dt / .008f)); float h = dt / n;
        for (int i = 0; i < n; i++) { v.Pour = Math.Clamp(v.Pour + ((goal - v.Level) * 3.24f - v.Pour * 3.6f) * h, -.25f, .25f); v.Level = Math.Clamp(v.Level + v.Pour * h, 0, 1); }
        v.Energy += (want - v.Energy) * (1 - MathF.Exp(-dt * .8f)); v.Clock = (v.Clock + v.Energy * dt) % 21600; return v;
    }
    static bool Targets(GlassSurface s, int w, int h)
    {
        if (s.Rtv != 0 && s.Sw == w && s.Sh == h) return false;
        Rel(ref s.Rtv); Rel(ref s.Swap); Rel(ref s.Out); Rel(ref s.Staging); (s.Sw, s.Sh) = (w, h); IntPtr o, tex;
        if (s.Ready == null)
        {
            if (s.Target == 0)
            {
                Ok(((delegate* unmanaged<IntPtr, IntPtr, int, IntPtr*, int>)V(dcomp, 6))(dcomp, s.Hwnd, 1, &o), "composición"); s.Target = o; Ok(((delegate* unmanaged<IntPtr, IntPtr*, int>)V(dcomp, 7))(dcomp, &o), "composición"); s.Visual = o;
                Ok(((delegate* unmanaged<IntPtr, IntPtr, int>)V(s.Target, 3))(s.Target, s.Visual), "composición");
            }
            var d = stackalloc int[12] { w, h, 87, 0, 1, 0, 0x20, 2, 0, 3, 1, 0 };   // BGRA con transparencia, dos imágenes
            Ok(((delegate* unmanaged<IntPtr, IntPtr, int*, IntPtr, IntPtr*, int>)V(factory, 24))(factory, dev, d, 0, &o), "imagen"); s.Swap = o;
            var g = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); Ok(((delegate* unmanaged<IntPtr, uint, Guid*, IntPtr*, int>)V(s.Swap, 9))(s.Swap, 0, &g, &tex), "imagen");
        }
        else { s.Staging = Texture(w, h, false, 0, true); tex = s.Out = Texture(w, h, false, 0x20, false); ((delegate* unmanaged<IntPtr, uint>)V(tex, 1))(tex); }
        int hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, IntPtr*, int>)V(dev, 9))(dev, tex, 0, &o); Rel(ref tex); Ok(hr, "imagen"); s.Rtv = o; return true;
    }
    static void Free(GlassSurface s) { s.Back?.Dispose(); s.Back = null; Rel(ref s.Rtv); Rel(ref s.Swap); Rel(ref s.Out); Rel(ref s.Staging); Rel(ref s.Srv); Rel(ref s.Tex); Rel(ref s.Visual); Rel(ref s.Target); s.Dirty = true; }
    static void Drop()
    {
        lock (Sync) foreach (var s in surfaces) Free(s);
        StopCapture(); Live = false; Rel(ref dcomp); Rel(ref factory); Rel(ref dx); Rel(ref smp); Rel(ref cb); Rel(ref ps); Rel(ref vs); Rel(ref ctx); Rel(ref dev);
    }

    // ---------- COM a mano (sin dependencias). Los números son la posición del método en cada interfaz. ----------
    internal static void* V(IntPtr o, int slot) => (*(void***)o)[slot];
    internal static void Rel(ref IntPtr o) { if (o == 0) return; ((delegate* unmanaged<IntPtr, uint>)V(o, 2))(o); o = 0; }
    internal static bool TryQI(IntPtr o, string id, out IntPtr r) { var g = new Guid(id); IntPtr q; bool ok = ((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)V(o, 0))(o, &g, &q) >= 0; r = ok ? q : 0; return ok; }
    internal static IntPtr QI(IntPtr o, string id) => TryQI(o, id, out var r) ? r : throw new InvalidOperationException("interfaz no disponible " + id);
    internal static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"{what}: 0x{hr:X8}"); }
    internal static IntPtr Factory(string cls, string id) { IntPtr s, f; var g = new Guid(id); WindowsCreateString(cls, cls.Length, &s); int hr = RoGetActivationFactory(s, &g, &f); WindowsDeleteString(s); Ok(hr, cls); return f; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASSEX { public int cb, style; public IntPtr proc; public int a, b; public IntPtr inst, icon, cursor, brush; public string menu, name; public IntPtr sm; }
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l); static readonly WndProc proc = DefWindowProc; static bool registered;
    static void Register() { if (registered) return; registered = true; var c = new WNDCLASSEX { cb = Marshal.SizeOf<WNDCLASSEX>(), proc = Marshal.GetFunctionPointerForDelegate(proc), name = "EDeskX.Cristal" }; RegisterClassEx(ref c); }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] internal static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("d3d11")] internal static extern int D3D11CreateDevice(IntPtr a, int type, IntPtr sw, int flags, int* lv, int n, int sdk, IntPtr* dev, int* got, IntPtr* ctx);
    [DllImport("d3d11")] internal static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dx, IntPtr* o);
    [DllImport("dcomp")] internal static extern int DCompositionCreateDevice(IntPtr dx, Guid* g, IntPtr* o);
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] internal static extern int D3DCompile(byte* src, nint n, string name, IntPtr def, IntPtr inc, string entry, string target, int f1, int f2, IntPtr* code, IntPtr* err);
    [DllImport("combase")] internal static extern int RoInitialize(int t);
    [DllImport("combase")] static extern int RoGetActivationFactory(IntPtr cls, Guid* g, IntPtr* o);
    [DllImport("combase", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, IntPtr* o);
    [DllImport("combase")] static extern int WindowsDeleteString(IntPtr s);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateEvent(IntPtr a, bool manual, bool on, string n);
    [DllImport("kernel32")] static extern bool SetEvent(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, EntryPoint = "CreateWaitableTimerExW")] static extern IntPtr CreateWaitableTimerEx(IntPtr a, string n, int f, int access);
    [DllImport("kernel32")] static extern bool SetWaitableTimer(IntPtr h, long* due, int period, IntPtr f, IntPtr a, bool resume);
    [DllImport("user32")] static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr* h, uint ms, uint mask, uint f);
    [DllImport("user32", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(void* m, IntPtr h, uint a, uint b, uint rm);
    [DllImport("user32", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(void* m);
}
