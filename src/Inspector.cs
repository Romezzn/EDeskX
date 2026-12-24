using System.Reflection;
using System.Windows.Data;
using Microsoft.Win32;
namespace EDeskX;

/// <summary>Genera los controles de edición a partir de los atributos [P] del modelo.</summary>
public class Inspector(Action changed, Action rebuild) : StackPanel
{
    static readonly HashSet<string> closed = ["Texto", "Estilo"];
    static List<string> fonts;
    public void Show(object o)
    {
        Children.Clear(); if (o == null) return;
        var props = o.GetType().GetProperties().Select(p => (p, a: p.GetCustomAttribute<PAttribute>())).Where(x => x.a != null && Applies(o, x.a));
        foreach (var g in props.GroupBy(x => x.a.Group))
        {
            var st = new StackPanel { Margin = new(0, 4, 0, 6) };
            var boxes = g.Where(x => x.a.Kind == Kind.Box).ToList();
            if (boxes.Count > 0) st.Children.Add(new BoxEditor(o is WidgetConfig bw ? Widgets.Def(bw.Type).Name : ((PanelConfig)o).Name, [.. boxes.Select(x => (x.a.Label, x.p.Name == "Outer" ? BoxEditor.MarginColor : BoxEditor.PaddingColor, x.a.Min, x.a.Max, (Func<Sides>)(() => (Sides)x.p.GetValue(o)), (Action<Sides>)(v => { x.p.SetValue(o, v); changed(); })))]) { Margin = new(0, 4, 0, 8) });
            foreach (var (p, a) in g.Except(boxes)) st.Children.Add(Row(o, p, a));
            if (g.Any(x => x.p.Name == nameof(Config.HideFx)) && WindowFx.Notice != "")
            {
                st.Children.Add(new TextBlock { Text = "⚠ " + WindowFx.Notice, TextWrapping = TextWrapping.Wrap, FontSize = 12, Foreground = Ui.Brush("#FFFFC857"), Margin = new(0, 8, 0, 6) });
                var again = new Button { Content = "Volver a comprobarlo" }; again.Click += async (_, _) => { again.IsEnabled = false; again.Content = "Comprobando…"; WindowFx.Recheck(); await Task.Delay(2500); rebuild(); }; st.Children.Add(again);
            }
            if (o is WidgetConfig { Badge: not BadgeStyle.Ninguno, BadgeCount: true } && g.Any(x => x.p.Name == nameof(WidgetConfig.BadgeCount))) st.Children.Insert(2, Permission());
            var ex = new Expander { Header = g.Key, IsExpanded = !closed.Contains(g.Key), Content = st, Margin = new(0, 0, 0, 6), HorizontalAlignment = HorizontalAlignment.Stretch };
            ex.Expanded += (_, _) => closed.Remove(g.Key); ex.Collapsed += (_, _) => closed.Add(g.Key);
            Children.Add(ex);
        }
    }
    /// <summary>Estado del permiso para contar notificaciones, con el botón para darlo si falta.</summary>
    static StackPanel Permission()
    {
        var st = new StackPanel { Margin = new(0, 2, 0, 8) }; var t = new TextBlock { Text = "Comprobando el permiso…", FontSize = 12, Opacity = .75, TextWrapping = TextWrapping.Wrap }; st.Children.Add(t);
        st.Loaded += async (_, _) =>
        {
            Access a; try { a = await Task.Run(Toasts.Status); } catch (Exception e) { t.Text = "Este Windows no deja leer las notificaciones (" + e.Message + ")."; return; }
            if (st.Children.Count > 1) return; if (a == Access.Allowed) { t.Text = "Permiso concedido: el número cuenta las notificaciones que llegan con EDeskX abierto y aún no has visto."; return; }
            t.Text = "⚠ Falta tu permiso: de momento solo salen el punto de atención y el número del título."; t.Opacity = 1; t.Foreground = Ui.Brush("#FFFFC857");
            var b = new Button { Content = "Dar permiso…", Margin = new(0, 6, 0, 0) }; b.Click += (_, _) => PermissionWindow.Ask(); st.Children.Add(b);
        };
        return st;
    }
    /// <summary>Widgets con relleno propio. Los iconos de dock usan "Margen interior del icono".</summary>
    public static bool Pads(WidgetConfig w) => !w.DockStyle && w.Type is not ("apps" or "tray" or "spacer" or "separator");
    static bool Applies(object o, PAttribute a) => o switch
    {
        WidgetConfig w when a.Kind == Kind.Box && a.Types != null => Pads(w),
        WidgetConfig w => a.Types?.Split(',').Contains(w.Type) ?? true,
        PanelConfig p => a.Edges == null || (a.Edges == "flotante") == (p.Edge == Edge.Flotante),
        _ => true,
    };
    FrameworkElement Row(object o, PropertyInfo p, PAttribute a)
    {
        void Set(object v)
        {
            // Al cambiar de borde o de orientación, los márgenes giran con el panel.
            if (o is PanelConfig pc && v is Edge e) pc.MoveTo(e); else if (o is PanelConfig pv && p.Name == nameof(PanelConfig.Vertical)) pv.MoveTo(pv.Edge, (bool)v); else p.SetValue(o, v);
            changed(); if (o is PanelConfig && p.Name == nameof(PanelConfig.Vertical)) rebuild();
        }
        var val = p.GetValue(o); FrameworkElement ed;
        if (val is bool b)
        {
            var c = new CheckBox { Content = new TextBlock { Text = a.Label, TextWrapping = TextWrapping.Wrap }, IsChecked = b, Margin = new(0, 3, 0, 3) };
            c.Click += (_, _) => Set(c.IsChecked == true); return c;
        }
        if (a.Kind == Kind.Color) ed = new ColorField((string)val, a.Label, p.Name is "Color" or "LiquidTop" or "LiquidDeep", v => Set(v));
        else if (a.Kind == Kind.Pins) ed = Pins((List<Pin>)val);
        else if (a.Kind == Kind.Muted)
        {
            var w = (WidgetConfig)o; var st2 = new StackPanel(); var none = new List<Win>(); var free = Tracker.Windows.Where(x => !w.Pins.Any(q => Tracker.Matches(q, x))).GroupBy(x => x.Key).Select(g => (Badges.Key(null, [g.First()]), Catalog.AppName(g.First())));
            var all = w.Pins.Select(q => (Badges.Key(q, none), q.Name)).Concat(w.ShowRunning ? free : []).DistinctBy(x => x.Item1).ToList(); all.AddRange(w.Muted.Where(m => all.All(x => x.Item1 != m)).Select(m => (m, Path.GetFileNameWithoutExtension(m))));
            foreach (var (k, n) in all) { var c = new CheckBox { Content = new TextBlock { Text = n, TextTrimming = TextTrimming.CharacterEllipsis }, IsChecked = !w.Muted.Contains(k) }; Named(c, n); c.Click += (_, _) => { var l = w.Muted.Where(m => m != k).ToList(); if (c.IsChecked != true) l.Add(k); Set(l); }; st2.Children.Add(c); }
            ed = st2;
        }
        else if (a.Kind == Kind.Tray)
        {
            var w = (WidgetConfig)o; var st2 = new StackPanel(); var all = Tray.Items().Where(i => i.ExeName != "").GroupBy(i => i.ExeName).Select(g => g.First()).ToList();
            if (all.Count == 0) st2.Children.Add(new TextBlock { Text = "Activa tu escritorio para elegir aquí qué iconos se ven siempre. Hasta entonces, los mismos que en Windows.", FontSize = 12, Opacity = .7, TextWrapping = TextWrapping.Wrap });
            foreach (var i in all)
            {
                var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(new Image { Source = i.Icon, Width = 16, Height = 16, Margin = new(0, 0, 8, 0) }); s.Children.Add(new TextBlock { Text = Path.GetFileNameWithoutExtension(i.Exe) });
                var c = new CheckBox { Content = s, IsChecked = w.TrayShown?.Contains(i.ExeName) ?? Tray.ShownInWindows(i.ExeName) }; Named(c, Path.GetFileNameWithoutExtension(i.Exe));
                c.Click += (_, _) => { var l = new List<string>(w.TrayShown ?? [.. all.Select(x => x.ExeName).Where(Tray.ShownInWindows)]); l.Remove(i.ExeName); if (c.IsChecked == true) l.Add(i.ExeName); Set(l); }; st2.Children.Add(c);
            }
            ed = st2;
        }
        else if (val is double d)
        {
            var dp = new DockPanel(); var t = new TextBox { Width = 58, Margin = new(8, 0, 0, 0), Text = d.ToString("0.##") }; DockPanel.SetDock(t, Dock.Right);
            var s = new Slider { Minimum = a.Min, Maximum = a.Max, Value = d, VerticalAlignment = VerticalAlignment.Center, SmallChange = a.Max <= 10 ? .1 : 1, LargeChange = a.Max <= 10 ? .5 : 5 };
            bool busy = false;
            s.ValueChanged += (_, _) => { if (busy) return; var v = Math.Round(s.Value, a.Max <= 10 ? 2 : 0); busy = true; t.Text = v.ToString("0.##"); busy = false; Set(v); };
            void Typed() { if (double.TryParse(t.Text, out var v)) { v = Math.Clamp(v, a.Min, a.Max); busy = true; s.Value = v; t.Text = v.ToString("0.##"); busy = false; if (v != (double)p.GetValue(o)) Set(v); } else t.Text = s.Value.ToString("0.##"); }
            t.LostFocus += (_, _) => Typed(); t.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Typed(); };
            Named(s, a.Label); Named(t, a.Label + ", valor");
            dp.Children.Add(t); dp.Children.Add(s); ed = dp;
        }
        else if (val is Enum en) ed = Combo(Enum.GetValues(en.GetType()).Cast<object>().Select(x => (x, Nice(x.ToString()))), en, v => { Set(v); rebuild(); });
        else if (a.Kind == Kind.Monitor)
        {
            int i = 1; var l = new List<(object, string)> { ("Principal", "Principal"), ("Todas", "Todas") };
            foreach (var m in Native.Monitors()) l.Add((m.Name, $"Pantalla {i++} ({m.Bounds.W}×{m.Bounds.H})"));
            if (l.All(x => !x.Item1.Equals(val))) l.Add((val, "Desconectada"));
            ed = Combo(l, val, Set);
        }
        else if (a.Kind == Kind.Action) ed = Combo(Widgets.Actions.Select(x => ((object)x.id, x.name)), val, Set);
        else if (a.Kind == Kind.Font)
        {
            fonts ??= [.. Fonts.SystemFontFamilies.Select(f => f.Source).Order()];
            var c = new ComboBox { IsEditable = true, ItemsSource = fonts, Text = (string)val, HorizontalAlignment = HorizontalAlignment.Stretch };
            c.SelectionChanged += (_, _) => { if (c.SelectedItem is string s) Set(s); }; c.LostKeyboardFocus += (_, _) => { if (c.Text != (string)p.GetValue(o)) Set(c.Text); }; ed = c;
        }
        else
        {
            var t = new TextBox { Text = (string)val }; t.TextChanged += (_, _) => Set(t.Text); ed = t;
            if (a.Kind == Kind.File)
            {
                var dp = new DockPanel(); var f = new Button { Content = "Elegir…", Margin = new(6, 0, 0, 0) }; DockPanel.SetDock(f, Dock.Right);
                f.Click += (_, _) => { if (Pick(p.Name == "Image") is string s) t.Text = s; }; dp.Children.Add(f); dp.Children.Add(t); ed = dp; Named(t, a.Label);
            }
        }
        Named(ed, a.Label);
        var st = new StackPanel { Margin = new(0, 4, 0, 6) };
        st.Children.Add(new TextBlock { Text = a.Label, Opacity = .75, FontSize = 12, Margin = new(0, 0, 0, 3), TextWrapping = TextWrapping.Wrap }); st.Children.Add(ed);
        if (o is WidgetConfig { Type: "clock" } && p.Name == "Text") st.Children.Add(new TextBlock { Text = "HH:mm hora · ss segundos · ddd día · d MMM fecha · \\n salto de línea", FontSize = 11, Opacity = .6, TextWrapping = TextWrapping.Wrap, Margin = new(0, 3, 0, 0) });
        return st;
    }
    static void Named(DependencyObject d, string n) => System.Windows.Automation.AutomationProperties.SetName(d, n);
    static string Nice(string s) => string.Concat(s.Select((c, i) => i > 0 && char.IsUpper(c) ? " " + char.ToLower(c) : c.ToString())).Replace("Linea", "Línea").Replace("Numero", "Número");
    static ComboBox Combo(IEnumerable<(object v, string n)> items, object cur, Action<object> set)
    {
        var c = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (v, n) in items) c.Items.Add(new ComboBoxItem { Content = n, Tag = v, IsSelected = v.Equals(cur) });
        c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) set(i.Tag); }; return c;
    }
    static string Pick(bool image)
    {
        var d = new OpenFileDialog { DereferenceLinks = false, Filter = image ? "Imágenes|*.png;*.ico;*.jpg;*.jpeg;*.bmp;*.gif|Todo|*.*" : "Todo|*.*" };
        return d.ShowDialog() == true ? d.FileName : null;
    }
    static Button Small(string glyph, string tip, Action a, bool on = true)
    {
        var b = new Button { Content = new TextBlock { Text = glyph, FontFamily = Ui.Glyphs, FontSize = 11 }, ToolTip = tip, Padding = new(6), Margin = new(2, 0, 0, 0), IsEnabled = on, Background = Brushes.Transparent, BorderThickness = new(0) };
        Named(b, tip); b.Click += (_, _) => a(); return b;
    }
    FrameworkElement Pins(List<Pin> pins)
    {
        var root = new StackPanel(); void Redo() { changed(); Fill(); }
        void Fill()
        {
            root.Children.Clear();
            for (int n = 0; n < pins.Count; n++)
            {
                int i = n; var p = pins[i]; var d = new DockPanel { Margin = new(0, 1, 0, 1) }; var bs = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(bs, Dock.Right);
                bs.Children.Add(Small("\uE70E", "Mover antes", () => { pins.RemoveAt(i); pins.Insert(i - 1, p); Redo(); }, i > 0));
                bs.Children.Add(Small("\uE70D", "Mover después", () => { pins.RemoveAt(i); pins.Insert(i + 1, p); Redo(); }, i < pins.Count - 1));
                bs.Children.Add(Small("\uE8B9", p.Icon == "" ? "Cambiar icono" : "Volver al icono original", () => { if (p.Icon != "") p.Icon = ""; else if (Pick(true) is string s) p.Icon = s; else return; Redo(); }));
                bs.Children.Add(Small("\uE74D", "Quitar", () => { pins.RemoveAt(i); Redo(); }));
                var img = new Image { Width = 20, Height = 20, Margin = new(0, 0, 8, 0) }; Icons.Load(img, p.Icon != "" ? p.Icon : p.Target);
                d.Children.Add(bs); d.Children.Add(img); d.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = p.Target }); root.Children.Add(d);
            }
            var add = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 6, 0, 0) };
            var x = new Button { Content = "Añadir app…" }; x.Click += async (_, _) => { if (await AppPicker.Ask(Window.GetWindow(this)) is Pin p) { pins.Add(Config.Clone(p)); Redo(); } };
            var y = new Button { Content = "Añadir archivo…", Margin = new(6, 0, 0, 0) }; y.Click += (_, _) => { if (Pick(false) is string s) { pins.Add(Catalog.FromFile(s)); Redo(); } };
            add.Children.Add(x); add.Children.Add(y); root.Children.Add(add);
        }
        Fill(); return root;
    }
}

