using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Lo que se enseña al posar el ratón en un icono del dock: sus ventanas en directo y, en los navegadores, sus pestañas.</summary>
public static class Previews
{
    public record Info(string Name, string Note, List<Win> Wins, BitmapSourceBox Icon);
    /// <summary>Imagen del icono del dock, que puede terminar de cargarse más tarde.</summary>
    public record BitmapSourceBox(Image Img);
    record Ask(Tile T, PanelView V, WidgetConfig W, Func<Info> Get);

    static Ask over; static Tile muted; static DateTime since, alive; static DispatcherTimer timer; static int turn; static bool opening;
    public static PreviewWindow Open { get; private set; }
    /// <summary>Solo en la autoprueba: Windows la dibuja, pero encubierta, sin enseñarla en la pantalla.</summary>
    internal static bool Testing;

    public static void Enter(Tile t, PanelView v, WidgetConfig w, Func<Info> get)
    {
        if (over?.T != t) since = DateTime.Now; over = new(t, v, w, get); if (muted != t) muted = null;
        if (timer == null) { timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) }; timer.Tick += (_, _) => Tick(); Tracker.Changed += () => { if (Open != null) Fill(Open.For); }; }
        timer.Start();
    }
    public static void Leave(Tile t) { if (over?.T == t) over = null; if (muted == t) muted = null; }
    /// <summary>Al pulsar el icono, abrir su menú o arrastrar algo: se quita y no vuelve hasta salir del icono.</summary>
    public static void Dismiss(Tile t = null) { muted = t ?? over?.T; Close(); }
    public static void CloseFor(PanelView v) { if (over?.V == v) over = null; if (Open?.For is Ask a && a.V == v) Close(); }
    public static void Close() { turn++; opening = false; var o = Open; Open = null; o?.Away(); }
    public static bool Covers(POINT p) => Open?.Rect is { } r && p.X >= r.L && p.X < r.R && p.Y >= r.T && p.Y < r.B;

    static void Tick()
    {
        var now = DateTime.Now; Native.GetCursorPos(out var c); if (over != null && (!over.T.IsVisible || !Testing && !over.T.IsMouseOver)) over = null;
        if (over != null || Covers(c)) alive = now;
        if (over != null && over.T != muted && !opening && (Open?.For as Ask)?.T != over.T && (now - since).TotalMilliseconds >= (Open != null ? 130 : over.W.PreviewDelay))
        {
            if (over.Get().Wins.Count > 0) Fill(over); else if (Open != null) Close();
        }
        if (Open != null && ((now - alive).TotalMilliseconds > 320 || !((Ask)Open.For).T.IsVisible)) Close();
        if (Open == null && over == null) timer.Stop();
    }
    static async void Fill(object of)
    {
        var a = (Ask)of; int me = ++turn; var i = a.Get(); if (i.Wins.Count == 0) { Close(); return; } opening = true;
        try
        {
            var strips = new Dictionary<IntPtr, Strip>();
            if (a.W.PreviewTabs) foreach (var w in i.Wins.Where(Browsers.Is).Take(12))
                {
                    // Si el navegador tarda en contestar, se enseña su ventana y ya está.
                    var t = Task.Run(() => Shots.Read(w)); if (await Task.WhenAny(t, Task.Delay(900)) == t) { try { strips[w.H] = await t; } catch (Exception e) { Log.Write("Pestañas: " + e.Message); } } else _ = t.ContinueWith(x => x.Exception, TaskContinuationOptions.OnlyOnFaulted);
                    if (me != turn) return;
                }
            if (!a.T.IsVisible) return; Open ??= new PreviewWindow(); Open.Set(a, a.V, a.T, a.W, i, strips);
        }
        catch (Exception e) { Log.Write("Previas: " + e); Close(); }
        finally { if (me == turn) opening = false; }
    }
}

/// <summary>La ventana de las previas. Windows dibuja encima las imágenes en directo, por eso no puede ser una ventana de WPF transparente normal.</summary>
public sealed class PreviewWindow
{
    record Card(Win W, Tab T, string Title);
    class Live { public IntPtr Thumb; public FrameworkElement Slot; public int Top; public PROPS Last; }

    public object For; public RECT? Rect; HwndSource src; GlassSurface glass; readonly Border root = new(); readonly List<Live> lives = []; string sig = ""; double k = 1, from, shown; bool away, running; readonly System.Diagnostics.Stopwatch sw = new(); RECT at; Edge edge; PanelView view; string looked = "";
    public IntPtr Hwnd => src?.Handle ?? 0; public FrameworkElement Root => root; public bool Compact { get; private set; } public int Cards { get; private set; } public int LiveCount => lives.Count(l => l.Thumb != 0); public List<FrameworkElement> Hot { get; } = []; public string Heading { get; private set; } = "";

