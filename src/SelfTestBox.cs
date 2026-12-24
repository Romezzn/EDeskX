using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
namespace EDeskX;

/// <summary>--selftest carpeta Margenes | Detras: márgenes por lado, y que el cristal enseñe lo que tiene detrás.</summary>
static class SelfTestBox
{
    public static async Task Margins(Window w, Action<bool, string> check, Action<FrameworkElement, string> save)
    {
        // ---- Un diseño antiguo se convierte y se ve igual ----
        var old = Config.FromJson("""{"Version":2,"Panels":[{"Edge":"Superior","Margin":8,"SideMargin":12,"Padding":9,"Center":[{"Type":"text","Text":"a","PadX":7,"PadY":3}]},{"Edge":"Inferior","Margin":10,"Padding":14},{"Edge":"Izquierda","Margin":5,"SideMargin":6,"Padding":4,"Start":[{"Type":"text","PadX":7}]},{"Edge":"Flotante","Margin":10,"Padding":18}]}""").Panels;
        check(old[0].Outer.Css == "8 12 0" && old[0].Inner.Css == "0 9" && old[0].Center[0].Inner.Css == "3 7", "conversión: barra superior"); check(old[1].Outer.Css == "0 0 10" && old[1].Inner.Css == "0 14", "conversión: dock");
        check(old[2].Outer == new Sides(6, 0, 6, 5) && old[2].Inner.Css == "4 0" && old[2].Start[0].Inner.Css == "7 0", "conversión: panel lateral"); check(old[3].Outer == default && old[3].Inner.Css == "0 18", "conversión: flotante");
        var json = new Config { Version = 2, Panels = old }.ToJson(); check(!json.Contains("SideMargin") && !json.Contains("PadX") && Config.FromJson(json).ToJson() == json, "se guarda y se lee igual");
        // ---- CSS ----
        check(Sides.Parse("4") == new Sides(4, 4, 4, 4) && Sides.Parse("8px 12px;") == new Sides(8, 12, 8, 12) && Sides.Parse("1 2 3") == new Sides(1, 2, 3, 2) && Sides.Parse("1 2 3 4,5") == new Sides(1, 2, 3, 4.5) && Sides.Parse("hola") == null && Sides.Parse("1 2 3 4 5") == null && Sides.Parse("") == null, "notación CSS");
        check(new[] { "4", "8 12", "1 2 3", "1 2 3 4" }.All(t => Sides.Parse(t)?.Css == t), "y vuelta");
        // ---- Cambio de borde ----
        var d = Config.Clone(old[1]); d.Outer = new(1, 2, 10, 4); d.Center.Add(new() { Outer = new(1, 2, 3, 4) }); var before = Config.Clone(d);
        d.MoveTo(Edge.Superior); check(d.Outer == new Sides(10, 2, 1, 4) && d.Inner == before.Inner && d.Near == 10, "de abajo a arriba: la distancia al borde se conserva"); d.MoveTo(Edge.Izquierda); check(d.Near == 10 && d.Inner.Css == "14 0", "a un lado: el relleno gira");
        d.MoveTo(Edge.Flotante); d.MoveTo(Edge.Derecha); check(d.Near == 10, "pasando por flotante"); d.MoveTo(Edge.Inferior); check(d.Outer == before.Outer && d.Inner == before.Inner && d.Center[0].Outer == before.Center[0].Outer, "y de vuelta, todo como estaba");
        // ---- Colocación real, lado a lado ----
        async Task<(PanelView v, Rect bar, Rect a, Rect b)> Put(PanelConfig p)
        {
            var v = new PanelView(p, true) { Width = 900, Height = 400, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; w.Content = v; await Task.Delay(120); w.UpdateLayout();
            Rect R(FrameworkElement e) => e.TransformToAncestor(v).TransformBounds(new Rect(e.RenderSize)); var k = v.ZonePanels[0].Children; return (v, v.BarRect(), R((FrameworkElement)k[0]), R((FrameworkElement)k[1]));
        }
        static WidgetConfig T() => new() { Type = "text", Text = "hola", Background = "#FF336699" };
        foreach (var e in new[] { Edge.Superior, Edge.Inferior, Edge.Izquierda, Edge.Derecha })
        {
            var p = new PanelConfig { Edge = e, Thickness = 100, Spacing = 0, Outer = new(11, 23, 37, 41), Inner = new(5, 7, 9, 13), Start = [T(), T()] }; bool vert = p.IsVertical; var q = await Put(p);
            var want = e switch { Edge.Superior => new Rect(41, 11, 836, 100), Edge.Inferior => new(41, 263, 836, 100), Edge.Izquierda => new(41, 11, 100, 352), _ => new(777, 11, 100, 352) }; check(q.bar == want, $"{e}: margin del panel ({q.bar})");
            check(vert ? q.a.Top - q.bar.Top == 5 && q.a.Left - q.bar.Left == 15 && q.bar.Right - q.a.Right == 9 : q.a.Left - q.bar.Left == 13 && q.a.Top - q.bar.Top == 7 && q.bar.Bottom - q.a.Bottom == 11, $"{e}: padding del panel"); check(p.Depth == 100 + (vert ? 64 : 48), $"{e}: espacio reservado");
            var a0 = q.a; double gap0 = vert ? q.b.Top - q.a.Bottom : q.b.Left - q.a.Right; p.Start[0].Outer = new(3, 6, 10, 15); p.Start[1].Inner = new(4, 30, 4, 20); if (e == Edge.Inferior) p.Start[1].BorderSize = 2; q = await Put(p);
            check(q.a.Left - a0.Left == 15 && q.a.Top - a0.Top == 3 && (vert ? q.b.Top - q.a.Bottom == gap0 + 10 : q.b.Left - q.a.Right == gap0 + 6), $"{e}: margin del widget"); check(vert || Math.Abs(q.b.Width - q.a.Width - (50 - 16) - (e == Edge.Inferior ? 4 : 0)) < 1.1, $"{e}: padding y borde del widget ({q.a.Width}, {q.b.Width})"); if (e == Edge.Inferior) save(q.v, "margenes.png");
        }
        // ---- El recuadro del editor ----
        var pc = new PanelConfig { Edge = Edge.Inferior, Name = "Dock", Outer = new(0, 0, 10, 0), Center = [T()] }; int edits = 0; var ins = new Inspector(() => edits++, () => { }) { Width = 312 }; ins.Show(pc); w.Content = ins; await Task.Delay(200); w.UpdateLayout();
        TextBox F(string n) => All(ins).OfType<TextBox>().First(t => System.Windows.Automation.AutomationProperties.GetName(t) == n); void Enter(TextBox t, string s, Key k = Key.Enter) { t.Text = s; t.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(t), 0, k) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); }
        Enter(F("margin izquierda"), "24"); check(pc.Outer.Left == 24 && F("margin en CSS").Text == "0 0 10 24" && edits == 1, "escribir un lado"); Enter(F("padding en CSS"), "6 18"); check(pc.Inner.Css == "6 18" && F("padding derecha").Text == "18", "escribir en CSS");
        Enter(F("margin abajo"), "10", Key.Up); check(pc.Outer.Bottom == 11, "flecha arriba"); Enter(F("margin arriba"), "abc"); check(pc.Outer.Top == 0 && F("margin arriba").Text == "0", "un texto no válido no cambia nada"); Enter(F("margin arriba"), "-5"); check(pc.Outer.Top == 0, "sin negativos en un panel");
        ins.Show(pc.Center[0]); await Task.Delay(200); w.UpdateLayout(); Enter(F("margin arriba"), "-5"); check(pc.Center[0].Outer.Top == -5, "un widget sí los admite"); ins.Show(new WidgetConfig { Type = "apps" }); await Task.Delay(100); check(All(ins).OfType<TextBox>().All(t => !System.Windows.Automation.AutomationProperties.GetName(t).StartsWith("padding")), "las apps no ofrecen un padding que no tienen");
        // ---- El editor entero, fuera de la pantalla y sin guardar nada ----
        Manager.Trial = true; var c = Manager.C = Config.Clone(new Config { Version = 2 }); Presets.Apply(c, Presets.Names[0]); var bar = c.Panels[0]; bar.Outer = new(20, 60, 30, 60); bar.Inner = new(0, 40, 0, 40); var item = bar.Zones.SelectMany(z => z).First(x => x.Type == "clock"); item.Outer = new(0, 30, 0, 30); item.Inner = new(2, 20, 2, 20);
        var ed = new EditorWindow { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 }; ed.Show(); await Task.Delay(1500);
        foreach (var (o, n) in new (object, string)[] { (bar, "panel"), (item, "widget") })
        {
            ed.Select(o); await Task.Delay(400); var field = All(ed).OfType<BoxEditor>().First(); field.BringIntoView(); await Task.Delay(300); var rings = All(ed).OfType<System.Windows.Shapes.Path>().Where(p => p.Data is GeometryGroup).ToList();
            check(rings.Count == 2, $"editor, {n}: margin y padding señalados en el lienzo"); save((FrameworkElement)ed.Content, $"editor {n}.png");
        }
        ed.Close();
    }
    static IEnumerable<DependencyObject> All(DependencyObject o) { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); yield return c; foreach (var x in All(c)) yield return x; } }

    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("gdi32")] static extern uint GetPixel(IntPtr d, int x, int y);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    public static async Task Behind(Action<bool, string> check)
    {
        IntPtr dc = GetDC(0), glass = 0; Color At(int x = 560, int y = 460) { uint c = GetPixel(dc, x, y); return Color.FromRgb((byte)c, (byte)(c >> 8), (byte)(c >> 16)); }
        (Window w, IntPtr h) Plain(string col, int x, int y, int cx, int cy) { var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Background = Ui.Brush(col), Width = 50, Height = 50 }; var h = new WindowInteropHelper(w).EnsureHandle(); Native.AddExStyle(h, 0x80); Native.SetWindowPos(h, 0, x, y, cx, cy, 0x14); w.Show(); Native.SetWindowPos(h, 0, x, y, cx, cy, 0x14); return (w, h); }
        async Task<int> Until(Func<bool> f, int ms = 2500) { var t = System.Diagnostics.Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { if (f()) return (int)t.ElapsedMilliseconds; await Task.Delay(4); } return -1; }
        bool Red() => At() is var c && c.R > 150 && c.G < 90 && c.B < 90; bool Green() => At() is var c && c.G > 130 && c.R < 90 && c.B < 90; bool Blue() => At() is var c && c.B > 150 && c.R < 90 && c.G < 90;
        // Un fondo azul propio hace de escritorio, para no depender del que haya.
        var back = Plain("#FF0000FF", 300, 300, 600, 400); var red = Plain("#FFFF0000", 1400, 300, 300, 300); var s = Glass.Create(true, true); glass = s.Hwnd; var rc = new RECT { L = 400, T = 400, R = 800, B = 520 };
        s.Set(rc, 1, new Rect(20, 20, 360, 80), 20, 2.5, 1, 1, 0, Color.FromArgb(0, 0, 0, 0), 1, [], null, .3); Native.SetWindowPos(glass, -1, rc.L, rc.T, rc.W, rc.H, 0x50);
        try
        {
            int t = await Until(Blue); check(t >= 0, $"se ve la ventana de detrás ({t} ms)"); await Task.Delay(300);
            Native.SetWindowPos(red.h, 0, 450, 350, 300, 300, 0x14); t = await Until(Red); check(t is >= 0 and < 250, $"una ventana que llega se ve en {t} ms"); await Task.Delay(500);
            Native.SetWindowPos(red.h, 0, 600, 350, 300, 300, 0x14); t = await Until(() => Blue() && At(700) is { R: > 150, B: < 90 }); check(t is >= 0 and < 250, $"y al moverse la sigue en {t} ms"); Native.SetWindowPos(red.h, 0, 450, 350, 300, 300, 0x14); await Until(Red); await Task.Delay(500);
            red.w.Background = Ui.Brush("#FF00FF00"); t = await Until(Green); check(t is >= 0 and < 400, $"si cambia por dentro, también ({t} ms)");
            Native.SetWindowPos(red.h, back.h, 0, 0, 0, 0, 0x13); t = await Until(Blue); check(t >= 0, "respeta el orden: tapada, no se ve"); Native.SetWindowPos(back.h, red.h, 0, 0, 0, 0, 0x13); check(await Until(Green) >= 0, "y delante otra vez, sí");
            // Medio transparentes, de las dos maneras que hay: lo que se ve a través tiene que parecerse a lo que se ve justo al lado.
            red.w.Hide(); await Until(Blue); var soft = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Background = Ui.Brush("#8000FF00"), Width = 50, Height = 50 };
            var sh = new WindowInteropHelper(soft).EnsureHandle(); Native.AddExStyle(sh, 0x80); soft.Show(); Native.SetWindowPos(sh, glass, 450, 350, 300, 300, 0x10);
            var flat = CreateWindowEx(0x08000000 | 0x80 | 0x80000 | 8, "Static", "", unchecked((int)0x80000000), 450, 350, 300, 300, 0, 0, 0, 0); SetLayeredWindowAttributes(flat, 0, 128, 2);
            foreach (var (n, on, off) in new (string, Action, Action)[] { ("por píxel", () => { }, soft.Hide), ("entera", () => { Native.SetWindowPos(flat, glass, 0, 0, 0, 0, 0x13); Native.ShowWindow(flat, 8); }, () => DestroyWindow(flat)) })
            {
                on(); await Task.Delay(700); var (a, b) = (At(), At(560, 380)); check(b != Colors.Blue && b.G > 60 && b.B > 90 && Math.Abs(a.R - b.R) < 45 && Math.Abs(a.G - b.G) < 45 && Math.Abs(a.B - b.B) < 45, $"translúcida {n}: a través {a}, al lado {b}"); off(); await Until(Blue);
            }
            soft.Close();
            check(await Until(Blue) >= 0, "al cerrarse desaparece"); back.w.Hide(); await Task.Delay(4000); check(!Blue() && !Glass.Failed, "sin nada detrás vuelve al fondo de pantalla");
        }
        finally { s.Dispose(); red.w.Close(); back.w.Close(); }
    }
    /// <summary>Ocultar en modo inteligente: un panel de verdad en una pantalla inventada, fuera de las reales.</summary>
    public static async Task Smart(Action<bool, string> check)
    {
        var mb = new RECT { L = -24000, T = -24000, R = -22000, B = -23000 }; var bars = new List<(string n, PanelWindow w)>();
        foreach (var e in new[] { Edge.Superior, Edge.Inferior, Edge.Izquierda, Edge.Derecha })
        {
            var b = new PanelWindow(); b.Configure(new PanelConfig { Edge = e, Length = LengthMode.Completa, Thickness = 36, Outer = new Sides { Top = 8, Right = 8, Bottom = 8, Left = 8 }, AutoHide = HideMode.Inteligente, Center = [new WidgetConfig { Type = "text" }] }, new Monitor(1, "prueba", mb, true, 1), new Thickness(0), false); bars.Add((e.ToString(), b));
        }
        var open = new List<System.Windows.Interop.HwndSource>(); var drag = Native.Dragging; var cur = Native.CursorOverride; bool moving = false; Native.Dragging = () => moving; var away = new POINT { X = -30000, Y = -30000 }; Native.CursorOverride = away;
        IntPtr Make(int style, int ex, RECT r) { var s = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("prueba") { WindowStyle = style, ExtendedWindowStyle = ex | 0x08000000 | 0x80 }); open.Add(s); Native.SetWindowPos(s.Handle, 0, r.L, r.T, r.W, r.H, 0x54); return s.Handle; }
        async Task<string> Hidden(params IntPtr[] l) { for (int i = 0; i < 10; i++) { Tracker.Windows = [.. l.Select(h => new Win(h, "prueba", "prueba.exe", "", 1))]; foreach (var (_, b) in bars) b.Poll(-1); await Task.Delay(100); } return string.Join(",", bars.Where(b => b.w.Tucked).Select(b => b.n)); }
        var all = new RECT { L = mb.L + 200, T = mb.T, R = mb.R - 200, B = mb.B - 200 }; const int Popup = unchecked((int)0x80000000), Framed = 0x00CF0000; string x;
        try
        {
            x = await Hidden(); check(x == "", $"sin ventanas, todo a la vista ({x})");
            var solid = Make(Popup, 0, all); x = await Hidden(solid); check(x == "Superior", $"una ventana normal arriba esconde solo la de arriba ({x})"); x = await Hidden(); check(x == "", $"y vuelve al quitarse ({x})");
            var ghost = Make(Popup, 0x80020, all); x = await Hidden(ghost); check(x == "", $"una capa transparente como TaskBarHero no la esconde ({x})");
            Native.SetLong(ghost, -20, (IntPtr)(Native.GetLong(ghost, -20).ToInt64() & ~0x20L)); x = await Hidden(ghost); check(x == "", $"ni mientras recoge el ratón ({x})");
            x = await Hidden(ghost, solid); check(x == "Superior", $"con las dos, manda la normal ({x})");
            var framed = Make(Framed, 0, new RECT { L = mb.L + 300, T = mb.T + 44, R = mb.L + 1300, B = mb.T + 700 }); x = await Hidden(framed); check(x == "", $"justo debajo de la barra, sin tocarla ({x})");
            // Pegada al borde de la izquierda: solo la toca su borde invisible.
            Native.SetWindowPos(framed, 0, mb.L + 44, mb.T + 100, 900, 600, 0x14); Native.GetWindowRect(framed, out var o); Native.Seen(framed, out var v); int pad = v.L - o.L; Native.SetWindowPos(framed, 0, mb.L + 44 - pad, mb.T + 100, 900, 600, 0x14); x = await Hidden(framed); check(x == "" && pad > 0, $"el borde invisible no cuenta ({pad} px, {x})");
            Native.SetWindowPos(framed, 0, mb.L + 300, mb.T + 20, 900, 600, 0x14); x = await Hidden(framed); check(x == "Superior", $"si entra en su sitio, sí ({x})");
            // Con el ratón: arrastrar una ventana hasta la barra, soltarla y volver luego a la barra.
            var on = new POINT { X = mb.L + 600, Y = mb.T + 30 }; var rim = on; rim.Y = mb.T; Native.CursorOverride = away; x = await Hidden(); check(x == "", $"libre otra vez ({x})");
            Native.CursorOverride = on; moving = true; x = await Hidden(framed); check(x == "Superior", $"al arrastrar una ventana hasta ella se esconde aunque el ratón quede encima ({x})");
            moving = false; x = await Hidden(framed); check(x == "Superior", $"y sigue escondida al soltarla ({x})"); Native.CursorOverride = rim; x = await Hidden(framed); check(x == "Superior", $"también si se suelta en el borde, para maximizar ({x})");
            Native.CursorOverride = away; await Hidden(framed); Native.CursorOverride = rim; x = await Hidden(framed); check(x == "", $"al volver al borde sale ({x})"); Native.CursorOverride = on; x = await Hidden(framed); check(x == "", $"y se queda mientras se usa ({x})");
            Native.CursorOverride = away; x = await Hidden(framed); check(x == "Superior", $"al apartar el ratón se esconde ({x})"); Native.CursorOverride = on; moving = true; x = await Hidden(); check(x == "", $"al llevarse la ventana vuelve ({x})");
        }
        finally { Native.Dragging = drag; Native.CursorOverride = cur; foreach (var s in open) s.Dispose(); foreach (var (_, b) in bars) b.Close(); }
        // Lo que hay abierto de verdad, solo mirándolo.
        Tracker.Refresh(); var m = Native.Monitors().First(q => q.Primary).Bounds; var top = new RECT { L = m.L + 8, T = m.T, R = m.R - 8, B = m.T + 44 };
        var hits = Tracker.Windows.Where(w => !Native.IsIconic(w.H) && Native.GetWindowRect(w.H, out var q) && q.Hits(top)).ToList(); bool now = Tracker.Occupied(top);
        check(!hits.Any(w => w.ExeName == "taskbarhero.exe") || !now || hits.Count > 1, $"tu barra superior ahora: ocupada={now}; antes contaban: {string.Join(", ", hits.Select(w => w.ExeName))}");
    }
}