public static class AppPicker
{
    public static async Task<Pin> Ask(Window owner)
    {
        var all = await Catalog.Load();
        var w = new Window { Title = "Elegir aplicación", Owner = owner, Width = 420, Height = 560, WindowStartupLocation = WindowStartupLocation.CenterOwner, ThemeMode = ThemeMode.Dark, ShowInTaskbar = false };
        var box = new TextBox { Margin = new(12) }; var list = new ListBox { Margin = new(12, 0, 12, 12) }; var d = new DockPanel(); DockPanel.SetDock(box, Dock.Top); d.Children.Add(box); d.Children.Add(list); w.Content = d; Pin r = null;
        void Fill()
        {
            list.Items.Clear();
            foreach (var p in all.Where(p => p.Name.Contains(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)))
            {
                var img = new Image { Width = 24, Height = 24, Margin = new(0, 0, 10, 0) }; img.Loaded += (_, _) => Icons.Load(img, p.Target);
                var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(img); s.Children.Add(new TextBlock { Text = p.Name, VerticalAlignment = VerticalAlignment.Center }); list.Items.Add(new ListBoxItem { Content = s, Tag = p });
            }
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }
        void Ok() { if (list.SelectedItem is ListBoxItem i) { r = (Pin)i.Tag; w.Close(); } }
        box.TextChanged += (_, _) => Fill(); list.MouseDoubleClick += (_, _) => Ok(); w.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Ok(); } else if (e.Key == System.Windows.Input.Key.Escape) w.Close(); };
        w.Loaded += (_, _) => box.Focus(); Fill(); w.ShowDialog(); return r;
    }
}
