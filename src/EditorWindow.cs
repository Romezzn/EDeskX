using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
namespace EDeskX;

/// <summary>Editor visual: se arrastra sobre una réplica de la pantalla y se ve al momento en el escritorio.</summary>
public class EditorWindow : Window
{
    static readonly Brush Accent = Ui.Brush("#FF4C8DFF"), Line = Ui.Brush("#22FFFFFF"), Side = Ui.Brush("#FF202024"), Stage = Ui.Brush("#FF151518");
    static Config C => Manager.C;
    readonly StackPanel panelList = new(); readonly Inspector insp; readonly TextBlock inspTitle = new() { FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis }; readonly StackPanel inspActions = new() { Orientation = Orientation.Horizontal };
    readonly Grid screen = new() { ClipToBounds = true }; readonly Grid views = new(); readonly Canvas overlay = new() { IsHitTestVisible = false };
    readonly ComboBox monBox = new() { MinWidth = 210 }; readonly Button active = new() { MinWidth = 190 }, undoB, redoB;
    readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center, Opacity = .8, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly DispatcherTimer live, commit; readonly List<string> undo = []; int pos; object sel; Monitor mon; bool filling;

    public EditorWindow()
    {
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/edeskx.ico")); Title = "EDeskX · Editor de escritorio"; Width = 1440; Height = 860; MinWidth = 980; MinHeight = 600; ThemeMode = ThemeMode.Dark; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        insp = new Inspector(Changed, () => Dispatcher.BeginInvoke(() => insp.Show(sel)));
        live = new() { Interval = TimeSpan.FromMilliseconds(70) }; live.Tick += (_, _) => { live.Stop(); Draw(); List(); Manager.Apply(); };
        commit = new() { Interval = TimeSpan.FromMilliseconds(450) }; commit.Tick += (_, _) => Commit();
        undoB = Tool("\uE7A7", "Deshacer (Ctrl+Z)", () => Step(-1)); redoB = Tool("\uE7A6", "Rehacer (Ctrl+Y)", () => Step(1));
        undo.Add(Snap());

        // --- Barra de herramientas ---
        var bar = new DockPanel { LastChildFill = true, Margin = new(14, 10, 14, 10) };
        var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, Dock.Right);
        right.Children.Add(Tool("\uE8E5", "Importar diseño…", Import)); right.Children.Add(Tool("\uE74E", "Exportar diseño…", Export)); active.Click += (_, _) => ToggleActive(); active.Margin = new(10, 0, 0, 0); right.Children.Add(active);
        var left = new StackPanel { Orientation = Orientation.Horizontal }; left.Children.Add(undoB); left.Children.Add(redoB);
        var tpl = new Button { Content = "Plantillas", Margin = new(10, 0, 0, 0) }; tpl.Click += (_, _) => { var m = new ContextMenu(); foreach (var n in Presets.Names) m.Items.Add(Ui.Item(n, () => { Presets.Apply(C, n); Select(C.Panels.FirstOrDefault()); Changed(); })); Ui.Open(m, tpl); }; left.Children.Add(tpl);
        var gen = new Button { Content = "Ajustes generales", Margin = new(6, 0, 14, 0) }; gen.Click += (_, _) => Select(C); left.Children.Add(gen);
        bar.Children.Add(right); bar.Children.Add(left); bar.Children.Add(status);

