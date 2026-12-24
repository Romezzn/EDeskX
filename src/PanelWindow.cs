using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Panel real sobre el escritorio.</summary>
public class PanelWindow : Window
{
    PanelView view; PanelConfig P; Monitor mon; IntPtr h; HwndSource backdrop; RECT lastBack; double lastRad; GlassSurface glass; DateTime awake; bool following;
    static readonly uint barMsg = Native.RegisterWindowMessage("EDeskX.AppBar");
    bool registered, placing; RECT reserved, area; bool covered, closed;
    DateTime outside = DateTime.MinValue;

    public PanelWindow()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; Topmost = true; Title = "EDeskX panel";
        WindowStartupLocation = WindowStartupLocation.Manual; Left = Top = 0; Width = Height = 10;
        SourceInitialized += (_, _) =>
        {
            h = new WindowInteropHelper(this).Handle; Behind.Own[h] = true;
            Native.AddExStyle(h, 0x08000000 | 0x80);           // no roba el foco ni sale en Alt+Tab
            HwndSource.FromHwnd(h).AddHook(Hook);
        };
        Closed += (_, _) => { closed = true; Behind.Own.TryRemove(h, out _); CompositionTarget.Rendering -= Follow; Unregister(); backdrop?.Dispose(); glass?.Dispose(); };
        PreviewMouseDown += (_, a) => { if (glass == null) return; var q = a.GetPosition(view); glass.Ripple(q.X, q.Y); };
        MouseMove += (_, _) => Awake(.6); LayoutUpdated += (_, _) => Awake(.15);
    }
    public void Configure(PanelConfig p, Monitor m, Thickness ins, bool animate)
    {
        P = p; mon = m; var mb = m.Bounds;
        area = new RECT { L = mb.L + Px(ins.Left), T = mb.T + Px(ins.Top), R = mb.R - Px(ins.Right), B = mb.B - Px(ins.Bottom) };
        if (h == 0) new WindowInteropHelper(this).EnsureHandle();
        if (view != null) Previews.CloseFor(view);
        view = new PanelView(p) { MonitorHandle = m.Handle, SnapsToDevicePixels = true };
        Content = view;
        Topmost = p.Layer == LayerMode.Encima;
        // Los widgets de escritorio "pertenecen" al escritorio, así Win+D no los tapa.
        Native.SetLong(h, -8, p.Layer == LayerMode.Escritorio ? Native.FindWindow("Progman", null) : 0);
        if (Layout.Reserves(p)) Reserve(); else Unregister();
        Place();
        if (!IsVisible) Show();
        Place();                                              // segunda vez por si cambió el DPI al moverse
        if (p.Layer == LayerMode.Escritorio) Native.SetWindowPos(h, 1, 0, 0, 0, 0, 0x13);
        bool useGlass = view.UsesGlass; if (!useGlass || glassTop != Topmost) { glass?.Dispose(); glass = null; }
        if (useGlass) { glassTop = Topmost; glass ??= Glass.Create(true, Topmost); Native.SetLong(glass.Hwnd, -8, Native.GetLong(h, -8)); lastBack = default; }
        if (useGlass || !(p.Blur || p.Glass)) { backdrop?.Dispose(); backdrop = null; }
        Awake(1.2);
        if (animate) view.Enter();
    }
    bool glassTop;
    /// <summary>La pieza de debajo sigue al panel fotograma a fotograma solo mientras algo se mueve; en reposo basta con Poll.</summary>
    void Awake(double sec)
    {
        if (closed || P == null || !(P.Blur || P.Glass)) return;
        var t = DateTime.Now.AddSeconds(sec); if (t > awake) awake = t; if (following) return; following = true; CompositionTarget.Rendering += Follow;
    }
    int Px(double v) => (int)Math.Round(v * mon.Scale);

    void Place()
    {
        if (P == null || closed) return;
        var b = area; int x, y, w, hh;
        if (P.Edge == Edge.Flotante)
        {
            view.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            w = Px(Math.Max(20, view.DesiredSize.Width + 4)); hh = Px(Math.Max(20, view.DesiredSize.Height + 4));
            int bw = w - 2 * Px(PanelView.Overflow(P)), bh = hh - 2 * Px(PanelView.Overflow(P));
            var o = P.Outer; int l = Px(o.Left), t = Px(o.Top);
            x = b.L + l + (int)((b.W - l - Px(o.Right) - bw) * P.X / 100) - (w - bw) / 2; y = b.T + t + (int)((b.H - t - Px(o.Bottom) - bh) * P.Y / 100) - (hh - bh) / 2;
        }
        else
        {
            int c = Px(P.Thickness + P.Near + PanelView.Overflow(P));
            (x, y, w, hh) = P.Edge switch
            {
                Edge.Superior => (b.L, b.T, b.W, c), Edge.Inferior => (b.L, b.B - c, b.W, c),
                Edge.Izquierda => (b.L, b.T, c, b.H), _ => (b.R - c, b.T, c, b.H),
            };
        }
        Native.SetWindowPos(h, 0, x, y, w, hh, 0x14);
    }

    // ---- Reserva de espacio (AppBar): es el mecanismo oficial de Windows para barras ajenas ----
    Native.APPBARDATA Data() => new() { cb = Marshal.SizeOf<Native.APPBARDATA>(), hWnd = h, msg = barMsg };
    void Reserve()
    {
        if (placing) return; placing = true;
        try
        {
            var d = Data();
            if (!registered) { Native.SHAppBarMessage(0, ref d); registered = true; reserved = default; }
            int c = Px(P.Depth); var a = area; var b = mon.Bounds;
            d.edge = P.Edge switch { Edge.Izquierda => 0, Edge.Superior => 1, Edge.Derecha => 2, _ => 3u };
            d.rc = d.edge switch
            {
                0 => new RECT { L = a.L, R = a.L + c, T = b.T, B = b.B }, 1 => new RECT { L = b.L, R = b.R, T = a.T, B = a.T + c },
                2 => new RECT { L = a.R - c, R = a.R, T = b.T, B = b.B }, _ => new RECT { L = b.L, R = b.R, T = a.B - c, B = a.B },
            };
            if (!d.rc.Equals(reserved)) { reserved = d.rc; Native.SHAppBarMessage(3, ref d); }
        }
        finally { placing = false; }
    }
    void Unregister() { if (!registered) return; var d = Data(); Native.SHAppBarMessage(1, ref d); registered = false; reserved = default; }

    IntPtr Hook(IntPtr hw, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == barMsg && w == 1 && registered) Dispatcher.BeginInvoke(DispatcherPriority.Background, () => { if (registered && !closed) { Reserve(); Place(); } });
        else if (msg == 0x46 && P?.Layer == LayerMode.Escritorio)
        {
            var p = Marshal.PtrToStructure<Native.WINDOWPOS>(l); p.after = 1; Marshal.StructureToPtr(p, l, false);
        }
        else if (msg == 0x21) { handled = true; return 3; }   // MA_NOACTIVATE
        return 0;
    }

    bool carried;
    /// <summary>Si existe este archivo, se anota en él por qué se esconde o sale cada panel (sin títulos de ventanas).</summary>
    static readonly string Trace = Path.Combine(Config.Dir, "rastro-paneles.txt");
    internal bool Tucked => view.Hidden;
    /// <summary>Oculta el panel si hay una app a pantalla completa y gestiona el auto-ocultar.</summary>
    public void Poll(IntPtr fullscreenMonitor)
    {
        if (P == null || closed) return;
        bool full = fullscreenMonitor == mon.Handle && P.Layer == LayerMode.Encima;
        if (full != covered) { covered = full; if (full) Previews.CloseFor(view); Visibility = full ? Visibility.Hidden : Visibility.Visible; glass?.Show(!full); if (full && backdrop != null) { Native.ShowWindow(backdrop.Handle, 0); lastBack = default; } if (!full) Awake(.3); }
        if (!full && !following && glass != null && view.IsLoaded) view.Feed(glass, lastBack, mon.Scale);
        if (full || P.AutoHide == HideMode.Nunca || P.Edge == Edge.Flotante || !view.IsLoaded) return;
        Native.GetCursorPos(out var c); var r = Physical(P.Thickness + P.Near); var b = mon.Bounds;
        int e = 2;
        bool along = P.IsVertical ? c.Y >= r.T && c.Y < r.B : c.X >= r.L && c.X < r.R;
        bool onMon = c.X >= b.L && c.X < b.R && c.Y >= b.T && c.Y < b.B;
        bool atEdge = onMon && along && P.Edge switch { Edge.Superior => c.Y < b.T + e, Edge.Inferior => c.Y >= b.B - e, Edge.Izquierda => c.X < b.L + e, _ => c.X >= b.R - e };
        int g = Px(PanelView.Overflow(P) * .5);
        bool over = c.X >= r.L - g && c.X < r.R + g && c.Y >= r.T - g && c.Y < r.B + g && onMon;
        var win = P.AutoHide == HideMode.Siempre ? null : Tracker.Occupant(r); bool blocked = P.AutoHide == HideMode.Siempre || win != null;
        // Al traer una ventana hasta aquí, el ratón queda encima del panel, pero está sujetando la ventana: no cuenta hasta que salga y vuelva.
        if (!over) carried = false; else if (win != null && Native.Dragging()) carried = true;
        bool was = view.Hidden;
        if (view.Hidden) { if (atEdge && !carried || !blocked) { view.SetHidden(false); Awake(.6); } outside = DateTime.Now; }
        else if (!blocked || over && !carried || Previews.Covers(c)) outside = DateTime.Now;
        else if ((DateTime.Now - outside).TotalMilliseconds > 500) { view.SetHidden(true); Awake(.6); }
        if (was != view.Hidden && File.Exists(Trace)) try { File.AppendAllText(Trace, $"{DateTime.Now:HH:mm:ss.f} {P.Name}: {(was ? "sale" : "se esconde")}; {(win == null ? "libre" : $"{win.ExeName} {win.H}")}; ratón {c.X},{c.Y} encima={over} borde={atEdge} arrastre={carried}\n"); } catch (IOException) { }
    }
    public DockSpot Spot(Win w)
    {
        if (P == null || closed || covered || !view.IsLoaded) return null; view.UpdateLayout();
        if (view.FindTile(w) is not { IsVisible: true, ActualWidth: > 0 } t) return null;
        Native.GetWindowRect(h, out var at); double k = mon.Scale; Rect S(Rect r) => new(at.L + r.X * k, at.T + r.Y * k, r.Width * k, r.Height * k);
        var i = S(t.Face.TransformToAncestor(view).TransformBounds(new Rect(t.Face.RenderSize))); var bar = S(view.BarRect()); var mid = new Point((i.X + i.Width / 2 - at.L) / k, (i.Y + i.Height / 2 - at.T) / k);
        var e = P.Edge == Edge.Flotante ? (i.Y > mon.Bounds.T + mon.Bounds.H / 2 ? Edge.Inferior : Edge.Superior) : P.Edge;
        int inset = glass != null ? Px(12) : 0;   // el cristal tapa lo que pasa por debajo: la ventana se cuela un poco más
        int line = (int)(e switch { Edge.Superior => bar.Bottom - inset, Edge.Izquierda => bar.Right - inset, Edge.Derecha => bar.Left + inset, _ => bar.Top + inset });
        return new DockSpot(new RECT { L = (int)i.Left, T = (int)i.Top, R = (int)i.Right, B = (int)i.Bottom }, e, line, glass?.Hwnd ?? backdrop?.Handle ?? h, mon.Handle, () => { t.Gulp(); glass?.Ripple(mid.X, mid.Y); });
    }
    /// <summary>Rectángulo del panel en reposo, en píxeles de pantalla.</summary>
    RECT Physical(double cross)
    {
        var b = area; int c = Px(cross); double len = P.IsVertical ? view.Bar.ActualHeight : view.Bar.ActualWidth;
        int total = P.IsVertical ? b.H : b.W, L = Math.Min(Px(len), total), s = Px(P.IsVertical ? P.Outer.Top : P.Outer.Left), s2 = Px(P.IsVertical ? P.Outer.Bottom : P.Outer.Right);
        int st = !P.Fit ? s : P.Align switch { AlignMode.Inicio => s, AlignMode.Fin => total - L - s2, _ => s + (total - s - s2 - L) / 2 };
        return P.Edge switch
        {
            Edge.Superior => new RECT { L = b.L + st, R = b.L + st + L, T = b.T, B = b.T + c }, Edge.Inferior => new RECT { L = b.L + st, R = b.L + st + L, T = b.B - c, B = b.B },
            Edge.Izquierda => new RECT { L = b.L, R = b.L + c, T = b.T + st, B = b.T + st + L }, _ => new RECT { L = b.R - c, R = b.R, T = b.T + st, B = b.T + st + L },
        };
    }

    // ---- Desenfoque: una ventana gemela justo debajo, recortada a la forma del panel ----
    void Follow(object s, EventArgs e)
    {
        if (DateTime.Now > awake || closed) { following = false; CompositionTarget.Rendering -= Follow; }
        if (closed || covered || !view.IsLoaded || view.Bar.ActualWidth < 2) return;
        Native.GetWindowRect(h, out var w);
        if (glass != null)
        {
            // La ventana de cristal ocupa lo mismo que la del panel; dentro, el motor dibuja solo la pieza.
            view.Feed(glass, w, mon.Scale); if (!w.Equals(lastBack)) { lastBack = w; Native.SetWindowPos(glass.Hwnd, h, w.L, w.T, w.W, w.H, 0x50); } return;
        }
        var r = view.BarRect();
        var q = new RECT { L = w.L + Px(r.X), T = w.T + Px(r.Y), R = w.L + Px(r.Right), B = w.T + Px(r.Bottom) };
        double rad = Math.Min(P.Radius, P.Thickness / 2);
        if (backdrop == null)
        {
            var pr = new HwndSourceParameters("EDeskX blur") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 0x20, PositionX = q.L, PositionY = q.T, Width = q.W, Height = q.H, UsesPerPixelOpacity = false };
            backdrop = new HwndSource(pr); backdrop.CompositionTarget.BackgroundColor = Colors.Transparent;
            Native.Blur(backdrop.Handle); lastBack = default;
        }
        if (q.Equals(lastBack) && rad == lastRad) return;
        if (q.W != lastBack.W || q.H != lastBack.H || rad != lastRad) { int d = Px(rad * 2); Native.SetWindowRgn(backdrop.Handle, Native.CreateRoundRectRgn(0, 0, q.W + 1, q.H + 1, d, d), true); }
        Native.SetWindowPos(backdrop.Handle, h, q.L, q.T, q.W, q.H, 0x50);
        lastBack = q; lastRad = rad;
    }
}
