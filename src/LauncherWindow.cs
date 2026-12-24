using System.Windows.Input;
using System.Windows.Interop;
using System.Diagnostics;
using System.Windows.Media.Animation;
namespace EDeskX;

/// <summary>Lanzador propio: carpetas por tipo de app, filtros y búsqueda.</summary>
public class LauncherWindow : Window
{
    const string Home = "", Every = "*", HiddenApps = "**";
    static LauncherWindow cur; static DateTime closedAt;
    static LauncherData D => LauncherData.Current;
    readonly StackPanel body = new(); readonly WrapPanel chips = new() { HorizontalAlignment = HorizontalAlignment.Center }; readonly TextBox box = new(); readonly ScrollViewer scroll; readonly bool full;
    readonly Dictionary<Pin, Border> cells = []; readonly List<(Border b, Action open)> items = [];   // items: lo que se puede recorrer con las flechas
    readonly bool glassy; GlassSurface glass; readonly ScaleTransform zoom = new(1, 1); readonly Border root, pill;
    // Lo que se dibuja como pieza de cristal: elemento, redondeo y si se desplaza con el contenido.
    readonly List<(FrameworkElement el, double radius, bool inside)> pieces = []; Border chipOn; readonly Blob pick = new(), chip = new(); readonly Stopwatch clock = Stopwatch.StartNew(); bool fresh = true;
    List<Pin> all = []; string view = Home, group = ""; int sel; bool closing, paused;

    public static void Toggle()
    {
        if (cur != null) { cur.Leave(); return; }
        if ((DateTime.Now - closedAt).TotalMilliseconds < 250) return;
        cur = new LauncherWindow(); cur.Show(); cur.Activate();
        Native.SetForegroundWindow(new WindowInteropHelper(cur).Handle); cur.box.Focus();
    }
    /// <summary>Solo para la autoprueba: el contenido ya cargado en una vista concreta.</summary>
    public static async Task<LauncherWindow> Test(string view, string group = "", string search = "")
    {
        var w = new LauncherWindow { ShowActivated = false }; w.paused = true; w.testing = true; w.Show(); w.all = await Catalog.Load(); w.Go(view, group); w.box.Text = search; return w;
    }
    bool testing; public int Count => items.Count; public string Names => string.Join(";", cells.Where(c => items.Any(i => i.b == c.Value)).Select(c => c.Key.Name));

    LauncherWindow()
    {
        var c = Manager.C; full = c.Launcher == LauncherMode.PantallaCompleta; var fg = Ui.Brush(c.LauncherForeground, Colors.White); glassy = c.LauncherGlass && !Glass.Failed;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;
        Title = "EDeskX lanzador"; Foreground = fg; FontFamily = new("Segoe UI Variable Text"); WindowStartupLocation = WindowStartupLocation.Manual; UseLayoutRounding = true;

        // --- Búsqueda ---
        box.FontSize = 17; box.Foreground = fg; box.CaretBrush = fg; box.BorderThickness = new(0); box.Background = Brushes.Transparent; box.VerticalContentAlignment = VerticalAlignment.Center;
        box.Style = null; box.Template = Plain(); System.Windows.Automation.AutomationProperties.SetName(box, "Buscar aplicaciones");
        var hint = new TextBlock { Text = "Buscar aplicaciones", FontSize = 17, Opacity = .6, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center, Margin = new(2, 0, 0, 0) };
        var field = new DockPanel(); var lens = new TextBlock { Text = "\uE721", FontFamily = Ui.Glyphs, FontSize = 16, Opacity = .8, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0) }; field.Children.Add(lens);
        var inner = new Grid(); inner.Children.Add(hint); inner.Children.Add(box); field.Children.Add(inner);
        pill = new Border { Child = field, Height = 46, CornerRadius = new(23), Padding = new(18, 0, 18, 0), Background = Ui.Brush("#30FFFFFF"), BorderBrush = Ui.Brush("#40FFFFFF"), BorderThickness = new(1), Margin = new(20, full ? 56 : 18, 20, 14), Cursor = Cursors.IBeam };
        if (glassy) { pill.Background = Brushes.Transparent; pill.BorderBrush = null; }
        if (full) pill.Width = 520; pill.MouseLeftButtonDown += (_, _) => box.Focus();
        chips.Margin = new(16, 0, 16, 10);
        var top = new StackPanel(); top.Children.Add(pill); top.Children.Add(chips);

