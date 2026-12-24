using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Los iconos de la bandeja dentro de un panel; los secundarios quedan tras una flecha.</summary>
public class TrayView : StackPanel
{
    readonly PanelConfig P; readonly WidgetConfig w; readonly bool preview;
    readonly Dictionary<TrayItem, Border> cells = []; readonly Border arrow; readonly Popup pop; readonly WrapPanel more = new() { MaxWidth = 240 };
    readonly DispatcherTimer watch = new() { Interval = TimeSpan.FromMilliseconds(150) }; DateTime closed;

    public TrayView(PanelConfig p, WidgetConfig w, bool preview)
    {
        P = p; this.w = w; this.preview = preview; Orientation = p.IsVertical ? Orientation.Vertical : Orientation.Horizontal; Background = Brushes.Transparent;
        VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Center;
        arrow = Cell(new TextBlock { Text = p.Edge == Edge.Superior ? "\uE70D" : "\uE70E", FontFamily = Ui.Glyphs, FontSize = w.IconSize * .7, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        arrow.ToolTip = "Más iconos";
        pop = new Popup { AllowsTransparency = true, StaysOpen = true, PopupAnimation = PopupAnimation.Fade, PlacementTarget = arrow, VerticalOffset = p.Edge == Edge.Superior ? 8 : -8,
            Placement = p.Edge switch { Edge.Superior => PlacementMode.Bottom, Edge.Izquierda => PlacementMode.Right, Edge.Derecha => PlacementMode.Left, _ => PlacementMode.Top } };
        var back = Ui.Col(p.Background); back.A = Math.Max(back.A, (byte)240);
        pop.Child = new Border { Child = more, Padding = new(8), CornerRadius = new(12), Background = new SolidColorBrush(back), BorderBrush = Ui.Brush("#40FFFFFF"), BorderThickness = new(1) };
        TextElement.SetForeground(pop.Child, Ui.Brush(p.Foreground, Colors.White));
        if (!preview) arrow.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (pop.IsOpen) Close(); else if ((DateTime.Now - closed).TotalMilliseconds > 250) Open(); };
        // El panel no toma el foco, así que se vigila la ventana activa para cerrar al pulsar fuera.
        watch.Tick += (_, _) => { if (PresentationSource.FromVisual(pop.Child) is not HwndSource s || Native.GetForegroundWindow() != s.Handle) Close(); };
        Loaded += (_, _) => { Tray.Changed += Refresh; Refresh(); }; Unloaded += (_, _) => { Tray.Changed -= Refresh; Close(); };
        Refresh();
    }
    public FrameworkElement Hidden => (FrameworkElement)pop.Child;
    void Open() { pop.IsOpen = true; if (PresentationSource.FromVisual(pop.Child) is HwndSource s) Native.SetForegroundWindow(s.Handle); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Rects); watch.Start(); }
    void Close() { watch.Stop(); if (pop.IsOpen) { pop.IsOpen = false; closed = DateTime.Now; } }

    Border Cell(UIElement child)
    {
        var b = new Border { Child = child, Width = w.IconSize + w.Gap, Height = w.IconSize + 8, CornerRadius = new(5), Background = Brushes.Transparent };
        b.MouseEnter += (_, _) => b.Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255)); b.MouseLeave += (_, _) => b.Background = Brushes.Transparent; return b;
    }
    Border Make(TrayItem i)
    {
        var img = new Image { Width = w.IconSize, Height = w.IconSize }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
        var b = Cell(img); if (preview) return b;
        bool popup = false; var hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        // Las apps modernas que no piden rótulo normal muestran su propia ventanita al detenerse encima.
        hover.Tick += (_, _) => { hover.Stop(); if (i.Version >= 4 && !i.ShowTip) { popup = true; Tray.Send(i, 0x406); } };
        b.MouseEnter += (_, _) => { Rects(); hover.Start(); }; b.MouseMove += (_, _) => Tray.Send(i, 0x200);
        b.MouseLeave += (_, _) => { hover.Stop(); if (popup) { popup = false; Tray.Send(i, 0x407); } };
        b.MouseDown += (_, e) =>
        {
            e.Handled = true; bool dbl = e.ClickCount == 2;
            Tray.Send(i, e.ChangedButton switch { MouseButton.Left => dbl ? 0x203u : 0x201u, MouseButton.Right => dbl ? 0x206u : 0x204u, _ => dbl ? 0x209u : 0x207u });
        };
        b.MouseUp += (_, e) => { e.Handled = true; Tray.Send(i, e.ChangedButton switch { MouseButton.Left => 0x202u, MouseButton.Right => 0x205u, _ => 0x208u }); };
        return b;
    }
    public static bool Shown(WidgetConfig w, TrayItem i) => w.TrayAll || (w.TrayShown?.Contains(i.ExeName) ?? Tray.ShownInWindows(i.ExeName));

    void Refresh()
    {
        var all = Tray.Items();
        if (preview && !Tray.Running) { Sample(); return; }
        foreach (var k in cells.Keys.Except(all).ToList()) cells.Remove(k);
        foreach (var i in all)
        {
            if (!cells.TryGetValue(i, out var b)) cells[i] = b = Make(i);
            var img = (Image)b.Child; if (img.Source != i.Icon) img.Source = i.Icon;
            object tip = w.Tooltips && i.Tip != "" ? i.Tip : null; if (!Equals(b.ToolTip, tip)) b.ToolTip = tip;
        }
        var main = all.Where(i => Shown(w, i)).Select(i => (UIElement)cells[i]).ToList(); var rest = all.Where(i => !Shown(w, i)).Select(i => (UIElement)cells[i]).ToList();
        if (rest.Count > 0) main.Insert(0, arrow);
        if (!more.Children.Cast<UIElement>().SequenceEqual(rest) || !Children.Cast<UIElement>().SequenceEqual(main))
        {
            more.Children.Clear(); Children.Clear(); foreach (var e in main) Children.Add(e); foreach (var e in rest) more.Children.Add(e);
        }
        if (rest.Count == 0) Close();
    }
    /// <summary>Sin activar no se conocen los iconos reales: se enseñan unos de muestra para poder diseñar.</summary>
    void Sample()
    {
        if (Children.Count > 0) return; Children.Add(arrow);
        foreach (var g in new[] { "\uE8BD", "\uE7FC", "\uE753" }) Children.Add(Cell(new TextBlock { Text = g, FontFamily = Ui.Glyphs, FontSize = w.IconSize * .9, Opacity = .75, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }));
    }
    void Rects()
    {
        foreach (var (i, b) in cells)
        {
            if (PresentationSource.FromVisual(b) == null || b.ActualWidth == 0) continue; var p = b.PointToScreen(new Point(0, 0)); var q = b.PointToScreen(new Point(b.ActualWidth, b.ActualHeight));
            i.Rect = new RECT { L = (int)p.X, T = (int)p.Y, R = (int)q.X, B = (int)q.Y };
        }
    }
}