    public void Set(object of, PanelView v, Tile t, WidgetConfig w, Previews.Info i, Dictionary<IntPtr, Strip> strips)
    {
        var groups = i.Wins.Select(x => strips.TryGetValue(x.H, out var s) && s.Tabs.Count > 1 ? s.Tabs.Select(q => new Card(x, q, q.Name)).ToList() : [new Card(x, null, x.Title)]).ToList();
        var n = string.Join("|", groups.SelectMany(g => g).Select(c => $"{c.W.H}.{c.T?.Id}.{c.Title}.{c.T?.On}")) + i.Note; if (For == of && n == sig) return;
        bool same = For == of; (For, sig, view) = (of, n, v); edge = v.Facing(t, out var icon, out var bar, out var mon); if (Previews.Testing) mon = Native.Monitors().First(m => m.Primary);
        if (src == null)
        {
            // Sin foco, fuera de Alt+Tab y por encima de todo.
            src = new HwndSource(new HwndSourceParameters("EDeskX previas") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x08000000 | 0x80 | 8, PositionX = mon.Bounds.L + 10, PositionY = mon.Bounds.T + 10, Width = 10, Height = 10 });
            src.CompositionTarget.BackgroundColor = Colors.Transparent; if (Previews.Testing) { int c = 1; DwmSetWindowAttribute(src.Handle, 13, ref c, 4); } src.AddHook(Hook); int all = -1; if (v.UsesGlass) { var m = new[] { -1, -1, -1, -1 }; DwmExtendFrameIntoClientArea(src.Handle, m); all = 1; } else { Native.Blur(src.Handle); all = 2; } DwmSetWindowAttribute(src.Handle, 33, ref all, 4);
            if (v.UsesGlass) { glass = Glass.Create(true, true, "EDeskX cristal de las previas"); Behind.Own.TryRemove(glass.Hwnd, out _); if (Previews.Testing) { int c = 1; DwmSetWindowAttribute(glass.Hwnd, 13, ref c, 4); } }
            root.CornerRadius = new(20); src.RootVisual = root; k = src.CompositionTarget.TransformToDevice.M11; root.PreviewMouseDown += (_, a) => { var p = a.GetPosition(root); glass?.Ripple(p.X + Pad, p.Y + Pad); };
        }
        var P = v.Config; root.Background = Ui.Brush(glass != null ? "#01000000" : "#B0181820"); root.Padding = new(10); root.UseLayoutRounding = true;
        TextElement.SetFontFamily(root, Ui.Font(P.Font)); TextElement.SetFontSize(root, 12.5); TextElement.SetForeground(root, Ui.Brush(P.Foreground, Colors.White));