        body.RenderTransform = zoom; body.MaxWidth = 1360; body.Margin = full ? new(40, 6, 40, 60) : new(14, 2, 14, 16);   // ancho contenido: en pantallas anchas la vista no tiene que recorrerla entera
        scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
        var dock = new DockPanel(); DockPanel.SetDock(top, Dock.Top); dock.Children.Add(top); dock.Children.Add(scroll);
        root = new Border { Background = Ui.Brush(glassy ? "#01000000" : c.LauncherBackground, Colors.Black), CornerRadius = new(full ? 0 : 18), Child = dock, RenderTransformOrigin = new(.5, .5), RenderTransform = new ScaleTransform(1, 1) };
        Content = root;
        box.TextChanged += (_, _) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Hidden; Draw(); };
        PreviewKeyDown += Key; PreviewMouseDown += (_, a) => { var q = a.GetPosition(this); glass?.Ripple(q.X, q.Y); };
        root.MouseLeftButtonUp += (_, _) => Leave();
        top.MouseLeftButtonUp += (_, a) => a.Handled = true;
        Deactivated += (_, _) => Leave();
        SourceInitialized += (_, _) => Place(); Loaded += (_, _) => Place();
        if (glassy)
        {
            var g = glass = Glass.Create(true, true, "EDeskX cristal del lanzador"); g.Through = !full; Behind.Own.TryRemove(g.Hwnd, out _); IntPtr me = 0; RECT last = default;
            void Sync(object o, EventArgs e)
            {
                if (me == 0) me = new WindowInteropHelper(this).Handle; if (!Native.GetWindowRect(me, out var r) || r.W < 50) return;
                double k = VisualTreeHelper.GetDpi(this).DpiScaleX, m = full ? 40 : 0;   // a pantalla completa, los bordes brillantes quedan fuera
                g.Set(r, k, new Rect(-m, -m, r.W / k + 2 * m, r.H / k + 2 * m), full ? 0 : 22, full ? 14 : 6, 1, .6, 0, Ui.Col(c.LauncherBackground), Opacity, [], Lenses());
                if (!r.Equals(last)) { last = r; Native.SetWindowPos(g.Hwnd, me, r.L, r.T, r.W, r.H, 0x50); }
            }
            CompositionTarget.Rendering += Sync; Closed += (_, _) => { CompositionTarget.Rendering -= Sync; g.Dispose(); };
        }
        root.MouseLeftButtonUp += (_, _) => Leave();
        top.MouseLeftButtonUp += (_, a) => a.Handled = true;
        Deactivated += (_, _) => Leave();
        Loaded += async (_, _) =>
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
                ((ScaleTransform)root.RenderTransform).BeginAnimation(p, new DoubleAnimation(full ? 1.08 : .94, 1, TimeSpan.FromMilliseconds(340)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } });
            Native.GetCursorPos(out var at); var q = PointFromScreen(new(at.X, at.Y)); glass?.Ripple(Math.Clamp(q.X, 0, ActualWidth), Math.Clamp(q.Y, 0, ActualHeight));   // una onda desde donde se ha pulsado
            if (Catalog.All?.IsCompleted != true) body.Children.Add(Note("Cargando aplicaciones…"));
            all = await Catalog.Load(); Draw();
        };
    }
    /// <summary>Cuadro de texto sin los adornos de Windows: el aspecto lo pone la cápsula que lo rodea.</summary>
    static ControlTemplate Plain()
    {
        var h = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" }; h.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center); return new ControlTemplate(typeof(TextBox)) { VisualTree = h };
    }
    void Place()
    {
        Native.GetCursorPos(out var c);
        var m = Native.Monitors().FirstOrDefault(x => c.X >= x.Bounds.L && c.X < x.Bounds.R && c.Y >= x.Bounds.T && c.Y < x.Bounds.B) ?? Native.Monitors()[0];
        var b = m.Bounds; int w = full ? b.W : Math.Min((int)(820 * m.Scale), b.W), h = full ? b.H : Math.Min((int)(700 * m.Scale), b.H - 120);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, 0, (testing ? -20000 : 0) + b.L + (b.W - w) / 2, b.T + (b.H - h) / 2, w, h, 0x14);
    }

    // ---------- Qué hay en cada carpeta ----------
    static string FolderOf(Pin p) => D.Folders.GetValueOrDefault(p.Aumid, p.Folder);
    static string GroupOf(Pin p) => D.Folders.ContainsKey(p.Aumid) ? "" : p.Group;
    IEnumerable<Pin> Visible => all.Where(p => !D.Hidden.Contains(p.Aumid));
    /// <summary>Las carpetas fijas que tengan algo y, detrás, las que haya creado el usuario.</summary>
    List<string> FolderList() { var used = Visible.Select(FolderOf).ToHashSet(); var known = Folders.All.Select(f => f.name).ToList(); return [.. known.Where(f => used.Contains(f) && f != Folders.Docs), .. used.Except(known).Order(StringComparer.CurrentCultureIgnoreCase), .. used.Contains(Folders.Docs) ? new[] { Folders.Docs } : []]; }
    void Go(string v, string g = "")
    {
        // Entrar en una carpeta acerca; volver, aleja. Entre filtros, las piezas entran una a una.
        bool into = (view == Home || g != "") && v is not (Home or Every) && sel < items.Count, back = v == Home || group != "" && g == ""; var from = into ? Middle(items[sel].b) : new Point(body.ActualWidth / 2, 160);
        (zoom.CenterX, zoom.CenterY) = (from.X, from.Y); if (view != v || group != g) { fresh = true; Zoom(into ? .55 : back ? 1.14 : .96); }
        (view, group) = (v, g); if (box.Text != "") box.Text = ""; else Draw();
    }
    Point Middle(FrameworkElement e) => e.IsDescendantOf(body) ? e.TransformToAncestor(body).Transform(new(e.ActualWidth / 2, e.ActualHeight / 2)) : new();
    void Zoom(double k) { foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) zoom.BeginAnimation(p, new DoubleAnimation(k, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut } }); }
    void Back() { if (group != "") Go(view); else if (view != Home) Go(Home); else Leave(); }

    // ---------- Dibujo ----------
    void Draw()
    {
        if (all.Count == 0) return;
        foreach (var b in cells.Values) (b.Parent as Panel)?.Children.Remove(b);
        body.Children.Clear(); items.Clear(); pieces.Clear(); pieces.Add((pill, 23, false)); Chips(); scroll.ScrollToTop();
        var text = box.Text.Trim();
        if (text != "") Search(text);
        else if (view == Home) HomeView();
        else
        {
            var list = view switch { Every => Visible.Where(p => FolderOf(p) != Folders.Docs), HiddenApps => all.Where(p => D.Hidden.Contains(p.Aumid)), _ => Visible.Where(p => FolderOf(p) == view) };
            var l = list.ToList(); if (group != "") l = [.. l.Where(p => GroupOf(p) == group)];
            Title_(group != "" ? group : view == Every ? "Todas" : view == HiddenApps ? "Ocultas" : view, l.Count, true);
            // Tres o más del mismo paquete van juntas en una subcarpeta, para que no tapen lo demás.
            var packs = view is Every or HiddenApps || group != "" ? [] : l.Where(p => GroupOf(p) != "").GroupBy(GroupOf).Where(g => g.Count() >= 3).ToList();
            var inside = packs.SelectMany(g => g).ToHashSet();
            if (packs.Count > 0) Section(null, packs.OrderBy(g => g.Key).Select(g => FolderTile(g.Key, "\uE8B7", [.. g], () => Go(view, g.Key))));
            Section(packs.Count > 0 ? "Aplicaciones" : null, l.Where(p => !inside.Contains(p)).Select(CellOf));
            if (l.Count == 0) body.Children.Add(Note("Esta carpeta está vacía"));
        }
        Select(0); pick.Jump = true; Cascade(text == "" && fresh); if (text == "") fresh = false; else fresh = true;
        body.BeginAnimation(OpacityProperty, new DoubleAnimation(text == "" ? .2 : .75, 1, TimeSpan.FromMilliseconds(140)));
    }
    void HomeView()
    {
        // Primero lo que se tiene más a mano: favoritas y, para completar la fila, lo que más se abre desde aquí.
        var by = Visible.GroupBy(p => p.Aumid).ToDictionary(g => g.Key, g => g.First()); int row = full ? 10 : 6;
        var near = D.Favorites.Where(by.ContainsKey).Concat(D.Uses.OrderByDescending(u => u.Value).Select(u => u.Key).Where(k => by.ContainsKey(k) && !D.Favorites.Contains(k)).Take(Math.Max(0, row - D.Favorites.Count))).Select(k => by[k]).ToList();
        if (near.Count > 0) Section("Favoritas y más usadas", near.Select(CellOf));
        Section(near.Count > 0 ? "Carpetas" : null, FolderList().Select(f => FolderTile(f, Folders.Glyph(f), [.. Visible.Where(p => FolderOf(p) == f)], () => Go(f))));
        body.Children.Add(Note("Escribe para buscar · Clic derecho en una app para hacerla favorita o cambiarla de carpeta"));
    }
    void Search(string text)
    {
        var ci = System.Globalization.CultureInfo.CurrentCulture.CompareInfo; const System.Globalization.CompareOptions O = System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        // Primero las que empiezan así, luego las que tienen una palabra que empieza así y luego el resto; los manuales, siempre al final.
        int Rank(Pin p) { int i = ci.IndexOf(p.Name, text, O); return i < 0 ? -1 : (FolderOf(p) == Folders.Docs ? 10 : 0) + (i == 0 ? 0 : !char.IsLetterOrDigit(p.Name[i - 1]) ? 1 : 2); }
        var hits = Visible.Select(p => (p, r: Rank(p))).Where(x => x.r >= 0).OrderBy(x => x.r).ThenByDescending(x => D.Uses.GetValueOrDefault(x.p.Aumid)).ToList();
        var folders = FolderList().Where(f => ci.IndexOf(f, text, O) == 0).ToList();
        Section(null, hits.Where(h => h.r < 10).Select(h => CellOf(h.p)));
        if (folders.Count > 0) Section("Carpetas", folders.Select(f => FolderTile(f, Folders.Glyph(f), [.. Visible.Where(p => FolderOf(p) == f)], () => Go(f))));
        if (hits.Any(h => h.r >= 10)) Section(Folders.Docs, hits.Where(h => h.r >= 10).Select(h => CellOf(h.p)));
        if (items.Count == 0) body.Children.Add(Note("Ninguna aplicación coincide"));
    }
    static TextBlock Note(string t) => new() { Text = t, Opacity = .7, FontSize = 13, HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new(20) };
    void Title_(string t, int n, bool back)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8, 6, 0, 10) };
        var b = new Border { Child = new TextBlock { Text = "\uE72B", FontFamily = Ui.Glyphs, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, Width = 34, Height = 34, CornerRadius = new(17), Background = Ui.Brush("#28FFFFFF"), Cursor = Cursors.Hand, ToolTip = "Volver (Esc)", Margin = new(0, 0, 12, 0) };
        if (glassy) { b.Background = Brushes.Transparent; pieces.Add((b, 17, true)); }
        b.MouseLeftButtonUp += (_, a) => { a.Handled = true; Back(); }; System.Windows.Automation.AutomationProperties.SetName(b, "Volver"); s.Children.Add(b);
        s.Children.Add(new TextBlock { Text = t, FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); s.Children.Add(new TextBlock { Text = n.ToString(), FontSize = 15, Opacity = .65, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(10, 0, 0, 5) });
        body.Children.Add(s);
    }
    void Section(string head, IEnumerable<(Border b, Action open)> what)
    {
        var l = what.ToList(); if (l.Count == 0) return;
        if (head != null) body.Children.Add(new TextBlock { Text = head, FontSize = 15, FontWeight = FontWeights.SemiBold, Opacity = .85, Margin = new(8, 14, 0, 8) });
        var g = new WrapPanel(); foreach (var i in l) { g.Children.Add(i.b); items.Add(i); } body.Children.Add(g);
    }
    void Chips()
    {
        chips.Children.Clear();
        void Chip(string v, string t, string glyph)
        {
            bool on = view == v && box.Text == ""; var ink = on ? Ui.Brush("#FF14183A") : Foreground;
            var s = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; s.Children.Add(new TextBlock { Text = glyph, FontFamily = Ui.Glyphs, FontSize = 13, Foreground = ink, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 7, 0) }); s.Children.Add(new TextBlock { Text = t, FontSize = 13, Foreground = ink, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal });
            var b = new Border { Child = s, Height = 32, CornerRadius = new(16), Padding = new(13, 0, 14, 0), Margin = new(3), Background = glassy ? Brushes.Transparent : Ui.Brush(on ? "#F2FFFFFF" : "#24FFFFFF"), Cursor = Cursors.Hand };
            if (glassy) { pieces.Add((b, 16, false)); if (on) chipOn = b; }
            if (!on) { var rest = b.Background; b.MouseEnter += (_, _) => b.Background = Ui.Brush(glassy ? "#26FFFFFF" : "#44FFFFFF"); b.MouseLeave += (_, _) => b.Background = rest; }
            System.Windows.Automation.AutomationProperties.SetName(b, t); b.MouseLeftButtonUp += (_, a) => { a.Handled = true; Go(v); box.Focus(); }; chips.Children.Add(b);
        }
        chipOn = null; foreach (var (v, t, g) in Filters()) Chip(v, t, g);
    }
    List<(string v, string t, string g)> Filters() { List<(string, string, string)> l = [(Home, "Inicio", "\uE80F"), (Every, "Todas", "\uE71D"), .. FolderList().Select(f => (f, f, Folders.Glyph(f)))]; if (D.Hidden.Count > 0) l.Add((HiddenApps, "Ocultas", "\uED1A")); return l; }

    double IconSize => Manager.C.LauncherIcon;
    (Border, Action) CellOf(Pin p) => (cells.TryGetValue(p, out var b) ? b : cells[p] = Cell(p, IconSize), () => Open(p));
    Border Cell(Pin p, double s)
    {
        var img = new Image { Width = s, Height = s }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); Icons.Load(img, Icons.Small + p.Target);
        var st = new StackPanel(); st.Children.Add(img);
        st.Children.Add(new TextBlock { Text = p.Name, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34, Margin = new(0, 8, 0, 0), FontSize = 12.5 });
        var b = Hot(new Border { Child = st, Width = CellW, Height = s + 66, Padding = new(6, 10, 6, 4), CornerRadius = new(12), ToolTip = p.Name }, () => Open(p));
        b.MouseRightButtonUp += (_, a) => { a.Handled = true; Menu(p, b); }; System.Windows.Automation.AutomationProperties.SetName(b, p.Name);
        // Arrastrarla hasta el dock la ancla allí.
        Point? down = null; b.PreviewMouseLeftButtonDown += (_, a) => down = a.GetPosition(this); b.PreviewMouseLeftButtonUp += (_, _) => down = null;
        b.MouseMove += (_, a) => { if (down is not { } d || a.LeftButton != MouseButtonState.Pressed) return; var v = a.GetPosition(this) - d; if (Math.Abs(v.X) < 8 && Math.Abs(v.Y) < 8) return; down = null; Drag(p, b); };
        return b;
    }
    void Drag(Pin p, Border b)
    {
        var me = new WindowInteropHelper(this).Handle; var ex = Native.GetLong(me, -20);
        // A pantalla completa taparía el dock: mientras se arrastra se aparta y deja pasar el ratón.
        if (full) { Native.AddExStyle(me, 0x20); BeginAnimation(OpacityProperty, Ui.To(.12, 160)); }
        try { var d = new DataObject(); d.SetData(Drops.Own, p.Name); Drops.Dragging = p; DragDrop.DoDragDrop(b, d, DragDropEffects.Link); } catch (Exception e) { Log.Write("Arrastrar: " + e.Message); } finally { Drops.Dragging = null; }
        if (full && !closing) { Native.SetLong(me, -20, ex); BeginAnimation(OpacityProperty, Ui.To(1, 160)); }
    }
    double CellW => Math.Max(104, IconSize + 48);
    /// <summary>Carpeta al estilo de Android: enseña dentro los primeros iconos.</summary>
    (Border, Action) FolderTile(string name, string glyph, List<Pin> apps, Action open)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Rows = 3, Margin = new(11) };
        foreach (var p in apps.OrderByDescending(p => D.Uses.GetValueOrDefault(p.Aumid)).ThenBy(p => GroupOf(p) != "" && apps.Any(x => GroupOf(x) == "")).Take(9)) { var i = new Image { Margin = new(4) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); Icons.Load(i, Icons.Small + p.Target); g.Children.Add(i); }
        var card = new Border { Child = g, Width = 128, Height = 128, CornerRadius = new(28), Background = Ui.Brush("#2EFFFFFF"), BorderBrush = Ui.Brush("#40FFFFFF"), BorderThickness = new(1) };
        if (glassy) { card.Background = Brushes.Transparent; card.BorderBrush = null; pieces.Add((card, 30, true)); }
        var n = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 9, 0, 0) }; n.Children.Add(new TextBlock { Text = glyph, FontFamily = Ui.Glyphs, FontSize = 13, Margin = new(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center }); n.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold, MaxWidth = 134, TextTrimming = TextTrimming.CharacterEllipsis });
        var s = new StackPanel(); s.Children.Add(card); s.Children.Add(n); s.Children.Add(new TextBlock { Text = apps.Count == 1 ? "1 elemento" : $"{apps.Count} elementos", FontSize = 12, Opacity = .7, HorizontalAlignment = HorizontalAlignment.Center });
        var b = Hot(new Border { Child = s, Width = full ? 184 : 172, Padding = new(8, 12, 8, 10), CornerRadius = new(18), Margin = new(2) }, open); System.Windows.Automation.AutomationProperties.SetName(b, "Carpeta " + name);
        return (b, open);
    }
    Border Hot(Border b, Action open)
    {
        b.Background = Brushes.Transparent; b.Cursor = Cursors.Hand; b.MouseEnter += (_, _) => Select(items.FindIndex(x => x.b == b)); b.MouseLeftButtonUp += (_, a) => { a.Handled = true; open(); };
        var t = new ScaleTransform(1, 1); b.RenderTransform = t; b.RenderTransformOrigin = new(.5, .5);   // se hunde al pulsarlo
        void Press(double k, double ms) { foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) t.BeginAnimation(p, new DoubleAnimation(k, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = k < 1 ? 0 : .8 } }); }
        b.MouseLeftButtonDown += (_, _) => Press(.9, 90); b.MouseLeftButtonUp += (_, _) => Press(1, 260); b.MouseLeave += (_, _) => { if (t.ScaleX < .99) Press(1, 200); }; return b;
    }
    void Select(int i)
    {
        if (sel < items.Count) items[sel].b.Background = Brushes.Transparent; foreach (var x in cells.Values) x.Background = Brushes.Transparent;
        if (items.Count == 0 || i < 0) return; sel = Math.Clamp(i, 0, items.Count - 1); if (!glassy) items[sel].b.Background = Ui.Brush("#2DFFFFFF");
    }
    /// <summary>Las piezas aparecen una detrás de otra, creciendo un poco.</summary>
    void Cascade(bool on)
    {
        for (int i = 0; i < items.Count; i++)
        {
            var b = items[i].b; var t = (ScaleTransform)b.RenderTransform;
            if (!on || i >= 48) { b.BeginAnimation(OpacityProperty, null); t.BeginAnimation(ScaleTransform.ScaleXProperty, null); t.BeginAnimation(ScaleTransform.ScaleYProperty, null); continue; }
            var wait = TimeSpan.FromMilliseconds(Math.Min(i * 16, 300)); b.BeginAnimation(OpacityProperty, Late(0, 1, wait, 170, null));
            foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) t.BeginAnimation(p, Late(.72, 1, wait, 360, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .55 }));
        }
        // Mientras espera su turno, la pieza ya parte de su estado inicial.
        static DoubleAnimationUsingKeyFrames Late(double a, double z, TimeSpan wait, double ms, IEasingFunction e)
        { var k = new DoubleAnimationUsingKeyFrames(); k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, TimeSpan.Zero)); k.KeyFrames.Add(new DiscreteDoubleKeyFrame(a, wait)); k.KeyFrames.Add(new EasingDoubleKeyFrame(z, wait + TimeSpan.FromMilliseconds(ms), e)); return k; }
    }

    // ---------- Piezas de cristal ----------
    /// <summary>Gota que se desliza: el lado que va delante corre más que el de detrás, así que se estira al moverse y luego se recoge.</summary>
    class Blob
    {
        public double L, T, R, B, Show; public bool Jump = true;
        public void To(Rect? goal, double dt)
        {
            double fade = 1 - Math.Exp(-dt * 16); if (goal is not { } g) { Show += (0 - Show) * fade; if (Show < .01) Jump = true; return; }
            Show += (1 - Show) * fade; if (Jump) { (L, T, R, B) = (g.Left, g.Top, g.Right, g.Bottom); Jump = false; return; }
            double Go(double v, double to, bool lead) => Math.Abs(to - v) < .2 ? to : v + (to - v) * (1 - Math.Exp(-dt * (lead ? 26 : 13)));
            bool right = g.Left + g.Right > L + R, down = g.Top + g.Bottom > T + B; (L, R) = (Go(L, g.Left, !right), Go(R, g.Right, right)); (T, B) = (Go(T, g.Top, !down), Go(B, g.Bottom, down));
        }
    }
    double was;
    Lens[] Lenses()
    {
        double now = clock.Elapsed.TotalSeconds, dt = Math.Min(now - was, .05); was = now; var l = new List<Lens>();
        if (!scroll.IsLoaded || !scroll.IsDescendantOf(this)) return [];
        double top = scroll.TransformToAncestor(this).Transform(new()).Y, h = ActualHeight;
        void Add(Rect r, double rad, double show, double white, bool inside) { if (show > .01 && r.Width > 2 && r.Bottom > (inside ? top : 0) && r.Top < h) l.Add(new((float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2), (float)r.Width / 2, (float)r.Height / 2, (float)rad, (float)show, (float)white, inside ? (float)top : -100)); }
        Rect At(FrameworkElement e, Visual to) => e.TransformToAncestor(to).TransformBounds(new Rect(e.RenderSize));
        // La selección va primero: queda por debajo de las carpetas.
        var on = sel < items.Count && items[sel].b is { ActualWidth: > 0 } s && s.IsDescendantOf(body) ? s : null;
        pick.To(on == null ? null : new Rect(on.TransformToAncestor(body).Transform(new()) is var o && on.RenderTransform is ScaleTransform z ? new Point(o.X - on.ActualWidth * (1 - z.ScaleX) / 2, o.Y - on.ActualHeight * (1 - z.ScaleY) / 2) : o, on.RenderSize), dt);
        if (pick.Show > .01 && pick.R > pick.L) Add(body.TransformToAncestor(this).TransformBounds(new Rect(new Point(pick.L, pick.T), new Point(pick.R, pick.B))), 18, pick.Show * body.Opacity * .8, 0, true);
        foreach (var (el, rad, inside) in pieces)
            if (el.ActualWidth > 0 && el.IsDescendantOf(this)) { double op = 1; if (inside) for (DependencyObject d = el; d != null && d != scroll; d = VisualTreeHelper.GetParent(d)) op *= ((d as UIElement)?.Opacity) ?? 1; var r = At(el, this); Add(r, rad * r.Width / el.ActualWidth, op, 0, inside); }
        chip.To(chipOn is { ActualWidth: > 0 } c && c.IsDescendantOf(this) ? At(c, this) : null, dt);
        if (chip.R > chip.L) Add(new Rect(new Point(chip.L, chip.T), new Point(chip.R, chip.B)), 16, chip.Show, .84, false);
        return [.. l.Take(40)];
    }

    // ---------- Clic derecho ----------
    void Menu(Pin p, Border b)
    {
        var m = new ContextMenu(); string k = p.Aumid; void Did() { D.Save(); Draw(); }
        m.Items.Add(Ui.Item("Abrir", () => Open(p))); m.Items.Add(new Separator());
        bool fav = D.Favorites.Contains(k); m.Items.Add(Ui.Item(fav ? "Quitar de favoritas" : "Añadir a favoritas", () => { if (fav) D.Favorites.Remove(k); else D.Favorites.Add(k); Did(); }));
        var apps = Manager.C.Panels.SelectMany(x => x.Zones).SelectMany(z => z).FirstOrDefault(w => w.Type == "apps");
        if (apps != null && apps.Pins.All(x => x.Target != p.Target)) m.Items.Add(Ui.Item("Anclar al dock", () => { apps.Pins.Add(Config.Clone(p)); Manager.ConfigEdited(); }));
        var to = new MenuItem { Header = new TextBlock { Text = "Mover a la carpeta" } }; var now = FolderOf(p);
        foreach (var f in Folders.All.Select(f => f.name).Union(FolderList())) { var i = Ui.Item(f, () => { D.Folders[k] = f; Did(); }); i.IsChecked = f == now; to.Items.Add(i); }
        to.Items.Add(new Separator()); to.Items.Add(Ui.Item("Carpeta nueva…", () => { if (Ask() is { } n) { D.Folders[k] = n; Did(); } })); if (D.Folders.ContainsKey(k)) to.Items.Add(Ui.Item("Donde estaba al principio", () => { D.Folders.Remove(k); Did(); })); m.Items.Add(to);
        bool hid = D.Hidden.Contains(k); m.Items.Add(Ui.Item(hid ? "Volver a mostrar" : "Ocultar del lanzador", () => { if (hid) D.Hidden.Remove(k); else D.Hidden.Add(k); if (D.Hidden.Count == 0 && view == HiddenApps) view = Home; Did(); }));
        // El menú toma el foco; sin esta pausa el lanzador se cerraría al abrirlo.
        paused = true; m.Closed += (_, _) => Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => { if (closing || asking) return; paused = testing; Activate(); box.Focus(); }); Ui.Open(m, b);
    }
    bool asking;
    string Ask()
    {
        asking = paused = true; string r = null;
        var w = new Window { Title = "Carpeta nueva", Owner = this, Width = 360, SizeToContent = SizeToContent.Height, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.CenterOwner, ThemeMode = ThemeMode.Dark, ShowInTaskbar = false, Topmost = true };
        var t = new TextBox { MaxLength = 40, Margin = new(0, 6, 0, 16) }; System.Windows.Automation.AutomationProperties.SetName(t, "Nombre de la carpeta");
        var ok = new Button { Content = "Crear", IsDefault = true }; ok.Click += (_, _) => { if (t.Text.Trim() is not ("" or Every or HiddenApps)) { r = t.Text.Trim(); w.Close(); } }; var no = new Button { Content = "Cancelar", IsCancel = true, Margin = new(8, 0, 0, 0) };
        var bs = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; bs.Children.Add(ok); bs.Children.Add(no); var s = new StackPanel { Margin = new(20) }; s.Children.Add(new TextBlock { Text = "Nombre de la carpeta" }); s.Children.Add(t); s.Children.Add(bs); w.Content = s; w.Loaded += (_, _) => t.Focus();
        w.ShowDialog(); asking = false; paused = testing; Activate(); box.Focus(); return r;
    }

    // ---------- Teclado ----------
    void Key(object o, KeyEventArgs e)
    {
        var K = e.Key; int d = 0;
        // Arriba y abajo van a lo que quede más cerca en la fila de al lado, aunque sea de otra sección.
        int Row(int dir)
        {
            if (sel >= items.Count) return 0; Point At(int i) => items[i].b.TransformToAncestor(body).Transform(new(items[i].b.ActualWidth / 2, items[i].b.ActualHeight / 2)); var a = At(sel);
            var c = Enumerable.Range(0, items.Count).Select(i => (i, p: At(i))).Where(x => (x.p.Y - a.Y) * dir > 20).ToList(); if (c.Count == 0) return 0;
            double y = dir > 0 ? c.Min(x => x.p.Y) : c.Max(x => x.p.Y); return c.Where(x => Math.Abs(x.p.Y - y) < 20).MinBy(x => Math.Abs(x.p.X - a.X)).i - sel;
        }
        switch (K)
        {
            case System.Windows.Input.Key.Escape: if (box.Text != "") box.Text = ""; else Back(); break;
            case System.Windows.Input.Key.Back when box.Text == "" && view != Home: Back(); break;
            case System.Windows.Input.Key.Tab: var f = Filters(); int n = f.FindIndex(x => x.v == view) + (Keyboard.Modifiers == ModifierKeys.Shift ? -1 : 1); Go(f[(n + f.Count) % f.Count].v); break;
            case System.Windows.Input.Key.Enter: if (sel < items.Count) items[sel].open(); break;
            case System.Windows.Input.Key.Down: d = Row(1); break;
            case System.Windows.Input.Key.Up: d = Row(-1); break;
            case System.Windows.Input.Key.Right when box.CaretIndex == box.Text.Length: d = 1; break;
            case System.Windows.Input.Key.Left when box.Text == "": d = -1; break;
            default: return;
        }
        e.Handled = true; if (d != 0 && items.Count > 0) { Select(sel + d); items[sel].b.BringIntoView(); }
    }
    void Open(Pin p)
    {
        // El icono elegido se acerca mientras lo demás se va.
        if (cells.TryGetValue(p, out var b) && b.RenderTransform is ScaleTransform t) { Panel.SetZIndex(b, 9); foreach (var q in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) t.BeginAnimation(q, new DoubleAnimation(1.55, TimeSpan.FromMilliseconds(230)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }); }
        D.Uses[p.Aumid] = D.Uses.GetValueOrDefault(p.Aumid) + 1; D.Save(); Leave(true); Catalog.Launch(p.Target, p.Args);
    }
    void Leave(bool force = false)
    {
        if (closing || paused && !force) return; closing = true; if (cur == this) cur = null; closedAt = DateTime.Now; Catalog.Refresh();
        foreach (var q in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) ((ScaleTransform)root.RenderTransform).BeginAnimation(q, new DoubleAnimation(full ? 1.07 : .93, TimeSpan.FromMilliseconds(200)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        var a = Ui.To(0, 200); a.Completed += (_, _) => Close(); BeginAnimation(OpacityProperty, a);
    }
}