        // --- Columna izquierda: paneles y widgets ---
        var lp = new StackPanel { Margin = new(14) };
        lp.Children.Add(Head("Paneles")); lp.Children.Add(panelList);
        var add = new Button { Content = "Añadir panel", HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new(0, 8, 0, 18) };
        add.Click += (_, _) =>
        {
            var m = new ContextMenu(); string mn = mon.Primary ? "Principal" : mon.Name;
            void A(string n, Func<PanelConfig> f) => m.Items.Add(Ui.Item(n, () => { var p = f(); p.Monitor = mn; if (C.Panels.Any(x => x.Glass)) { p.Glass = true; p.Background = Presets.GlassTint; p.Radius = Math.Max(p.Radius, p.Edge == Edge.Flotante ? 28 : p.Radius); } C.Panels.Add(p); Select(p); Changed(); }));
            A("Barra superior", () => new() { Name = "Barra superior" });
            A("Dock inferior", () => new() { Name = "Dock", Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 68, Margin = 8, Radius = 20, Shadow = 16, Center = [Widgets.New("apps")] });
            A("Panel lateral", () => new() { Name = "Panel lateral", Edge = Edge.Izquierda, Thickness = 64 });
            A("Widget flotante", () => new() { Name = "Widget", Edge = Edge.Flotante, Layer = LayerMode.Escritorio, Thickness = 110, Radius = 18, Padding = 18, Center = [new WidgetConfig { Type = "clock", Text = "HH:mm", FontSize = 64 }] });
            Ui.Open(m, add);
        };
        lp.Children.Add(add); lp.Children.Add(Head("Widgets")); lp.Children.Add(new TextBlock { Text = "Arrástralos a un panel, o haz doble clic.", Opacity = .65, FontSize = 12, Margin = new(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap });
        foreach (var d in Widgets.All) lp.Children.Add(PaletteItem(d));

        // --- Lienzo ---
        var bg = new Border { Background = new LinearGradientBrush(Ui.Col("#FF1F3A5F"), Ui.Col("#FF5B3A6B"), 45) }; screen.Children.Add(bg);
        try { var wp = Native.Wallpaper(); if (File.Exists(wp)) { var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(wp); b.DecodePixelWidth = 1600; b.CacheOption = BitmapCacheOption.OnLoad; b.EndInit(); b.Freeze(); bg.Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }; } } catch { }
        screen.Children.Add(desk); screen.Children.Add(views); screen.Children.Add(overlay);
        screen.AllowDrop = true; screen.PreviewMouseLeftButtonDown += Down; screen.MouseMove += Move; screen.PreviewMouseLeftButtonUp += Up; screen.DragOver += Over; screen.DragLeave += (_, _) => Outline(); screen.Drop += Dropped;
        var stage = new DockPanel { Background = Stage }; var sb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(16, 12, 16, 0) }; DockPanel.SetDock(sb, Dock.Top);
        sb.Children.Add(new TextBlock { Text = "Pantalla", VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 8, 0), Opacity = .75 }); sb.Children.Add(monBox); stage.Children.Add(sb);
        var help = new TextBlock { Text = "Arrastra un widget para moverlo de sitio, o el fondo de un panel para llevarlo a otro borde. Supr elimina lo seleccionado.\nCtrl+Alt+F10 abre este editor · Ctrl+Alt+F11 abre el lanzador · Ctrl+Alt+F12 devuelve el escritorio de Windows.", Opacity = .7, FontSize = 12, Margin = new(16, 0, 16, 14), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap }; DockPanel.SetDock(help, Dock.Bottom); stage.Children.Add(help);
        box.Child = new Border { Child = screen, BorderBrush = Ui.Brush("#FF3A3A42"), BorderThickness = new(4) }; scroller.Content = box; stage.Children.Add(scroller);
        sb.Children.Add(new Border { Width = 18 }); sb.Children.Add(Tool("\uE71F", "Alejar", () => Zoom(zoom / 1.5))); sb.Children.Add(Tool("\uE8A3", "Acercar (Ctrl+rueda)", () => Zoom(zoom * 1.5)));
        var fit = new Button { Content = "Ver entera" }; fit.Click += (_, _) => Zoom(1); sb.Children.Add(fit); var see = new Button { Content = "Ampliar lo seleccionado", Margin = new(6, 0, 0, 0) }; see.Click += (_, _) => Zoom(Math.Max(zoom, screen.Width * .9 / Math.Max(1, scroller.ActualWidth))); sb.Children.Add(see);
        scroller.SizeChanged += (_, _) => Zoom(zoom, false); scroller.PreviewMouseWheel += (_, ev) => { if (Keyboard.Modifiers == ModifierKeys.Control) { ev.Handled = true; Zoom(ev.Delta > 0 ? zoom * 1.25 : zoom / 1.25); } };
        monBox.SelectionChanged += (_, _) => { if (monBox.SelectedItem is ComboBoxItem i && !filling) { mon = (Monitor)i.Tag; Draw(); Zoom(1); } };

        // --- Inspector ---
        var ip = new StackPanel { Margin = new(14) }; ip.Children.Add(inspTitle); inspActions.Margin = new(0, 8, 0, 12); ip.Children.Add(inspActions); ip.Children.Add(insp);

        var root = new Grid(); root.RowDefinitions.Add(new() { Height = GridLength.Auto }); root.RowDefinitions.Add(new());
        foreach (var w in new[] { 236.0, 0, 340 }) root.ColumnDefinitions.Add(new() { Width = w == 0 ? new(1, GridUnitType.Star) : new(w) });
        void Put(UIElement e, int r, int c, Thickness t) { var b = new Border { Child = e, BorderBrush = Line, BorderThickness = t, Background = r == 1 && c == 1 ? Stage : Side }; Grid.SetRow(b, r); Grid.SetColumn(b, c); if (r == 0) Grid.SetColumnSpan(b, 3); root.Children.Add(b); }
        Put(bar, 0, 0, new(0, 0, 0, 1)); Put(new ScrollViewer { Content = lp, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1, 0, new(0, 0, 1, 0)); Put(stage, 1, 1, new(0)); Put(new ScrollViewer { Content = ip, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, 1, 2, new(1, 0, 0, 0));
        Content = root;

        KeyDown += Keys; Manager.ActiveChanged += Active; SystemEvents.DisplaySettingsChanged += Displays;
        Closed += (_, _) => { Manager.ActiveChanged -= Active; SystemEvents.DisplaySettingsChanged -= Displays; live.Stop(); if (commit.IsEnabled) Commit(); Manager.Save(); };
        FillMonitors(); Active(); Select(C.Panels.FirstOrDefault()); Draw(); Buttons();
    }
    void Displays(object s, EventArgs e) => Dispatcher.BeginInvoke(() => { FillMonitors(); Draw(); Zoom(1); });
    static TextBlock Head(string t) => new() { Text = t, FontWeight = FontWeights.SemiBold, FontSize = 14, Margin = new(0, 0, 0, 8) };
    static Button Tool(string g, string tip, Action a) { var b = new Button { Content = new TextBlock { Text = g, FontFamily = Ui.Glyphs, FontSize = 15 }, ToolTip = tip, Padding = new(9, 7, 9, 7), Margin = new(0, 0, 4, 0) }; System.Windows.Automation.AutomationProperties.SetName(b, tip); b.Click += (_, _) => a(); return b; }
    FrameworkElement PaletteItem(WidgetDef d)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(new TextBlock { Text = d.Glyph, FontFamily = Ui.Glyphs, FontSize = 15, Width = 26, VerticalAlignment = VerticalAlignment.Center }); s.Children.Add(new TextBlock { Text = d.Name });
        var b = new Border { Child = s, Padding = new(8, 6, 8, 6), CornerRadius = new(5), Background = Brushes.Transparent, Cursor = Cursors.Hand };
        b.MouseEnter += (_, _) => b.Background = Ui.Brush("#18FFFFFF"); b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        Point st = default;
        b.MouseLeftButtonDown += (_, e) =>
        {
            st = e.GetPosition(null); if (e.ClickCount != 2) return;
            var p = PanelOf(sel) ?? sel as PanelConfig ?? C.Panels.FirstOrDefault(); if (p == null) { status.Text = "Añade antes un panel."; return; }
            var w = Widgets.New(d.Type); (p.Fit ? p.Center : p.End).Add(w); Select(w); Changed();
        };
        b.MouseMove += (_, e) => { if (e.LeftButton == MouseButtonState.Pressed && (e.GetPosition(null) - st).Length > 5) { DragDrop.DoDragDrop(b, new DataObject("edeskx", Widgets.New(d.Type)), DragDropEffects.Move); Outline(); } };
        return b;
    }

    // ---------- Selección y listas ----------
    static PanelConfig PanelOf(object o) => o is WidgetConfig w ? C.Panels.FirstOrDefault(p => p.Zones.Any(z => z.Contains(w))) : null;
    internal void Select(object o)
    {
        sel = o; inspActions.Children.Clear();
        inspTitle.Text = o switch { WidgetConfig w => Widgets.Def(w.Type).Name, PanelConfig p => p.Name, Config => "Ajustes generales", _ => "Nada seleccionado" };
        void B(string t, Action a) { var b = new Button { Content = t, Margin = new(0, 0, 6, 0) }; b.Click += (_, _) => a(); inspActions.Children.Add(b); }
        if (o is WidgetConfig x) { B("Ver panel", () => Select(PanelOf(x))); B("Duplicar", Duplicate); B("Eliminar", Delete); }
        else if (o is PanelConfig) { B("Duplicar", Duplicate); B("Eliminar", Delete); }
        insp.Show(o);
        if (o is Config) insp.Children.Add(Startup());
        List(); Outline();
    }
    FrameworkElement Startup()
    {
        var c = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch }; System.Windows.Automation.AutomationProperties.SetName(c, "Al iniciar sesión en Windows");
        foreach (var n in new[] { "Escritorio de Windows", "Abrir EDeskX después (normal)", "Entrar directamente en mi escritorio" }) c.Items.Add(n);
        int Now() => DirectStart.Enabled ? 2 : DirectStart.RunEnabled ? 1 : 0; c.SelectedIndex = Now(); bool busy = false;
        c.SelectionChanged += (_, _) =>
        {
            if (busy) return; int i = c.SelectedIndex; var err = DirectStart.Set(i == 2); if (err == null) DirectStart.SetRun(i == 1);
            if (err != null) MessageBox.Show(this, "No se ha podido cambiar.\n" + err, "EDeskX");
            busy = true; c.SelectedIndex = Now(); busy = false;
        };
        var s = new StackPanel { Margin = new(0, 4, 0, 8) };
        s.Children.Add(new TextBlock { Text = "Al iniciar sesión en Windows", FontSize = 12, Opacity = .75, Margin = new(0, 0, 0, 3) }); s.Children.Add(c);
        s.Children.Add(new TextBlock { Text = "La entrada directa funciona si tu escritorio está activo. Si un arranque falla, se desactiva sola y vuelve el escritorio de Windows.", FontSize = 11, Opacity = .65, TextWrapping = TextWrapping.Wrap, Margin = new(0, 5, 0, 0) });
        return s;
    }
    void List()
    {
        panelList.Children.Clear(); var cur = PanelOf(sel) ?? sel as PanelConfig;
        if (C.Panels.Count == 0) panelList.Children.Add(new TextBlock { Text = "Todavía no hay paneles.", Opacity = .65 });
        foreach (var p in C.Panels)
        {
            var s = new StackPanel(); s.Children.Add(new TextBlock { Text = p.Name, TextTrimming = TextTrimming.CharacterEllipsis }); s.Children.Add(new TextBlock { Text = p.Enabled ? p.Edge.ToString() : "Oculto", FontSize = 11, Opacity = .6 });
            var b = new Border { Child = s, Padding = new(10, 6, 10, 6), CornerRadius = new(5), Margin = new(0, 1, 0, 1), Cursor = Cursors.Hand, Background = p == cur ? Ui.Brush("#404C8DFF") : Brushes.Transparent }; b.MouseLeftButtonUp += (_, _) => Select(p); panelList.Children.Add(b);
        }
    }
    void FillMonitors()
    {
        filling = true; monBox.Items.Clear(); int i = 1; var keep = mon?.Name; var all = Native.Monitors();
        foreach (var m in all) monBox.Items.Add(new ComboBoxItem { Content = $"{i++}: {m.Bounds.W}×{m.Bounds.H}{(m.Primary ? " (principal)" : "")}", Tag = m });
        mon = all.FirstOrDefault(m => m.Name == keep) ?? all.FirstOrDefault(m => m.Primary) ?? all[0]; monBox.SelectedIndex = all.IndexOf(mon); filling = false;
    }

    // ---------- Lienzo ----------
    void Draw()
    {
        var all = Native.Monitors(); mon = all.FirstOrDefault(m => m.Name == mon.Name) ?? all[0];
        screen.Width = mon.Bounds.W / mon.Scale; screen.Height = mon.Bounds.H / mon.Scale; views.Children.Clear(); Backdrop();
        Compose(views, C, mon, all);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Outline());
    }
    readonly Border desk = new(); string shown;
    /// <summary>Con paneles de cristal, el lienzo muestra el escritorio de verdad: es lo que se ve a través de ellos.</summary>
    async void Backdrop()
    {
        if (Glass.Failed || !C.Panels.Any(p => p.Glass) || shown == mon.Name + mon.Bounds.W) return; var m = mon; shown = m.Name + m.Bounds.W; desk.Background = null;
        await Task.Delay(300); var px = await Glass.Snapshot(m.Bounds); if (m.Name != mon.Name) return; if (px == null || px.Length != m.Bounds.W * m.Bounds.H * 4) { shown = null; return; }
        desk.Background = new ImageBrush(BitmapSource.Create(m.Bounds.W, m.Bounds.H, 96, 96, PixelFormats.Bgr32, null, px, m.Bounds.W * 4)) { Stretch = Stretch.Fill };
    }
    public static void Compose(Panel to, Config c, Monitor mon, List<Monitor> all)
    {
        double W = mon.Bounds.W / mon.Scale, H = mon.Bounds.H / mon.Scale;
        foreach (var p in c.Panels.Where(p => p.Enabled && Manager.Targets(p.Monitor, all).Contains(mon)).OrderBy(p => p.Layer == LayerMode.Encima))
        {
            var v = new PanelView(p, true) { MonitorHandle = mon.Handle, Stage = mon, Margin = Layout.Insets(c, p, mon, all) };
            if (p.Edge == Edge.Flotante)
            {
                v.HorizontalAlignment = HorizontalAlignment.Left; v.VerticalAlignment = VerticalAlignment.Top; v.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); double o = PanelView.Overflow(p);
                var q = p.Outer;
                v.Margin = new(q.Left + (W - q.Left - q.Right - v.DesiredSize.Width + 2 * o) * p.X / 100 - o, q.Top + (H - q.Top - q.Bottom - v.DesiredSize.Height + 2 * o) * p.Y / 100 - o, -9999, -9999);
            }
            else { double t = p.Thickness + p.Near + PanelView.Overflow(p); if (p.IsVertical) { v.Width = t; v.HorizontalAlignment = p.Edge == Edge.Izquierda ? HorizontalAlignment.Left : HorizontalAlignment.Right; } else { v.Height = t; v.VerticalAlignment = p.Edge == Edge.Superior ? VerticalAlignment.Top : VerticalAlignment.Bottom; } }
            to.Children.Add(v);
        }
    }
    Rect Bounds(FrameworkElement e) { try { return e.TransformToAncestor(screen).TransformBounds(new Rect(e.RenderSize)); } catch { return Rect.Empty; } }
    void Box(Rect r, bool fill = false) { if (r.IsEmpty) return; double k = Px; var q = new Rectangle { Width = r.Width + 4 * k, Height = r.Height + 4 * k, Stroke = Accent, StrokeThickness = 2 * k, RadiusX = 4 * k, RadiusY = 4 * k, Fill = fill ? Ui.Brush("#404C8DFF") : null }; Canvas.SetLeft(q, r.X - 2 * k); Canvas.SetTop(q, r.Y - 2 * k); overlay.Children.Add(q); }
    /// <summary>Grosor de un píxel real en las unidades del lienzo (que está escalado).</summary>
    double Px { get { try { return 1 / screen.TransformToAncestor(this).TransformBounds(new Rect(0, 0, 1, 1)).Width; } catch { return 2; } } }
    void Outline()
    {
        overlay.Children.Clear();
        foreach (PanelView v in views.Children)
            if (v.P == sel) { var b = Bounds(v.Bar); Rings(b, v.P.Outer, v.P.Inner); Box(b); }
            else if (sel is WidgetConfig w && v.ZonePanels.SelectMany(z => z.Children.Cast<FrameworkElement>()).FirstOrDefault(e => e.Tag == w) is { } el) { var b = Bounds(el); Rings(b, w.Outer, Inspector.Pads(w) ? w.Inner : default); Box(b); }
    }
    /// <summary>Margin en naranja y padding en verde, como en los inspectores web.</summary>
    void Rings(Rect b, Sides outer, Sides inner)
    {
        if (b.IsEmpty) return; if (outer != default) overlay.Children.Add(BoxEditor.Ring(BoxEditor.Grow(b, outer, 1), b, BoxEditor.MarginColor));
        if (inner != default) overlay.Children.Add(BoxEditor.Ring(b, BoxEditor.Grow(b, inner, -1), BoxEditor.PaddingColor));
    }
    Point start; (PanelView v, WidgetConfig w) held; bool moving;
    void Down(object s, MouseButtonEventArgs e)
    {
        WidgetConfig w = null; PanelView v = null;
        for (var d = e.OriginalSource as DependencyObject; d != null && d != screen; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d)) { if (d is FrameworkElement { Tag: WidgetConfig x }) w ??= x; if (d is PanelView y) { v = y; break; } }
        e.Handled = true; Focus(); if (v == null) { Select(null); return; }
        Select(w != null ? w : v.P); held = (v, w); start = e.GetPosition(screen); moving = false; screen.CaptureMouse();
    }
    void Move(object s, MouseEventArgs e)
    {
        if (held.v == null || e.LeftButton != MouseButtonState.Pressed) return; var p = e.GetPosition(screen); if (!moving && (p - start).Length < 6 * Px) return;
        if (held.w != null) { var w = held.w; held = default; screen.ReleaseMouseCapture(); DragDrop.DoDragDrop(screen, new DataObject("edeskx", w), DragDropEffects.Move); Outline(); return; }
        moving = true; screen.Cursor = Cursors.SizeAll; overlay.Children.Clear(); double t = held.v.P.Thickness; var (ed, r) = Target(p, held.v); Box(r, true);
    }
    (Edge, Rect) Target(Point p, PanelView v)
    {
        double W = screen.Width, H = screen.Height, t = v.P.Thickness; var near = new[] { (Edge.Superior, p.Y / H), (Edge.Inferior, 1 - p.Y / H), (Edge.Izquierda, p.X / W), (Edge.Derecha, 1 - p.X / W) }.MinBy(x => x.Item2);
        if (near.Item2 < .16) return (near.Item1, near.Item1 switch { Edge.Superior => new(0, 0, W, t), Edge.Inferior => new(0, H - t, W, t), Edge.Izquierda => new(0, 0, t, H), _ => new(W - t, 0, t, H) });
        var b = Bounds(v.Bar); if (v.P.Edge != Edge.Flotante) b = new(0, 0, Math.Min(400, W * .4), t); double x = v.P.Edge == Edge.Flotante ? b.X + p.X - start.X : p.X - b.Width / 2, y = v.P.Edge == Edge.Flotante ? b.Y + p.Y - start.Y : p.Y - b.Height / 2;
        return (Edge.Flotante, new(Math.Clamp(x, 0, Math.Max(0, W - b.Width)), Math.Clamp(y, 0, Math.Max(0, H - b.Height)), b.Width, b.Height));
    }
    void Up(object s, MouseButtonEventArgs e)
    {
        screen.ReleaseMouseCapture(); screen.Cursor = null; var v = held.v; held = default; if (v == null || !moving) return; moving = false;
        var (ed, r) = Target(e.GetPosition(screen), v); var p = v.P; p.MoveTo(ed);
        if (ed == Edge.Flotante) { var o = p.Outer; p.X = Math.Round(Math.Clamp(100 * (r.X - o.Left) / Math.Max(1, screen.Width - o.Left - o.Right - r.Width), 0, 100), 1); p.Y = Math.Round(Math.Clamp(100 * (r.Y - o.Top) / Math.Max(1, screen.Height - o.Top - o.Bottom - r.Height), 0, 100), 1); }
        Select(p); Changed();
    }
    (PanelView v, int zone, int index, Rect mark)? Spot(DragEventArgs e)
    {
        var p = e.GetPosition(screen); PanelView best = null; double bd = 60 * Px;
        foreach (PanelView v in views.Children) { var b = Bounds(v.Bar); double dx = Math.Max(0, Math.Max(b.Left - p.X, p.X - b.Right)), dy = Math.Max(0, Math.Max(b.Top - p.Y, p.Y - b.Bottom)), d = Math.Sqrt(dx * dx + dy * dy); if (d <= bd) { bd = d; best = v; } }
        if (best == null) return null; bool vert = best.P.IsVertical; var bar = Bounds(best.Bar); double m = vert ? p.Y : p.X; int zone;
        if (best.P.Fit) zone = Enumerable.Range(0, 3).Where(i => best.P.Zones[i].Count > 0).DefaultIfEmpty(1).MinBy(i => { var b = Bounds(best.ZonePanels[i]); return Math.Max(0, Math.Max((vert ? b.Top : b.Left) - m, m - (vert ? b.Bottom : b.Right))); });
        else zone = Math.Clamp((int)(3 * (vert ? (p.Y - bar.Top) / bar.Height : (p.X - bar.Left) / bar.Width)), 0, 2);
        var kids = best.ZonePanels[zone].Children.Cast<FrameworkElement>().Select(Bounds).ToList(); int idx = kids.Count(b => m > (vert ? b.Top + b.Height / 2 : b.Left + b.Width / 2));
        double at = kids.Count == 0 ? zone switch { 0 => vert ? bar.Top + 6 : bar.Left + 6, 1 => vert ? bar.Top + bar.Height / 2 : bar.Left + bar.Width / 2, _ => vert ? bar.Bottom - 6 : bar.Right - 6 } : idx < kids.Count ? (vert ? kids[idx].Top : kids[idx].Left) : (vert ? kids[^1].Bottom : kids[^1].Right);
        return (best, zone, idx, vert ? new(bar.Left, at, bar.Width, 0) : new(at, bar.Top, 0, bar.Height));
    }
    void Over(object s, DragEventArgs e) { e.Handled = true; overlay.Children.Clear(); var t = e.Data.GetDataPresent("edeskx") ? Spot(e) : null; e.Effects = t == null ? DragDropEffects.None : DragDropEffects.Move; if (t != null) Box(t.Value.mark, true); }
    void Dropped(object s, DragEventArgs e)
    {
        if (e.Data.GetData("edeskx") is not WidgetConfig w || Spot(e) is not { } t) return; var to = t.v.P.Zones[t.zone]; int i = t.index;
        foreach (var z in C.Panels.SelectMany(p => p.Zones)) { int k = z.IndexOf(w); if (k < 0) continue; z.RemoveAt(k); if (z == to && k < i) i--; }
        to.Insert(Math.Clamp(i, 0, to.Count), w); Select(w); Changed();
    }

    // ---------- Zoom ----------
    readonly Viewbox box = new() { Margin = new(16), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; readonly ScrollViewer scroller = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; double zoom = 1;
    void Zoom(double z, bool center = true)
    {
        zoom = Math.Clamp(z, 1, 8); box.MaxWidth = Math.Max(50, scroller.ActualWidth - 34); box.MaxHeight = Math.Max(50, scroller.ActualHeight - 34);
        double k = Math.Min(box.MaxWidth / screen.Width, box.MaxHeight / screen.Height) * zoom; box.MaxWidth = box.MaxHeight = double.PositiveInfinity; box.Width = screen.Width * k; box.Height = screen.Height * k;
        scroller.UpdateLayout(); Outline(); if (!center || zoom <= 1) return;
        var q = overlay.Children.OfType<Rectangle>().FirstOrDefault(); double cx = q == null ? screen.Width / 2 : Canvas.GetLeft(q) + q.Width / 2, cy = q == null ? screen.Height / 2 : Canvas.GetTop(q) + q.Height / 2;
        scroller.ScrollToHorizontalOffset(cx * k + 16 - scroller.ActualWidth / 2); scroller.ScrollToVerticalOffset(cy * k + 16 - scroller.ActualHeight / 2);
    }

    // ---------- Edición ----------
    void Changed() { if (!live.IsEnabled) live.Start(); commit.Stop(); commit.Start(); if (sel is PanelConfig p) inspTitle.Text = p.Name; }
    public void External() { Draw(); List(); insp.Show(sel); commit.Stop(); Commit(); }
    static string Snap() { var a = C.Active; C.Active = false; var s = C.ToJson(); C.Active = a; return s; }
    void Commit()
    {
        commit.Stop(); Manager.Save(); var s = Snap(); if (undo[pos] == s) return;
        undo.RemoveRange(pos + 1, undo.Count - pos - 1); undo.Add(s); if (undo.Count > 100) undo.RemoveAt(0); pos = undo.Count - 1; Buttons(); status.Text = "Guardado";
    }
    void Buttons() { undoB.IsEnabled = pos > 0; redoB.IsEnabled = pos < undo.Count - 1; }
    void Step(int d) { if (commit.IsEnabled) Commit(); if (pos + d < 0 || pos + d >= undo.Count) return; pos += d; Replace(undo[pos]); Buttons(); }
    void Replace(string json)
    {
        var c = Config.FromJson(json); c.Active = C.Active; var id = (sel as PanelConfig)?.Id ?? (sel as WidgetConfig)?.Id; bool general = sel is Config; Manager.C = c;
        Select(general ? c : (object)c.Panels.FirstOrDefault(p => p.Id == id) ?? c.Panels.SelectMany(p => p.Zones).SelectMany(z => z).FirstOrDefault(w => w.Id == id)); Draw(); Manager.Apply(); Manager.Save();
    }
    void Delete()
    {
        if (sel is PanelConfig p) { C.Panels.Remove(p); Select(C.Panels.FirstOrDefault()); Changed(); }
        else if (sel is WidgetConfig w && PanelOf(w) is { } o) { foreach (var z in o.Zones) z.Remove(w); Select(o); Changed(); }
    }
    void Duplicate()
    {
        if (sel is PanelConfig p) { var c = Config.Clone(p); c.Id = Guid.NewGuid().ToString("N"); foreach (var x in c.Zones.SelectMany(z => z)) x.Id = Guid.NewGuid().ToString("N"); c.Name += " (copia)"; C.Panels.Add(c); Select(c); Changed(); }
        else if (sel is WidgetConfig w && PanelOf(w) is { } o) { var c = Config.Clone(w); c.Id = Guid.NewGuid().ToString("N"); var z = o.Zones.First(q => q.Contains(w)); z.Insert(z.IndexOf(w) + 1, c); Select(c); Changed(); }
    }
    void Keys(object s, KeyEventArgs e)
    {
        bool ctrl = Keyboard.Modifiers == ModifierKeys.Control, typing = Keyboard.FocusedElement is TextBox;
        if (ctrl && e.Key == Key.Z && !typing) Step(-1); else if (ctrl && e.Key == Key.Y && !typing) Step(1); else if (ctrl && e.Key == Key.D) Duplicate(); else if (e.Key == Key.Delete && !typing) Delete(); else return; e.Handled = true;
    }
    void Export() { var d = new SaveFileDialog { Filter = "Diseño de EDeskX|*.edeskx", FileName = "mi-escritorio.edeskx" }; if (d.ShowDialog(this) == true) { File.WriteAllText(d.FileName, Snap()); status.Text = "Diseño exportado"; } }
    void Import()
    {
        var d = new OpenFileDialog { Filter = "Diseño de EDeskX|*.edeskx;*.json" }; if (d.ShowDialog(this) != true) return;
        try { Replace(File.ReadAllText(d.FileName)); Commit(); status.Text = "Diseño importado"; } catch (Exception e) { MessageBox.Show(this, "Ese archivo no es un diseño válido.\n" + e.Message, "EDeskX"); }
    }

    // ---------- Activar con prueba de 15 s ----------
    void Active()
    {
        active.Content = C.Active ? "Volver al escritorio de Windows" : "Activar mi escritorio"; active.Background = C.Active ? null : Accent; if (C.Active) active.ClearValue(BackgroundProperty);
        status.Text = C.Active ? "Activo: los cambios se ven al momento" : "Sin activar: Windows sigue como siempre";
    }
    void ToggleActive()
    {
        if (C.Active) { Manager.SetActive(false); return; }
        if (C.Panels.All(p => !p.Enabled)) { MessageBox.Show(this, "Añade al menos un panel visible antes de activar.", "EDeskX"); return; }
        Manager.SetActive(true, true); int n = 15; bool keep = false;
        var w = new Window { Title = "EDeskX", Owner = this, Width = 420, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ThemeMode = ThemeMode.Dark, Topmost = true, ShowInTaskbar = false };
        var t = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 18) }; void Txt() => t.Text = $"Si no confirmas, en {n} s vuelve el escritorio de Windows."; Txt();
        var ok = new Button { Content = "Conservar", IsDefault = true, Background = Accent }; ok.Click += (_, _) => { keep = true; w.Close(); }; var no = new Button { Content = "Revertir ahora", IsCancel = true, Margin = new(8, 0, 0, 0) };
        var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; bs.Children.Add(ok); bs.Children.Add(no);
        var st = new StackPanel { Margin = new(22) }; st.Children.Add(new TextBlock { Text = "¿Conservar este escritorio?", FontSize = 18, FontWeight = FontWeights.SemiBold }); st.Children.Add(t); st.Children.Add(bs); w.Content = st;
        var tm = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; tm.Tick += (_, _) => { n--; Txt(); if (n <= 0 || !C.Active) w.Close(); }; tm.Start(); w.ShowDialog(); tm.Stop();
        if (keep && C.Active) { Manager.Trial = false; Manager.Save(); } else Manager.SetActive(false);
    }
}
