using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
namespace EDeskX;

/// <summary>Icono del dock por el que entra o sale una ventana. Line: borde interior del panel, en píxeles de pantalla.</summary>
public record DockSpot(RECT Icon, Edge Edge, int Line, IntPtr Under, IntPtr Mon, Action Splash);

/// <summary>
/// Animaciones al abrir, esconder y recuperar ventanas de cualquier programa. No toca su contenido: enseña encima su imagen (Warp), dibujada con la
/// tarjeta gráfica, y mientras tanto la ventana real espera oculta. Donde no se pueda capturar, usa la miniatura de Windows cortada en tiras.
/// Si EDeskX se cerrara a medias, el vigilante vuelve a mostrar lo que estuviera esperando.
/// </summary>
public static unsafe class WindowFx
{
    class Anim
    {
        public IntPtr H, Over; public bool In, Genie, Held, Wait, Late; public double Q, Ms; public long Born; public RECT Rect, Mon; public DockSpot Spot; public Task<DockSpot> Ask;
        public IntPtr[] Th = []; public THUMB[] Last = []; public int Sw, Sh, Ends; public Warp W; public bool Ask6, Shown;
    }
    static string FilePath => Path.Combine(Config.Dir, "ventanas-en-espera.txt");
    static readonly ConcurrentDictionary<IntPtr, RECT> bounds = []; static readonly ConcurrentQueue<(IntPtr h, bool back)> asked = []; static readonly ConcurrentDictionary<IntPtr, string> held = [];   // cómo devolverla a la vista: vacío, o sus valores de transparencia
    static readonly List<Anim> anims = []; static readonly HashSet<IntPtr> known = [];
    static Thread thread; static IntPtr wake, views; static volatile bool stop; static HideFx hide; static ShowFx show; static double ms = 420; static bool native; static WinEventProcRef proc;
    delegate void WinEventProcRef(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    public static Func<IntPtr, DockSpot> Where = Manager.Spot; public static readonly List<double> Beats = []; public static bool Drawn;
    public static bool Idle => anims.Count == 0 && asked.IsEmpty;
    public static int Played, Frames; public static double Worst;   // para las pruebas

    // ---------- Para el resto del programa ----------
    public static bool On => thread != null && !stop;
    /// <summary>Una ventana que está esperando a que acabe su animación sigue contando como abierta.</summary>
    public static bool Holds(IntPtr h) => held.ContainsKey(h);
    public static void Note(IntPtr h) { if (On && !Native.IsIconic(h) && Bounds(h) is { W: > 40, H: > 20 } r && !Native.IsIconic(h)) bounds[h] = r; }
    public static void Apply(Config c)
    {
        (hide, show, ms) = (c.HideFx, c.ShowFx, Math.Clamp(c.WindowMs, 100, 2000));
        if (hide == HideFx.Ninguno && show == ShowFx.Ninguno) { Stop(); return; }
        if (thread != null) return;
        stop = false; int* a = stackalloc int[2]; a[0] = 8; native = SystemParametersInfo(0x48, 8, a, 0) && a[1] != 0;
        wake = CreateEvent(0, false, false, null); thread = new Thread(Loop) { IsBackground = true, Name = "ventanas", Priority = ThreadPriority.AboveNormal }; thread.SetApartmentState(ApartmentState.MTA); thread.Start();
    }
    public static void Stop() { var t = thread; if (t == null) return; stop = true; SetEvent(wake); t.Join(1500); thread = null; }
    /// <summary>Esconder desde el dock: la animación se pone delante antes de minimizar, así no hay ni un parpadeo.</summary>
    public static void Minimize(IntPtr h) { if (!On || hide == HideFx.Ninguno) { Native.Minimize(h); return; } asked.Enqueue((h, false)); SetEvent(wake); }
    /// <summary>Recuperar desde el dock: se anima la última imagen de la ventana y la real aparece al llegar a su sitio.</summary>
    public static bool Restore(IntPtr h) { if (!On || hide == HideFx.Ninguno || !bounds.ContainsKey(h)) return false; asked.Enqueue((h, true)); SetEvent(wake); return true; }
    /// <summary>Lo llama el vigilante (y el arranque) por si algo quedó oculto.</summary>
    public static void Rescue()
    {
        try
        {
            if (!File.Exists(FilePath)) return; CoInitializeEx(0, 0);
            var all = File.ReadAllLines(FilePath); File.Delete(FilePath);   // se borra antes: si algo fallara aquí, no se repetiría en cada arranque
            foreach (var l in all)
            {
                var p = l.Split(' ', 2); if (!nint.TryParse(p[0], out var h) || !IsWindow(h)) continue;
                int hr = 0; for (int i = 0; i < 20 && (hr = Uncover(h, p.Length > 1 ? p[1] : "")) < 0; i++) Thread.Sleep(100); Log.Write($"Ventana {h} devuelta a la vista ({hr:X})");
            }
        }
        catch (Exception e) { Log.Write("Ventanas en espera: " + e.Message); }
    }

    // ---------- Hilo ----------
    static void Loop()
    {
        CoInitializeEx(0, 0); var hooks = new List<IntPtr>();
        try
        {
            Examine(); if (stop) return; Warp.Ready();
            known.Clear(); Native.EnumWindows((h, _) => { if (Native.IsWindowVisible(h)) { known.Add(h); if (!Native.Cloaked(h) && Eligible(h)) Seen(h); } return true; }, 0);
            proc = (_, ev, h, obj, child, _, _) => { if (obj == 0 && child == 0 && h != 0) try { Event(ev, h); } catch (Exception e) { Log.Write("Animación: " + e.Message); } };
            foreach (var (a, b) in new[] { (0x16u, 0x17u), (0x8001u, 0x8003u), (0x8018u, 0x8018u) }) hooks.Add(SetWinEventHook(a, b, 0, proc, 0, 0, 2));
            long last = Stopwatch.GetTimestamp(); int fails = 0;
            while (!stop)
            {
                while (PeekMessage(out var m, 0, 0, 0, 1)) DispatchMessage(ref m);
                while (asked.TryDequeue(out var q)) Start(q.h, q.back, true);
                long now = Stopwatch.GetTimestamp(), beat = NextFrame(now); double dt = Math.Clamp((beat - last) * 1000.0 / Stopwatch.Frequency, 0, 50); last = beat;
                if (anims.Count == 0) { Note(Native.GetForegroundWindow()); var w = wake; MsgWaitForMultipleObjectsEx(1, &w, 100, 0x4FF, 4); last = NextFrame(Stopwatch.GetTimestamp()); continue; }
                foreach (var a in anims.ToList())
                    try { if (!Step(a, dt)) { End(a); anims.Remove(a); } }
                    catch (Exception e) { Log.Write("Animación: " + e.Message); End(a); anims.Remove(a); if (++fails > 5) { stop = true; } }
                Frames++; if (Beats.Count < 5000) Beats.Add(dt); Worst = Math.Max(Worst, (Stopwatch.GetTimestamp() - now) * 1000.0 / Stopwatch.Frequency);
                DwmFlush();
            }
        }
        catch (Exception e) { Log.Write("Animaciones de ventanas: " + e); }
        foreach (var h in hooks) UnhookWinEvent(h);
        foreach (var a in anims) End(a); anims.Clear();
        foreach (var h in held.Keys) Hold(h, false); Warp.Drop();
        if (native) foreach (var h in known) Transitions(h, true);
        if (views != 0) { ((delegate* unmanaged<IntPtr, uint>)V(views, 2))(views); views = 0; }
        stop = true;
    }
    static void Event(uint ev, IntPtr h)
    {
        var a = anims.Find(x => x.H == h);
        switch (ev)
        {
            case 0x16: if (a != null) { a.In = false; if (a.Held) { Hold(h, false); a.Held = false; } } else if (hide != HideFx.Ninguno && known.Contains(h) && Eligible(h, true)) Start(h, false); break;
            case 0x17: if (a != null) { a.In = true; if (!a.Held && !a.Late && a.Q > 0) a.Held = Hold(h, true); } else if (hide != HideFx.Ninguno && Eligible(h, true)) Start(h, true); break;
            case 0x8001: case 0x8003: known.Remove(h); bounds.TryRemove(h, out _); if (a != null) { if (ev == 0x8001) held.TryRemove(h, out _); End(a); anims.Remove(a); } break;
            case 0x8002: case 0x8018:
                // Windows la destapa por su cuenta al restaurarla; si aún se está animando, se vuelve a tapar.
                if (a != null) { if (a.Held && a.In && held.TryGetValue(h, out var how) && how == "") Cloak(h, true); return; }
                if (known.Contains(h) || !Eligible(h) || Native.Cloaked(h)) return;   // las de la Tienda nacen ocultas y avisan después
                known.Add(h); if (show != ShowFx.Ninguno) Start(h, true, fresh: true); Seen(h); break;
        }
    }
    /// <summary>Momento en que se verá el próximo fotograma. Medir el avance con esto, y no con el reloj, es lo que hace que el movimiento sea uniforme.</summary>
    static long NextFrame(long now)
    {
        var t = stackalloc byte[292]; *(int*)t = 292; if (DwmGetCompositionTimingInfo(0, t) != 0) return now;
        long period = *(long*)(t + 12), beat = *(long*)(t + 28); if (period < Stopwatch.Frequency / 1000 || Math.Abs(now - beat) > Stopwatch.Frequency) return now;
        return beat + (long)Math.Ceiling((now - beat) / (double)period) * period;
    }
    static void Seen(IntPtr h) { Note(h); if (native) Transitions(h, false); }   // si Windows tiene sus animaciones puestas, se quitan en estas ventanas para que no se pisen
    static void Transitions(IntPtr h, bool on) { int v = on ? 0 : 1; DwmSetWindowAttribute(h, 3, &v, 4); }

    /// <summary>Solo ventanas normales de programas: ni avisos, ni menús, ni juegos a pantalla completa.</summary>
    static bool Eligible(IntPtr h, bool minimizing = false)
    {
        if (Native.Title(h) is ProbeTitle || !Testing && Native.Title(h) == TestTitle) return false;   // la autoprueba no debe pisarse con el EDeskX que esté abierto
        if (!Native.IsWindowVisible(h) || GetAncestor(h, 2) != h) return false;
        long st = Native.GetLong(h, -16), ex = Native.GetLong(h, -20);
        if ((st & 0xC00000) != 0xC00000 && (st & 0x40000) == 0 || (ex & (0x80 | 0x08000000)) != 0 || Native.GetWindow(h, 4) != 0 && (ex & 0x40000) == 0) return false;
        if (Native.Class(h) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow") return false;
        if (minimizing) return true;
        var r = Bounds(h); return r.W >= 160 && r.H >= 100;
    }
    static RECT Bounds(IntPtr h) { RECT r = default; if (DwmGetWindowAttribute(h, 9, &r, 16) != 0) Native.GetWindowRect(h, out r); return r; }

    static void Start(IntPtr h, bool appear, bool before = false, bool fresh = false)
    {
        if (anims.Find(x => x.H == h) is { } old) { if (before && appear) { old.In = true; if (!old.Held) old.Late = true; } else if (before) { old.In = false; old.Late = false; if (old.Held) { Hold(h, false); old.Held = false; } Native.Minimize(h); } return; }
        if (anims.Count >= 4) { if (before) Now(h, appear); return; }
        var a = new Anim { H = h, In = appear, Q = appear ? 1 : 0, Born = Stopwatch.GetTimestamp(), Genie = fresh ? show == ShowFx.Genio : hide == HideFx.Genio, Ms = fresh && show == ShowFx.Crecer ? ms * .85 : ms };
        if (appear && before) { a.Late = true; bounds.TryGetValue(h, out a.Rect); }
        else if (appear) { a.Rect = Bounds(h); if (!(a.Held = Hold(h, true))) return; }
        else if (before) Note(h);
        if (!appear && !bounds.TryGetValue(h, out a.Rect)) { if (before) Native.Minimize(h); return; }
        anims.Add(a); Played++;
        // El icono lo conoce el hilo de la interfaz.
        a.Ask = Application.Current?.Dispatcher.InvokeAsync(() => Where(h), System.Windows.Threading.DispatcherPriority.Send).Task ?? Task.FromResult<DockSpot>(null);
        a.Mon = Screen(a.Rect); a.Over = CreateWindowEx(0x08000000 | 0x80 | 0x20 | 0x80000 | 0x200000 | 8, "Static", "EDeskX animación", unchecked((int)0x88000000), a.Mon.L, a.Mon.T, a.Mon.W, a.Mon.H, 0, 0, 0, 0);
        SetLayeredWindowAttributes(a.Over, 0, 255, 2);
        if (!appear) { Strips(a, 1); Whole(a, a.Rect, 255); ShowWindow(a.Over, 8); a.Ask6 = before; }
        // Esconder desde el dock: aún está a la vista y se captura tal cual. Si ya está minimizada o en camino, vale la imagen que guarda Windows.
        a.W = Warp.Open(h, appear ? a.Late : !before); if (a.W != null && (appear ? a.Late : !before) && a.Rect.W < a.Mon.W - 2) a.W.Radius = (float)(8 * Scale(a.Mon));
    }
    static double Scale(RECT mon) => Native.Monitors().FirstOrDefault(m => m.Bounds.Equals(mon))?.Scale ?? 1;
    static void Now(IntPtr h, bool appear) { if (!appear) { Native.Minimize(h); return; } if (!Native.IsWindowVisible(h)) return; Native.Restore(h); Native.SetForegroundWindow(h); }
    static RECT Screen(RECT r) { int x = r.L + r.W / 2, y = r.T + r.H / 2; var l = Native.Monitors(); return (l.FirstOrDefault(m => x >= m.Bounds.L && x < m.Bounds.R && y >= m.Bounds.T && y < m.Bounds.B) ?? l.FirstOrDefault(m => m.Primary) ?? l[0]).Bounds; }

    /// <summary>Un fotograma. Q va de 0 (la ventana en su sitio) a 1 (dentro del dock).</summary>
    static bool Step(Anim a, double dt)
    {
        double age = Stopwatch.GetElapsedTime(a.Born).TotalMilliseconds; if (age > ms * 3 + 1500 || !IsWindow(a.H)) return false;
        if (a.Ends > 0) return --a.Ends > 0;
        if (a.Ask != null)
        {
            if (!a.Ask.IsCompleted && age < 120) return true;
            a.Spot = a.Ask.IsCompletedSuccessfully ? a.Ask.Result : null; a.Ask = null;
            if (a.Spot != null && !Same(a.Spot.Mon, a.Mon)) a.Spot = null;
            if (a.Spot != null) SetWindowPos(a.Over, a.Spot.Under, 0, 0, 0, 0, 0x13);
        }
        if (a.W != null) try { if (!a.W.Pull()) { if (age < 160) return true; a.W.Dispose(); a.W = null; } } catch (Exception e) { Log.Write("Animación: " + e.Message); a.W.Dispose(); a.W = null; }
        if (a.Ask6) { a.Ask6 = false; a.Wait = true; a.Born = Stopwatch.GetTimestamp(); Native.Minimize(a.H); return true; }
        if (a.Wait) { if (Native.IsIconic(a.H) == a.In && age < 250) return true; a.Wait = false; }
        if (a.In && !Native.IsIconic(a.H) && Bounds(a.H) is { W: > 40, H: > 20 } r)
        {
            a.Rect = r; var m = Screen(r); if (!m.Equals(a.Mon)) { a.Mon = m; if (a.Spot != null && !Same(a.Spot.Mon, m)) a.Spot = null; SetWindowPos(a.Over, 0, m.L, m.T, m.W, m.H, 0x14); }
        }
        if (a.W == null && a.Sw == 0) { if (a.Th.Length == 0) Strips(a, 1); Size(a); if (a.Sw == 0) return age < 400; }   // la ventana aún no ha pintado nada
        a.Q = Math.Clamp(a.Q + (a.In ? -dt : dt) / a.Ms, 0, 1);
        if (a.W != null) try { if (a.Shown && a.Over != 0 && IsWindowVisible(a.Over)) ShowWindow(a.Over, 0); Draw(a); a.Shown = Drawn = true; } catch (Exception e) { Log.Write("Animación: " + e.Message); a.W.Dispose(); a.W = null; }
        if (a.W == null)
        {
            bool genie = a.Genie && a.Spot != null && anims.Count <= 2 && Genie(a); if (!genie) Grow(a);
            if (!IsWindowVisible(a.Over)) ShowWindow(a.Over, 8);
        }
        if (a.In ? a.Q > 0 : a.Q < 1) return true;
        // La real vuelve debajo antes de quitar la imagen: dos fotogramas de margen.
        if (a.In && a.Late) { a.Late = false; Now(a.H, true); a.Wait = true; a.Born = Stopwatch.GetTimestamp(); return true; }
        if (a.In) { if (a.Held) { Hold(a.H, false); a.Held = false; } a.Ends = 3; return true; }
        if (a.Spot?.Splash is { } s) Application.Current?.Dispatcher.BeginInvoke(s);
        return false;
    }
    static bool Same(IntPtr mon, RECT r) => Native.Monitors().Any(m => m.Handle == mon && m.Bounds.Equals(r));
    static void End(Anim a)
    {
        if (a.Held) { Hold(a.H, false); a.Held = false; }
        if (a.Late) { a.Late = false; Now(a.H, true); }
        a.W?.Dispose(); a.W = null; foreach (var t in a.Th) DwmUnregisterThumbnail(t); a.Th = [];
        if (a.Over != 0) { ShowWindow(a.Over, 0); DestroyWindow(a.Over); a.Over = 0; }
        if (!Native.IsIconic(a.H)) Note(a.H);
    }

    // ---------- Formas ----------
    static void Strips(Anim a, int n)
    {
        if (a.Th.Length == n) return;
        var keep = a.Th; a.Th = new IntPtr[n]; a.Last = new THUMB[n]; for (int i = 0; i < n; i++) if (DwmRegisterThumbnail(a.Over, a.H, out a.Th[i]) != 0) a.Th[i] = 0;
        foreach (var t in keep) DwmUnregisterThumbnail(t); Size(a);
    }
    static void Size(Anim a) { long s = 0; if (a.Th.Length > 0 && a.Th[0] != 0) DwmQueryThumbnailSourceSize(a.Th[0], &s); (a.Sw, a.Sh) = ((int)s, (int)(s >> 32)); }
    static void Put(Anim a, int i, RECT dst, RECT src, byte alpha)
    {
        bool on = dst.W > 0 && dst.H > 0 && src.W > 0 && src.H > 0 && alpha > 0; dst = new RECT { L = dst.L - a.Mon.L, T = dst.T - a.Mon.T, R = dst.R - a.Mon.L, B = dst.B - a.Mon.T };
        var p = on ? new THUMB { flags = 0x1F, dst = dst, src = src, alpha = alpha, visible = 1 } : new THUMB { flags = 8 };
        if (p.Equals(a.Last[i])) return; a.Last[i] = p; DwmUpdateThumbnailProperties(a.Th[i], ref p);
    }
    static void Whole(Anim a, RECT r, byte alpha) { Strips(a, 1); Put(a, 0, r, new RECT { R = a.Sw, B = a.Sh }, alpha); }
    static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    static double Mix(double a, double b, double t) => a + (b - a) * t;

    static void Draw(Anim a)
    {
        var w = a.Rect; var s = a.Spot; var u = w; if (s != null) u = new RECT { L = Math.Min(w.L, s.Icon.L), T = Math.Min(w.T, s.Icon.T), R = Math.Max(w.R, s.Icon.R), B = Math.Max(w.B, s.Icon.B) };
        const int M = 32; a.W.Place(new RECT { L = Math.Max(a.Mon.L, u.L - M), T = Math.Max(a.Mon.T, u.T - M), R = Math.Min(a.Mon.R, u.R + M), B = Math.Min(a.Mon.B, u.B + M) }, a.Shown ? 0 : s?.Under ?? 0);
        Span<float> v = stackalloc float[24]; float op;
        if (a.Genie && s != null && Bend(a) is { } g)
        {
            (v[4], v[5], v[6], v[7]) = ((float)g.m0, (float)g.line, (float)g.top, (float)g.end); (v[8], v[9], v[10], v[11]) = ((float)g.c0, (float)g.c1, (float)g.i0, (float)g.i1);
            (v[12], v[13], v[15]) = ((float)g.bend, (float)(g.end - g.m0), 1); op = (float)Fade(a); (v[16], v[17]) = (g.vert ? 1 : 0, g.dir);
        }
        else { var (r, o) = Growing(a); (v[0], v[1], v[2], v[3]) = ((float)r.X, (float)r.Y, (float)r.Right, (float)r.Bottom); op = (float)o; }
        v[14] = op; v[18] = a.W.Radius; a.W.Draw(v);
    }
    static double Fade(Anim a) => Math.Clamp((1 - a.Q) / .06, 0, 1);

    /// <summary>Crece desde el icono (o, si no hay, desde un poco más atrás) y al esconderse hace el camino contrario.</summary>
    static (Rect r, double op) Growing(Anim a)
    {
        double t = 1 - a.Q, e = 1 - Math.Pow(1 - t, 3.6), op; var w = a.Rect; RECT f;
        if (a.Spot != null) { f = a.Spot.Icon; op = Math.Min(1, t * 4); }
        else { int dx = (int)(w.W * .08), dy = (int)(w.H * .08); f = new RECT { L = w.L + dx, R = w.R - dx, T = w.T + dy + 26, B = w.B - dy + 26 }; op = Smooth(t * 1.5); }
        return (new Rect(new Point(Mix(f.L, w.L, e), Mix(f.T, w.T, e)), new Point(Mix(f.R, w.R, e), Mix(f.B, w.B, e))), op);
    }
    static void Grow(Anim a) { var (r, op) = Growing(a); Whole(a, new RECT { L = (int)Math.Round(r.X), T = (int)Math.Round(r.Y), R = (int)Math.Round(r.Right), B = (int)Math.Round(r.Bottom) }, (byte)(255 * op)); }
    /// <summary>Efecto genio: la ventana se estira hacia el icono, se estrecha como un líquido y se cuela por él.</summary>
    static (bool vert, int dir, double m0, double line, double c0, double c1, double i0, double i1, double bend, double top, double end)? Bend(Anim a)
    {
        var w = a.Rect; var s = a.Spot; var ic = s.Icon; bool vert = s.Edge is Edge.Superior or Edge.Inferior; int dir = s.Edge is Edge.Inferior or Edge.Derecha ? 1 : -1;
        // Ejes propios: "m" avanza hacia el dock y "c" va a lo ancho; así vale para los cuatro lados.
        double m0 = vert ? (dir > 0 ? w.T : -w.B) : dir > 0 ? w.L : -w.R, m1 = vert ? (dir > 0 ? w.B : -w.T) : dir > 0 ? w.R : -w.L, line = s.Line * dir;
        double c0 = vert ? w.L : w.T, c1 = vert ? w.R : w.B, i0 = vert ? ic.L : ic.T, i1 = vert ? ic.R : ic.B;
        if (line - m0 < 80) return null;
        double bend = Smooth(a.Q / .5), slide = Smooth((a.Q - .22) / .78), end = Mix(m1, line, bend), top = Mix(m0, line, slide);
        return (vert, dir, m0, line, c0, c1, i0, i1, bend, top, end);
    }
    /// <summary>El mismo efecto con la miniatura cortada en tiras, para cuando no se puede capturar la ventana.</summary>
    static bool Genie(Anim a)
    {
        if (Bend(a) is not var (vert, dir, m0, line, c0, c1, i0, i1, bend, top, end)) return false; double len = end - m0;
        int n = Math.Clamp((int)(line - m0) / 8, 50, 140); Strips(a, n); int src = vert ? a.Sh : a.Sw; if (src < 1) return false;
        byte op = (byte)(255 * Fade(a)); int prev = (int)Math.Round(top);
        for (int i = 0; i < n; i++)
        {
            int from = prev, to = (int)Math.Round(Math.Min(end, top + len * (i + 1) / n)); prev = Math.Max(prev, to);
            double k = Smooth(((from + to) / 2.0 - m0) / (line - m0)) * bend; int l = (int)Math.Round(Mix(c0, i0, k)), r = (int)Math.Round(Mix(c1, i1, k)), s0 = src * i / n, s1 = src * (i + 1) / n;
            var d = vert ? dir > 0 ? new RECT { L = l, R = r, T = from, B = to } : new RECT { L = l, R = r, T = -to, B = -from } : dir > 0 ? new RECT { T = l, B = r, L = from, R = to } : new RECT { T = l, B = r, L = -to, R = -from };
            var q = vert ? dir > 0 ? new RECT { R = a.Sw, T = s0, B = s1 } : new RECT { R = a.Sw, T = src - s1, B = src - s0 } : dir > 0 ? new RECT { B = a.Sh, L = s0, R = s1 } : new RECT { B = a.Sh, L = src - s1, R = src - s0 };
            Put(a, i, d, q, op);
        }
        return true;
    }

    // ---------- Retener una ventana ajena mientras se anima ----------
    /// <summary>Se la oculta igual que hace Windows con las de otro escritorio virtual: sigue viva y con el foco, solo no se dibuja.</summary>
    static bool Hold(IntPtr h, bool on)
    {
        int hr = -1; var t = Stopwatch.StartNew();
        if (on)
        {
            if (Usable)
            {
                held[h] = ""; Write();   // primero se apunta, por si algo fallara justo después
                // Una ventana recién nacida puede tardar unos milisegundos en existir para Explorer.
                while ((hr = Cloak(h, true)) < 0 && t.ElapsedMilliseconds < 60 && IsWindow(h)) Thread.Sleep(2);
            }
            if (hr < 0 && Layered(h) is { } was) { held[h] = was; Write(); hr = Veil(h, was); }
        }
        else { held.TryGetValue(h, out var was); while ((hr = Uncover(h, was ?? "")) < 0 && t.ElapsedMilliseconds < 60 && IsWindow(h)) Thread.Sleep(2); }
        if (hr < 0 && !on && IsWindow(h)) { Log.Write($"No se pudo mostrar la ventana {h}: {hr:X}"); return false; }
        if (!on || hr < 0) { held.TryRemove(h, out _); Write(); }
        return hr >= 0;
    }
    static void Write() { try { if (held.IsEmpty) File.Delete(FilePath); else File.WriteAllLines(FilePath, held.Select(k => $"{k.Key} {k.Value}".Trim())); } catch { } }
    static int Uncover(IntPtr h, string was) => was == "" ? Cloak(h, false) : Unveil(h, was);

    // Plan B, solo con funciones documentadas: la ventana se vuelve transparente del todo un momento.
    /// <summary>Cómo es ahora la transparencia de la ventana, para dejarla igual. Null si la maneja ella misma y no se puede tocar.</summary>
    static string Layered(IntPtr h)
    {
        long ex = Native.GetLong(h, -20); uint key = 0, f = 0; byte al = 255; if ((ex & 0x80000) == 0) return "0 0 255 0"; if (!GetLayeredWindowAttributes(h, &key, &al, &f)) return null; return $"1 {key} {al} {f}";
    }
    static int Veil(IntPtr h, string was)
    {
        var p = was.Split(' '); if (p[0] == "0") { Native.AddExStyle(h, 0x80000); if ((Native.GetLong(h, -20).ToInt64() & 0x80000) == 0) return -1; }
        return SetLayeredWindowAttributes(h, uint.Parse(p[1]), 0, uint.Parse(p[3]) | 2) ? 0 : -1;
    }
    static int Unveil(IntPtr h, string was)
    {
        var p = was.Split(' '); uint f = uint.Parse(p[3]); bool ok = SetLayeredWindowAttributes(h, uint.Parse(p[1]), p[0] == "0" ? (byte)255 : byte.Parse(p[2]), f == 0 ? 2 : f);
        if (p[0] == "0") { Native.SetLong(h, -20, (IntPtr)(Native.GetLong(h, -20).ToInt64() & ~0x80000L)); RedrawWindow(h, 0, 0, 0x485); } return ok ? 0 : -1;
    }

    // ---------- Comprobación de la función interna ----------
    /// <summary>
    /// SetCloak no está documentada: una actualización de Windows podría moverla, y llamarla entonces cerraría el programa. Por eso, la primera vez con cada
    /// versión de Windows (y de EDeskX) la prueba otro proceso con una ventana suya. Si ese proceso falla, se cierra o se cuelga, aquí no se llega a usar.
    /// </summary>
    static void Examine()
    {
        var file = Path.Combine(Config.Dir, "comprobacion.txt"); var v = Environment.OSVersion.Version;
        var key = $"{v.Build}.{Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "UBR", 0)} {typeof(WindowFx).Module.ModuleVersionId}"; string found = null;
        if (Environment.GetEnvironmentVariable("EDESKX_PLAN_B") == "1") found = "desactivada a mano";
        else try { var l = File.ReadAllLines(file); if (l.Length == 2 && l[0] == key) found = l[1]; } catch { }
        if (found == null)
        {
            found = Probe(); Log.Write("Función interna de las animaciones: " + (found == "" ? "correcta" : found));
            try { Directory.CreateDirectory(Config.Dir); File.WriteAllLines(file, [key, found]); } catch { }
        }
        Usable = found == ""; Notice = Usable ? "" : $"Esta versión de Windows no permite la forma habitual de animar las ventanas ({found}). EDeskX usa la alternativa: casi todas se animan igual, y las que no lo admiten se abren de golpe.";
    }
    static string Probe()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--comprobar") { UseShellExecute = false, CreateNoWindow = true });
            if (!p.WaitForExit(8000)) { p.Kill(); return "no responde"; }
            return p.ExitCode switch { 0 => "", 2 => "no la encuentra", 3 => "no hace efecto", _ => "provoca un cierre" };
        }
        catch (Exception e) { return e.Message; }
    }
    /// <summary>El proceso aparte (--comprobar).</summary>
    public static int Trial()
    {
        SetErrorMode(0x8003); CoInitializeEx(0, 0); if (Environment.GetEnvironmentVariable("EDESKX_FALLO") == "1") *(int*)8 = 0;   // para probar que un cierre aquí no afecta a nada más
        var h = CreateWindowEx(0x08000000 | 0x40000, "Static", ProbeTitle, unchecked((int)0x90000000), -30000, -30000, 200, 120, 0, 0, 0, 0);
        bool Until(Func<bool> f, int ms) { var t = Stopwatch.StartNew(); do { while (PeekMessage(out var m, 0, 0, 0, 1)) DispatchMessage(ref m); if (f()) return true; Thread.Sleep(10); } while (t.ElapsedMilliseconds < ms); return false; }
        if (!Until(() => Cloak(h, true) >= 0, 4000)) return 2;
        return Until(() => Native.Cloaked(h), 800) && Cloak(h, false) >= 0 && Until(() => !Native.Cloaked(h), 800) ? 0 : 3;
    }
    public const string ProbeTitle = "EDeskX comprobación", TestTitle = "Prueba de EDeskX"; public static bool Testing; static bool Usable;
    /// <summary>Aviso para el editor; vacío si todo va bien.</summary>
    public static string Notice { get; private set; } = "";
    public static void Recheck() { try { File.Delete(Path.Combine(Config.Dir, "comprobacion.txt")); } catch { } Stop(); Apply(Manager.C); }