        bool side = edge is Edge.Izquierda or Edge.Derecha; double len = (side ? mon.Bounds.H : mon.Bounds.W) / k * .94; int count = groups.Sum(g => g.Count); Cards = count; Compact = count > w.PreviewMax; Clear(); Hot.Clear(); if (!same) looked = ""; var body = new StackPanel();
        if (!string.IsNullOrEmpty(i.Note)) body.Children.Add(new TextBlock { Text = i.Note, Opacity = .85, TextWrapping = TextWrapping.Wrap, MaxWidth = 420, Margin = new(6, 0, 6, 8) });
        if (!Compact) { var f = Full(groups, w, i, side); f.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); if ((side ? f.DesiredSize.Height : f.DesiredSize.Width) > len) { Compact = true; Clear(); Hot.Clear(); } else body.Children.Add(f); }
        if (Compact) body.Children.Add(Small(groups, w, i, mon.Bounds.W / k * .8)); root.Child = body;

        root.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); int W = (int)Math.Ceiling(root.DesiredSize.Width * k), H = (int)Math.Ceiling(root.DesiredSize.Height * k), gap = (int)(12 * k), b = (int)(6 * k); var m2 = mon.Bounds;
        if (Previews.Testing) { icon = new RECT { L = m2.L + 1200, T = m2.B - 70, R = m2.L + 1260, B = m2.B - 10 }; bar = new RECT { L = m2.L, R = m2.R, T = m2.B - 80, B = m2.B }; edge = Edge.Inferior; }
        int x = (icon.L + icon.R - W) / 2, y = (icon.T + icon.B - H) / 2;
        if (edge == Edge.Inferior) y = Math.Min(bar.T, icon.T) - gap - H; else if (edge == Edge.Superior) y = Math.Max(bar.B, icon.B) + gap; else if (edge == Edge.Izquierda) x = Math.Max(bar.R, icon.R) + gap; else x = Math.Min(bar.L, icon.L) - gap - W;
        x = Math.Clamp(x, m2.L + b, Math.Max(m2.L + b, m2.R - W - b)); y = Math.Clamp(y, m2.T + b, Math.Max(m2.T + b, m2.B - H - b)); at = new RECT { L = x, T = y, R = x + W, B = y + H }; Rect = at;
        if (!same) { from = shown > .5 ? .45 : 0; shown = from; } away = false; Move(); Native.ShowWindow(src.Handle, 8); root.UpdateLayout(); Move(); Run();
    }
    const double Pad = 26;

    // ---------- Contenido ----------
    FrameworkElement Full(List<List<Card>> groups, WidgetConfig w, Previews.Info i, bool side)
    {
        var st = new StackPanel { Orientation = side ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var g in groups)
        {
            if (st.Children.Count > 0 && (g.Count > 1 || groups.Any(q => q.Count > 1))) st.Children.Add(new Border { Background = Ui.Brush("#40FFFFFF"), Width = side ? double.NaN : 1, Height = side ? 1 : double.NaN, Margin = side ? new(12, 4, 12, 4) : new(4, 12, 4, 12) });
            foreach (var c in g)
            {
                double h = w.PreviewSize, wd = Math.Clamp(h * Aspect(c), h * .8, h * 2.1); var d = new DockPanel { Width = wd }; var head = new DockPanel { Height = 24, Margin = new(2, 0, 0, 5) }; DockPanel.SetDock(head, Dock.Top); d.Children.Add(head);
                var ic = Mini(c, i, 16); ic.Margin = new(0, 0, 7, 0); head.Children.Add(ic); var box = Button(d, c); if (c.T == null) { var x = Cross(c.W, box); DockPanel.SetDock(x, Dock.Right); head.Children.Add(x); }
                head.Children.Add(new TextBlock { Text = c.Title, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }); var slot = new Grid { Height = h, ClipToBounds = true }; d.Children.Add(slot); Paint(slot, c, i, wd, h); st.Children.Add(box);
            }
        }
        return st;
    }
    /// <summary>Muchas: solo sus iconos, y arriba la vista del que se señala.</summary>
    FrameworkElement Small(List<List<Card>> groups, WidgetConfig w, Previews.Info i, double max)
    {
        double h = w.PreviewSize * 1.25; var all = groups.SelectMany(g => g).ToList(); static string Id(Card c) => c.W.H + "." + c.T?.Id; var first = all.FirstOrDefault(c => Id(c) == looked) ?? all.FirstOrDefault(c => c.W.H == Tracker.Active && c.T is not { On: false }) ?? all.FirstOrDefault(c => c.T is { On: true }) ?? all[0]; double wd = Math.Clamp(h * Aspect(first), h * 1.2, h * 2.2);
        int per = Math.Max((int)Math.Ceiling((wd + 8) / 40), (int)Math.Ceiling(all.Count / 7.0)); per = Math.Min(per, (int)(max / 40)); var st = new StackPanel { Width = Math.Max(wd, per * 40) + 2, Margin = new(6, 4, 6, 2) };
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new(2, 0, 2, 7), Height = 18 }; var slot = new Grid { Width = wd, Height = h, ClipToBounds = true, Margin = new(0, 0, 0, 10) }; st.Children.Add(title); st.Children.Add(slot);
        void Look(Card c) { looked = Id(c); Heading = title.Text = c.Title; Clear(); slot.Children.Clear(); Paint(slot, c, i, wd, h); Run(); }
        foreach (var g in groups)
        {
            if (g != groups[0]) st.Children.Add(new Border { Height = 1, Background = Ui.Brush("#30FFFFFF"), Margin = new(4, 5, 4, 5) }); var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; st.Children.Add(wrap);
            foreach (var c in g) { var b = Button(Mini(c, i, 22), c); b.Width = b.Height = 38; b.Margin = new(1); b.MouseEnter += (_, _) => Look(c); wrap.Children.Add(b); }
        }
        // Ventanas sueltas del mismo programa: juntas en una fila, sin una raya entre cada una.
        if (groups.All(g => g.Count == 1)) { var one = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center }; foreach (var wp in st.Children.OfType<WrapPanel>().ToList()) { var b = wp.Children[0]; wp.Children.Clear(); one.Children.Add(b); st.Children.Remove(wp); } foreach (var l in st.Children.OfType<Border>().ToList()) st.Children.Remove(l); st.Children.Add(one); }
        Look(first); return st;
    }
    Border Button(FrameworkElement content, Card c)
    {
        bool on = c.T?.On ?? true; on &= c.W.H == Tracker.Active; var rest = on ? Ui.Brush("#30FFFFFF") : Brushes.Transparent; var b = new Border { Child = content, Padding = content is DockPanel ? new(8, 6, 8, 8) : new(0), Margin = new(2), CornerRadius = new(12), Background = rest, Cursor = System.Windows.Input.Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = Ui.Brush("#4DFFFFFF"); b.MouseLeave += (_, _) => b.Background = rest; System.Windows.Automation.AutomationProperties.SetName(b, c.Title); Hot.Add(b);
        b.MouseLeftButtonUp += (_, a) => { a.Handled = true; Previews.Dismiss(); if (c.T is { On: false }) Browsers.Select(c.T); Tracker.Activate(c.W.H); }; return b;
    }
    static Border Cross(Win w, Border box)
    {
        var x = new Border { Width = 22, Height = 22, CornerRadius = new(11), Background = Brushes.Transparent, Opacity = 0, Child = new TextBlock { Text = "\uE711", FontFamily = Ui.Glyphs, FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } }; System.Windows.Automation.AutomationProperties.SetName(x, "Cerrar ventana");
        box.MouseEnter += (_, _) => x.Opacity = 1; box.MouseLeave += (_, _) => x.Opacity = 0; x.MouseEnter += (_, _) => x.Background = Ui.Brush("#FFE5484D"); x.MouseLeave += (_, _) => x.Background = Brushes.Transparent;
        x.MouseLeftButtonUp += (_, a) => { a.Handled = true; Native.PostMessage(w.H, 0x112, 0xF060, 0); }; return x;
    }
    /// <summary>Icono de la pestaña; si no se ha podido ver, su inicial. Para una ventana, el del programa.</summary>
    static FrameworkElement Mini(Card c, Previews.Info i, double s)
    {
        ImageSource p = c.T == null ? i.Icon?.Img.Source : Shots.Get(c.W.H, c.T.Id)?.Icon;
        if (p != null) { var im = new Image { Source = p, Width = s, Height = s, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); return im; }
        var l = c.Title.FirstOrDefault(char.IsLetterOrDigit); return new Border { Width = s, Height = s, CornerRadius = new(s * .28), Background = Ui.Brush("#38FFFFFF"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = new TextBlock { Text = l == 0 ? "·" : char.ToUpper(l).ToString(), FontSize = s * .62, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
    }
    static double Aspect(Card c) { var (w, h) = Size(c.W.H); int top = c.T != null ? Shots.Top(c.W.H) : 0; return w > 0 && h - top > 20 ? (double)w / (h - top) : 1.6; }
    static (int w, int h) Size(IntPtr h)
    {
        var p = new PLACE { cb = Marshal.SizeOf<PLACE>() }; if (Native.IsIconic(h) && GetWindowPlacement(h, ref p)) { if ((p.flags & 2) != 0) { var m = Native.MonitorFromWindow(h, 2); var b = Native.Monitors().FirstOrDefault(x => x.Handle == m); if (b != null) return (b.Bounds.W, b.Bounds.H); } return (p.normal.W, p.normal.H); }
        return Native.GetWindowRect(h, out var r) ? (r.W, r.H) : (0, 0);
    }
    void Paint(Grid slot, Card c, Previews.Info i, double w, double h)
    {
        slot.Children.Add(new Border { Background = Ui.Brush("#22000000"), CornerRadius = new(6) }); var shot = c.T == null ? null : Shots.Get(c.W.H, c.T.Id);
        if (c.T is null or { On: true })
        {
            // La que está delante, en directo. Si su ventana está minimizada, Windows conserva la última imagen que tuvo.
            if (DwmRegisterThumbnail(src.Handle, c.W.H, out var t) == 0)
            {
                DwmQueryThumbnailSourceSize(t, out var z); if (z.X >= 60 && z.Y >= 60 && !(Native.IsIconic(c.W.H) && shot?.Page != null)) { lives.Add(new Live { Thumb = t, Slot = slot, Top = c.T != null ? Shots.Top(c.W.H) : 0 }); return; }
                DwmUnregisterThumbnail(t);
            }
        }
        if (shot?.Page != null) { var im = new Image { Source = shot.Page, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality); slot.Children.Add(im); return; }
        var m = Mini(c, i, Math.Min(48, h * .4)); m.Opacity = .9; slot.Children.Add(m);
    }

    // ---------- Posición, entrada y salida ----------
    void Run() { if (running) return; running = true; sw.Restart(); CompositionTarget.Rendering += Frame; }
    void Frame(object s, EventArgs e)
    {
        double dt = Math.Min(sw.Elapsed.TotalSeconds, .05); sw.Restart(); if (src == null) { Stop(); return; }
        shown = away ? Math.Max(0, shown - dt / .11) : Math.Min(1, shown + dt / .17); Move(); if (away && shown <= 0) { Stop(); Dispose(); return; } if (!away && shown >= 1 && lives.All(l => l.Last.on != 0)) Stop();
    }
    void Stop() { if (!running) return; running = false; CompositionTarget.Rendering -= Frame; }
    void Move()
    {
        double f = 1 - Math.Pow(1 - shown, 3); int d = (int)Math.Round((1 - f) * 12 * k); int dx = edge == Edge.Izquierda ? -d : edge == Edge.Derecha ? d : 0, dy = edge == Edge.Superior ? -d : edge == Edge.Inferior ? d : 0; root.Opacity = f; int W = at.W, H = at.H, x = at.L + dx, y = at.T + dy;
        Native.SetWindowPos(src.Handle, -1, x, y, W, H, 0x10 | 0x200);
        if (glass != null) { int p = (int)(Pad * k); var g = new RECT { L = x - p, T = y - p, R = x + W + p, B = y + H + p }; var c = view.Config; glass.Set(g, k, new Rect(p / k, p / k, W / k, H / k), 20, Math.Max(c.GlassBlur, 8), c.Refraction, c.GlassFlow, Math.Min(c.Shadow, 22), Ui.Col(c.Background), f, [], null, .62); Native.SetWindowPos(glass.Hwnd, src.Handle, g.L, g.T, g.W, g.H, 0x50); }
        foreach (var l in lives)
        {
            if (!l.Slot.IsDescendantOf(root) || l.Slot.ActualWidth < 1) continue; DwmQueryThumbnailSourceSize(l.Thumb, out var z); if (z.X < 1 || z.Y < 1) continue;
            var r = l.Slot.TransformToAncestor(root).TransformBounds(new Rect(l.Slot.RenderSize)); int top = Math.Min(l.Top, z.Y - 1); double sx = z.X, sy = z.Y - top, q = Math.Min(r.Width * k / sx, r.Height * k / sy); double w = sx * q, h = sy * q, X = r.X * k + (r.Width * k - w) / 2, Y = r.Y * k + (r.Height * k - h) / 2;
            var pr = new PROPS { flags = 0x1F, dst = new RECT { L = (int)Math.Round(X), T = (int)Math.Round(Y), R = (int)Math.Round(X + w), B = (int)Math.Round(Y + h) }, src = new RECT { T = top, R = z.X, B = z.Y }, alpha = (byte)(255 * f), on = 1 };
            if (!pr.Equals(l.Last)) { l.Last = pr; DwmUpdateThumbnailProperties(l.Thumb, ref pr); }
        }
    }
    void Clear() { foreach (var l in lives) if (l.Thumb != 0) DwmUnregisterThumbnail(l.Thumb); lives.Clear(); }
    public void Away() { away = true; Rect = null; root.IsHitTestVisible = false; Run(); }
    void Dispose() { Clear(); glass?.Dispose(); glass = null; src?.Dispose(); src = null; }
    static IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (m == 0x21) { done = true; return 3; } return 0; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct PROPS { public int flags; public RECT dst, src; public byte alpha; public int on, client; }
    [StructLayout(LayoutKind.Sequential)] struct PLACE { public int cb, flags, show; public POINT min, max; public RECT normal; }
    [DllImport("user32")] static extern bool GetWindowPlacement(IntPtr h, ref PLACE p);
    [DllImport("dwmapi")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, int[] m);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
    [DllImport("dwmapi")] static extern int DwmRegisterThumbnail(IntPtr d, IntPtr s, out IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUnregisterThumbnail(IntPtr t);
    [DllImport("dwmapi")] static extern int DwmUpdateThumbnailProperties(IntPtr t, ref PROPS p);
    [DllImport("dwmapi")] static extern int DwmQueryThumbnailSourceSize(IntPtr t, out POINT s);
}