    static int Cloak(IntPtr h, bool on)
    {
        for (int turn = 0; ; turn++)
        {
            int hr = 0; IntPtr v = 0;
            if (views == 0)
            {
                Guid c = new("C2F03A33-21F5-47FA-B4BB-156362A2F239"), sp = new("6D5140C1-7436-11CE-8034-00AA006009FA"), col = new("1841C6D7-4F9D-42C0-AF41-8747538F10E5"); IntPtr s, q = 0;
                if ((hr = CoCreateInstance(&c, 0, 4, &sp, &s)) < 0) return hr;
                hr = ((delegate* unmanaged<IntPtr, Guid*, Guid*, IntPtr*, int>)V(s, 3))(s, &col, &col, &q); ((delegate* unmanaged<IntPtr, uint>)V(s, 2))(s); if (hr < 0) return hr; views = q;
            }
            hr = ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)V(views, 6))(views, h, &v);
            if (hr >= 0 && v != 0) { hr = ((delegate* unmanaged<IntPtr, int, int, int>)V(v, 12))(v, 1, on ? 2 : 0); ((delegate* unmanaged<IntPtr, uint>)V(v, 2))(v); }
            if (hr >= 0 || turn > 0 || (hr & 0xFFFF0000) != 0x80070000 && (hr & 0xFFFF0000) != 0x80010000) return hr;
            ((delegate* unmanaged<IntPtr, uint>)V(views, 2))(views); views = 0;   // Explorer se ha reiniciado: se vuelve a pedir
        }
    }
    static void* V(IntPtr o, int slot) => (*(void***)o)[slot];

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct THUMB : IEquatable<THUMB> { public int flags; public RECT dst, src; public byte alpha; public int visible, client; public readonly bool Equals(THUMB o) => flags == o.flags && dst.Equals(o.dst) && src.Equals(o.src) && alpha == o.alpha; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
    [DllImport("user32")] static extern IntPtr SetWinEventHook(uint a, uint b, IntPtr m, WinEventProcRef p, uint pid, uint tid, uint f);
    [DllImport("user32")] static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint f);
    [DllImport("user32", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32")] static extern uint MsgWaitForMultipleObjectsEx(uint n, IntPtr* h, uint ms, uint mask, uint f);
    [DllImport("user32")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern IntPtr GetAncestor(IntPtr h, int f);
    [DllImport("user32")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int hh, uint f);
    [DllImport("user32", EntryPoint = "SystemParametersInfoW")] static extern bool SystemParametersInfo(int a, int n, void* p, int f);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateEvent(IntPtr a, bool manual, bool on, string n);
    [DllImport("kernel32")] static extern bool SetEvent(IntPtr h);
    [DllImport("ole32")] static extern int CoInitializeEx(IntPtr r, int f);
    [DllImport("ole32")] static extern int CoCreateInstance(Guid* c, IntPtr o, int x, Guid* i, IntPtr* r);
    [DllImport("user32")] static extern bool GetLayeredWindowAttributes(IntPtr h, uint* key, byte* alpha, uint* f);
    [DllImport("user32")] static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr g, uint f);
    [DllImport("kernel32")] static extern uint SetErrorMode(uint m);
    [DllImport("dwmapi")] static extern int DwmGetCompositionTimingInfo(IntPtr h, void* t);
    [DllImport("dwmapi")] static extern int DwmFlush();
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h, int a, void* v, int s);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, void* v, int s);
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr d, IntPtr s, out IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr t, ref THUMB p);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, long* s);
}
