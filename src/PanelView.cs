using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>Icono del dock. Al magnificar cambia su longitud (empuja a los vecinos) y se escala desde el lado del borde.</summary>
public class Tile : Grid
{
    public string Key; public double Len; public double Cur = 1, H; public double Center;
    public Panel Host; public int Zone;
    /// <summary>Forma parte del dock: no reacciona al ratón, aunque crezcan los de al lado.</summary>
    public bool Still;
    public readonly ScaleTransform Scale = new(1, 1);
    public readonly TranslateTransform Lift = new();
    readonly ScaleTransform fxScale = new(1, 1); readonly RotateTransform fxRot = new(); readonly TranslateTransform fxMove = new();
    public readonly Border Face; public readonly Border Glow; public readonly Border Mark;
    readonly bool vert; readonly Vector inward;

    public Tile(PanelConfig p, WidgetConfig w, double size, FrameworkElement icon)
    {
        vert = p.IsVertical; Len = size + w.Gap; inward = Inward(p.Edge);
        Background = Brushes.Transparent;
        if (vert) { Height = Len; Width = size; } else { Width = Len; Height = size; }
        HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        Face = new Border { Width = size, Height = size, Background = Ui.Brush(w.TileColor), CornerRadius = new(w.TileRadius), Padding = new(Math.Min(w.TilePadding, size / 2 - 2)), Child = icon,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Glow = new Border { Width = size, Height = size, CornerRadius = new(w.TileRadius), Background = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), Opacity = 0, IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var origin = new Point(0.5 - inward.X / 2, 0.5 - inward.Y / 2);
        var g = new TransformGroup(); (jelly.CenterX, jelly.CenterY) = (inward.X * size / 2, inward.Y * size / 2);   // se aplasta sobre su centro, no sobre el borde
        foreach (var t in new Transform[] { jelly, Scale, Lift }) g.Children.Add(t);
        var fx = new TransformGroup(); foreach (var t in new Transform[] { fxScale, fxRot, fxMove }) fx.Children.Add(t);
        Face.RenderTransformOrigin = Glow.RenderTransformOrigin = origin; Face.RenderTransform = Glow.RenderTransform = g;
        icon.RenderTransformOrigin = new(0.5, 0.5); icon.RenderTransform = fx;
        bool line = w.Indicator == IndicatorStyle.Linea;
        double a = line ? size * .4 : 4, b = line ? 3 : 4;
        Mark = new Border { Width = vert ? b : a, Height = vert ? a : b, CornerRadius = new(2), Background = Ui.Brush(w.IndicatorColor, Colors.White), Opacity = 0, IsHitTestVisible = false,
            HorizontalAlignment = p.Edge == Edge.Izquierda ? HorizontalAlignment.Left : p.Edge == Edge.Derecha ? HorizontalAlignment.Right : vert ? HorizontalAlignment.Left : HorizontalAlignment.Center,
            VerticalAlignment = vert ? VerticalAlignment.Center : p.Edge == Edge.Superior ? VerticalAlignment.Top : VerticalAlignment.Bottom,
            RenderTransform = new TranslateTransform(vert ? (p.Edge == Edge.Derecha ? 5 : -5) : 0, vert ? 0 : p.Edge == Edge.Superior ? -5 : 5),
            Visibility = w.Indicator == IndicatorStyle.Ninguno ? Visibility.Collapsed : Visibility.Visible };
        Children.Add(Face); Children.Add(Glow); Children.Add(Mark);
        if (w.Type != "apps" || w.Badge == BadgeStyle.Ninguno) return;
        // El aviso va en una capa del tamaño del icono, para que crezca y se mueva con él.
        this.w = w; this.size = size; bool right = w.BadgeCorner is Corner.ArribaDerecha or Corner.AbajoDerecha, top = w.BadgeCorner is Corner.ArribaDerecha or Corner.ArribaIzquierda;
        var c = Ui.Col(w.BadgeColor, Colors.Red); number = new TextBlock { FontWeight = FontWeights.Bold, Foreground = c.R * .3 + c.G * .59 + c.B * .11 > 165 ? Brushes.Black : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Badge = new Border { Background = new SolidColorBrush(c), BorderBrush = Ui.Brush("#66000000"), BorderThickness = new(1), Child = number, Visibility = Visibility.Collapsed, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom, RenderTransformOrigin = new(.5, .5), RenderTransform = pop };
        double o = -size * .06; Badge.Margin = new(right ? 0 : o, top ? o : 0, right ? o : 0, top ? 0 : o);
        Children.Add(new Grid { Width = size, Height = size, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, RenderTransformOrigin = origin, RenderTransform = g, Children = { Badge } });
    }
    public Border Badge; TextBlock number; WidgetConfig w; double size; readonly ScaleTransform pop = new(1, 1); int count; bool calling, first = true;
    public string BadgeLabel => Badge?.Visibility != Visibility.Visible ? "" : number.Text;
    /// <summary>Pone o quita el aviso. Devuelve true si acaba de llegar algo nuevo.</summary>
    public bool Notify(int n, bool call)
    {
        if (Badge == null || n == count && call == calling && !first) return false; bool news = !first && (n > count || call && !calling); (count, calling, first) = (n, call, false);
        if (n == 0 && !call) { Badge.Visibility = Visibility.Collapsed; return false; }
        bool dot = n == 0 || w.Badge == BadgeStyle.Punto; double d = Math.Max(6, size * w.BadgeSize / 100 * (dot ? .62 : 1));
        number.Text = dot ? "" : n > 99 ? "99+" : n.ToString(); number.FontSize = Math.Max(6, d * .62); Badge.Height = d; Badge.MinWidth = d; Badge.CornerRadius = new(d / 2); Badge.Padding = new(dot ? 0 : d * .2, 0, dot ? 0 : d * .2, 0); Badge.Visibility = Visibility.Visible;
        if (news) foreach (var p in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) pop.BeginAnimation(p, new DoubleAnimation(.2, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .7 } });
        return news;
    }
    public static Vector Inward(Edge e) => e switch { Edge.Superior => new(0, 1), Edge.Izquierda => new(1, 0), Edge.Derecha => new(-1, 0), _ => new(0, -1) };
    public void SetLen(double k) { if (vert) Height = Len * k; else Width = Len * k; }
    public void Offset(double d) { Lift.X = inward.X * d; Lift.Y = inward.Y * d; }
    public void Appear() { var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 } }; fxScale.BeginAnimation(ScaleTransform.ScaleXProperty, a); fxScale.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
    /// <summary>El icono se traga la ventana: engorda un instante y vuelve.</summary>
    public void Gulp()
    {
        foreach (var (p, v) in new[] { (ScaleTransform.ScaleXProperty, 1.22), (ScaleTransform.ScaleYProperty, .86) })
        { var k = new DoubleAnimationUsingKeyFrames(); k.KeyFrames.Add(new EasingDoubleKeyFrame(v, TimeSpan.FromMilliseconds(90), new QuadraticEase { EasingMode = EasingMode.EaseOut })); k.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(520), new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 2, Springiness = 5 })); fxScale.BeginAnimation(p, k); }
    }
    /// <summary>Gelatina: lo que se aplasta por un lado lo ensancha por el otro. No se mueve del sitio.</summary>
    readonly ScaleTransform jelly = new(1, 1);
    static readonly double[] flat = [.76, 1.13, .93, 1.035, 1], wide = [1.15, .92, 1.05, .98, 1];
    public (double X, double Y) Jelly => (jelly.ScaleX, jelly.ScaleY);
    public Vector Moved => new(fxMove.X + Lift.X, fxMove.Y + Lift.Y);
    public bool Held { get; private set; }
    void Wobble(int n)
    {
        foreach (var (p, v) in new[] { (vert ? ScaleTransform.ScaleXProperty : ScaleTransform.ScaleYProperty, flat), (vert ? ScaleTransform.ScaleYProperty : ScaleTransform.ScaleXProperty, wide) })
        {
            var k = new DoubleAnimationUsingKeyFrames();
            for (int i = 0; i < n; i++) k.KeyFrames.Add(new EasingDoubleKeyFrame(v[i], TimeSpan.FromMilliseconds(80 + 125 * i), new SineEase { EasingMode = i == 0 ? EasingMode.EaseOut : EasingMode.EaseInOut }));
            jelly.BeginAnimation(p, k);
        }
    }
    /// <summary>Se hunde mientras el botón del ratón está abajo.</summary>
    public void Hold() { Held = true; Wobble(1); }
    public void Release() { if (!Held) return; Held = false; Wobble(flat.Length); }
    public void Play(LaunchFx fx)
    {
        if (fx == LaunchFx.Gelatina) { Held = false; Wobble(flat.Length); return; }
        if (fx == LaunchFx.Rebote)
        {
            var k = new DoubleAnimationUsingKeyFrames(); double t = 0;
            foreach (var h in new[] { .55, .35, .15 })
            {
                k.KeyFrames.Add(new EasingDoubleKeyFrame(h * Len, TimeSpan.FromMilliseconds(t += 190), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(0, TimeSpan.FromMilliseconds(t += 190), new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            }
            if (inward.X != 0) { foreach (EasingDoubleKeyFrame f in k.KeyFrames) f.Value *= inward.X; fxMove.BeginAnimation(TranslateTransform.XProperty, k); }
            else { foreach (EasingDoubleKeyFrame f in k.KeyFrames) f.Value *= inward.Y; fxMove.BeginAnimation(TranslateTransform.YProperty, k); }
        }
        else if (fx == LaunchFx.Pulso)
        {
            var a = new DoubleAnimation(1, .75, TimeSpan.FromMilliseconds(130)) { AutoReverse = true, RepeatBehavior = new(2) };
            fxScale.BeginAnimation(ScaleTransform.ScaleXProperty, a); fxScale.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        else if (fx == LaunchFx.Giro) fxRot.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(650)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
    }
}

public class PanelView : Grid
{
    public readonly PanelConfig P;
    readonly bool preview, vert;
    public readonly Grid Bar = new();
    readonly TranslateTransform shift = new(), hide = new();
    readonly StackPanel[] zones = new StackPanel[3];
    readonly TranslateTransform[] zoneShift = [new(), new(), new()];
    readonly List<Action> updaters = [];
    readonly List<Tile> tiles = [];
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly Stopwatch sw = new();
    public IntPtr MonitorHandle;
    public Action Edit = () => Manager.OpenEditor();
    int lastCpu, lastRam; bool animating, dirty = true; double mouse;
    public PanelConfig Config => P;
    /// <summary>Dónde están el icono y el panel en la pantalla, y hacia qué lado mira.</summary>
    public Edge Facing(Tile t, out RECT icon, out RECT bar, out Monitor mon)
    {
        RECT S(FrameworkElement e) { var a = e.PointToScreen(new()); var b = e.PointToScreen(new(e.ActualWidth, e.ActualHeight)); return new RECT { L = (int)a.X, T = (int)a.Y, R = (int)b.X, B = (int)b.Y }; }
        icon = S(t.Face); bar = S(Bar); var i = icon; var all = Native.Monitors(); mon = all.FirstOrDefault(m => m.Handle == MonitorHandle) ?? all.FirstOrDefault(m => m.Bounds.Hits(i)) ?? all[0];
        return P.Edge != Edge.Flotante ? P.Edge : i.T > mon.Bounds.T + mon.Bounds.H / 2 ? Edge.Inferior : Edge.Superior;
    }
    public StackPanel[] ZonePanels => zones; public List<Tile> Tiles => tiles; public void Nudge() => StartAnim();

    /// <summary>Espacio extra hacia dentro de la pantalla para que los iconos puedan crecer y rebotar.</summary>
    public static double Overflow(PanelConfig p)
    {
        double icon = p.Zones.SelectMany(z => z).Where(w => w.Type == "apps" || w.DockStyle).Select(w => w.IconSize).DefaultIfEmpty(0).Max();
        return icon == 0 ? Math.Max(8, p.Shadow) : Math.Max(p.Shadow, icon * (p.HoverScale - 1) + icon * .7 + 12);
    }

    /// <summary>Cristal de verdad, o el desenfoque de siempre si la tarjeta gráfica no puede con él.</summary>
    public bool UsesGlass => P.Glass && !Glass.Failed;
    readonly List<(FrameworkElement el, string id, Func<double> level, Color top, Color deep)> vessels = [];
    /// <summary>Pantalla que imita el lienzo del editor; con ella el cristal se dibuja dentro del propio panel.</summary>
    public Monitor Stage;

    public PanelView(PanelConfig p, bool preview = false)
    {
        P = p; p.SettleAll(); this.preview = preview; vert = p.IsVertical;
        UseLayoutRounding = true;
        TextElement.SetFontFamily(this, Ui.Font(p.Font)); TextElement.SetFontSize(this, Math.Max(6, p.FontSize)); TextElement.SetForeground(this, Ui.Brush(p.Foreground, Colors.White));
        Build();
        tick.Tick += (_, _) => Update();
        Loaded += (_, _) => { Tracker.Changed += OnTracker; Badges.Changed += OnTracker; tick.Start(); OnTracker(); };
        Unloaded += (_, _) => { Tracker.Changed -= OnTracker; Badges.Changed -= OnTracker; tick.Stop(); StopAnim(); };
        MouseMove += (_, _) => StartAnim();
        if (preview && UsesGlass) Loaded += (_, _) => PreviewGlass();
    }
    /// <summary>Pasa al motor dónde está la pieza de cristal y sus líquidos en este instante.</summary>
    public void Feed(GlassSurface s, RECT win, double scale)
    {
        var liq = vessels.Where(v => v.el.IsVisible && v.el.ActualWidth > 0).Select(v =>
        {
            var r = v.el.TransformToAncestor(this).TransformBounds(new Rect(v.el.RenderSize));
            return new LiquidIn(v.id, (float)(r.X + r.Width / 2), (float)(r.Y + r.Height / 2), (float)r.Width / 2, (float)r.Height / 2, (float)Math.Min(r.Width, r.Height) / 2, (float)v.level(), r.Width > r.Height * 1.3, v.top, v.deep);
        }).ToArray();
        s.Set(win, scale, BarRect(), Math.Min(P.Radius, P.Thickness / 2), P, Opacity, liq);
    }
    void PreviewGlass()
    {
        if (Stage == null || Parent is not Visual) return;
        var img = new Image { Stretch = Stretch.Fill, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; Children.Insert(0, img);
        System.Windows.Media.Imaging.WriteableBitmap bmp = null; var s = Glass.Create(false, false);
        s.Ready = (px, w, h) =>
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                if (bmp == null || bmp.PixelWidth != w || bmp.PixelHeight != h) { img.Source = bmp = new(w, h, 96, 96, PixelFormats.Pbgra32, null); img.Width = w / Stage.Scale; img.Height = h / Stage.Scale; }
                bmp.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0); s.Busy = false;
            });
        };
        void Push(object o, EventArgs e)
        {
            s.Show(bmp == null || Window.GetWindow(this) is not EditorWindow { IsActive: false });   // con el editor detrás, la imagen se queda quieta y no gasta
            if (Parent is not Visual host || ActualWidth < 1) return; var at = TransformToAncestor(host).Transform(new Point()); double k = Stage.Scale; int x = Stage.Bounds.L + (int)Math.Round(at.X * k), y = Stage.Bounds.T + (int)Math.Round(at.Y * k);
            Feed(s, new RECT { L = x, T = y, R = x + (int)Math.Round(ActualWidth * k), B = y + (int)Math.Round(ActualHeight * k) }, k);
        }
        var t = new DispatcherTimer(TimeSpan.FromMilliseconds(40), DispatcherPriority.Render, Push, Dispatcher); Push(null, null);
        Unloaded += (_, _) => { t.Stop(); s.Dispose(); };
    }
    readonly List<Func<Win, Tile>> finders = [];
    public Tile FindTile(Win w) => finders.Select(f => f(w)).FirstOrDefault(t => t != null);
    void OnTracker() { foreach (var u in updaters.ToList()) u(); }
    void Update() { foreach (var u in updaters.ToList()) u(); }

    void Build()
    {
        var back = P.Gradient ? (Brush)new LinearGradientBrush(Ui.Col(P.Background), Ui.Col(P.Background2), P.GradientAngle) : Ui.Brush(P.Background);
        // Con cristal, el fondo lo dibuja el motor; queda un velo invisible para que el panel siga recibiendo el ratón.
        if (UsesGlass) back = Ui.Brush("#01000000"); else if (P.Glass && Ui.Col(P.Background).A < 90) back = Ui.Brush("#99101018");
        var bg = new Border { Background = back, CornerRadius = new(Math.Min(P.Radius, P.Thickness / 2)), BorderBrush = Ui.Brush(P.BorderColor), BorderThickness = new(P.BorderSize) };
        if (P.Shadow > 0 && !UsesGlass) bg.Effect = new DropShadowEffect { BlurRadius = P.Shadow, ShadowDepth = P.Shadow / 6, Opacity = .55, Direction = 270 };
        Bar.Children.Add(bg);
        var tg = new TransformGroup(); tg.Children.Add(shift); tg.Children.Add(hide); Bar.RenderTransform = tg;

        var e = P.Edge; var o = P.Outer;
        if (vert) Bar.Width = P.Thickness; else Bar.Height = P.Thickness;
        var along = P.Fit ? P.Align switch { AlignMode.Inicio => 0, AlignMode.Fin => 2, _ => 1 } : 3;
        if (e == Edge.Flotante) along = 1;
        var ha = new[] { HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right, HorizontalAlignment.Stretch };
        var va = new[] { VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom, VerticalAlignment.Stretch };
        if (vert) { Bar.VerticalAlignment = va[along]; Bar.HorizontalAlignment = e == Edge.Izquierda ? HorizontalAlignment.Left : e == Edge.Derecha ? HorizontalAlignment.Right : HorizontalAlignment.Center; }
        else { Bar.HorizontalAlignment = ha[along]; Bar.VerticalAlignment = e == Edge.Superior ? VerticalAlignment.Top : e == Edge.Inferior ? VerticalAlignment.Bottom : VerticalAlignment.Center; }
        Bar.Margin = e switch { Edge.Superior => new(o.Left, o.Top, o.Right, 0), Edge.Inferior => new(o.Left, 0, o.Right, o.Bottom), Edge.Izquierda => new(o.Left, o.Top, 0, o.Bottom), Edge.Derecha => new(0, o.Top, o.Right, o.Bottom), _ => new(Overflow(P)) };

        var content = P.Fit ? (Panel)new StackPanel { Orientation = vert ? Orientation.Vertical : Orientation.Horizontal } : new Grid();
        content.Margin = P.Inner;
        for (int i = 0; i < 3; i++)
        {
            var z = zones[i] = new StackPanel { Orientation = vert ? Orientation.Vertical : Orientation.Horizontal, Tag = i };
            if (!P.Fit) { if (vert) z.VerticalAlignment = va[i]; else z.HorizontalAlignment = ha[i]; z.RenderTransform = zoneShift[i]; }
            foreach (var w in P.Zones[i]) { var el = Create(w, i); el.Tag = w; var (q, x) = (el.Margin, w.Outer); el.Margin = new(q.Left + x.Left, q.Top + x.Top, q.Right + x.Right, q.Bottom + x.Bottom); z.Children.Add(el); }
            content.Children.Add(z);
        }
        if (preview && P.Zones.All(z => z.Count == 0)) { if (vert) Bar.MinHeight = 160; else Bar.MinWidth = 160; }
        Bar.Children.Add(content);
        Children.Add(Bar);

        if (!preview)
        {
            Bar.MouseRightButtonUp += (_, a) => { a.Handled = true; Menu(); };
            Bar.AllowDrop = true; Bar.Background = Brushes.Transparent;
            Bar.Drop += (_, a) =>
            {
                var w = P.Zones.SelectMany(z => z).FirstOrDefault(x => x.Type == "apps");
                a.Handled = true; a.Effects = DragDropEffects.Link; Mark(false); if (w == null || !Drops.Has(a.Data)) return;
                try { var add = Drops.Read(a.Data); if (add.Count == 0) return; Drops.Insert(w.Pins, add, Gap(a.GetPosition(this)).index); } catch (Exception e) { Log.Write("Soltar en el dock: " + e.Message); return; }
                // Fuera del arrastre: quien lo empezó sigue esperando la respuesta.
                Dispatcher.BeginInvoke(DispatcherPriority.Background, Manager.ConfigEdited);
            };
            // Siempre «enlazar»: con «mover», que es lo que Windows propone, el Explorador borraría el original.
            void Over(object _, DragEventArgs a)
            {
                bool ok = Drops.Has(a.Data) && P.Zones.Any(z => z.Any(x => x.Type == "apps")); a.Handled = true; a.Effects = !ok ? DragDropEffects.None : (a.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : a.AllowedEffects & DragDropEffects.Copy;
                Previews.Close(); Mark(a.Effects != DragDropEffects.None, a.GetPosition(this));
            }
            Bar.DragEnter += Over; Bar.DragOver += Over; Bar.DragLeave += (_, _) => Mark(false);
        }
    }
    // ---------- Soltar programas en el dock ----------
    Func<List<Tile>> pinned; Border mark; readonly TranslateTransform markAt = new();
    /// <summary>Entre qué dos iconos anclados cae ese punto.</summary>
    public (int index, double at) Gap(Point pt)
    {
        var l = pinned?.Invoke() ?? []; if (l.Count == 0) { var b = BarRect(); return (0, vert ? b.Y + b.Height / 2 : b.X + b.Width / 2); }
        var r = l.Select(t => t.TransformToAncestor(this).TransformBounds(new Rect(t.RenderSize))).Select(q => vert ? (a: q.Top, b: q.Bottom) : (a: q.Left, b: q.Right)).ToList();
        double p = vert ? pt.Y : pt.X; int i = r.FindIndex(q => p < (q.a + q.b) / 2); return i < 0 ? (r.Count, r[^1].b) : (i, r[i].a);
    }
    /// <summary>Raya que enseña dónde quedará lo que se está arrastrando.</summary>
    public void Mark(bool on, Point pt = default)
    {
        if (mark == null) { if (!on) return; double s = P.Room * .8; mark = new Border { Width = vert ? s : 4, Height = vert ? 4 : s, CornerRadius = new(2), Background = Ui.Brush("#FF4DA3FF"), IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, RenderTransform = markAt, Opacity = 0 }; Children.Add(mark); }
        mark.BeginAnimation(OpacityProperty, Ui.To(on ? 1 : 0, 120)); if (!on) return; var b = BarRect(); double g = Gap(pt).at - 2; if (vert) (markAt.X, markAt.Y) = (b.X + (b.Width - mark.Width) / 2, g); else (markAt.X, markAt.Y) = (g, b.Y + (b.Height - mark.Height) / 2);
    }
    void Menu()
    {
        var m = new ContextMenu();
        m.Items.Add(Ui.Item("Editar diseño…", Edit));
        m.Items.Add(Ui.Item("Ver la barra de Windows un momento", ShellGuard.Peek));
        m.Items.Add(new Separator());
        m.Items.Add(Ui.Item("Volver al escritorio de Windows", () => Manager.SetActive(false)));
        m.Items.Add(Ui.Item("Salir de EDeskX", App.Quit));
        Ui.Open(m, Bar);
    }

    // ---------- Widgets ----------
    FrameworkElement Create(WidgetConfig w, int zone)
    {
        var fs = w.FontSize > 0 ? w.FontSize : P.FontSize;
        switch (w.Type)
        {
            case "spacer": return new Border { Background = Brushes.Transparent, Width = vert ? 8 : w.Size, Height = vert ? w.Size : 8 };
            case "separator":
                var line = new Rectangle { Fill = Ui.Brush(w.Color, Color.FromArgb(90, 255, 255, 255)), Width = vert ? P.Room * .55 : 1, Height = vert ? 1 : P.Room * .55, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                return new Border { Background = Brushes.Transparent, Child = line, Width = vert ? P.Room : w.Size, Height = vert ? w.Size : P.Room };
            case "apps": return Apps(w, zone);
            case "tray": return new TrayView(P, w, preview);
        }
        if (w.DockStyle && Widgets.All.Any(d => d.Type == w.Type) && IsButton(w.Type)) return DockButton(w, zone);

        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var icon = new TextBlock { FontFamily = Ui.Glyphs, FontSize = fs * 1.1, VerticalAlignment = VerticalAlignment.Center };
        var text = new TextBlock { FontSize = fs, FontWeight = w.Bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center };
        if (!string.IsNullOrWhiteSpace(w.Color)) icon.Foreground = text.Foreground = Ui.Brush(w.Color);
        void Set(string g, string t)
        {
            if (icon.Text != g) icon.Text = g; if (text.Text != t) text.Text = t;
            icon.Visibility = string.IsNullOrEmpty(g) ? Visibility.Collapsed : Visibility.Visible;
            text.Visibility = string.IsNullOrEmpty(t) ? Visibility.Collapsed : Visibility.Visible;
            text.Margin = new(icon.Visibility == Visibility.Visible && text.Visibility == Visibility.Visible ? 5 : 0, 0, 0, 0);
        }
        var normal = Ui.Brush(w.Background);
        var chip = new Border { Child = row, Background = normal.Color.A == 0 ? Brushes.Transparent : normal, CornerRadius = new(w.Radius), Padding = w.Inner, BorderThickness = new(w.BorderSize), BorderBrush = w.BorderSize > 0 ? Ui.Brush(w.BorderColor) : null,
            Margin = vert ? new(2, P.Spacing / 2, 2, P.Spacing / 2) : new(P.Spacing / 2, 2, P.Spacing / 2, 2) };
        row.Children.Add(icon); row.Children.Add(text);
        bool clickable = true;
        void On(Action f) { updaters.Add(f); f(); }
        string G(string g) => w.ShowIcon ? g : ""; string V(string v) => w.ShowValue ? v : "";

        switch (w.Type)
        {
            case "clock": On(() => { string t; try { t = DateTime.Now.ToString(string.IsNullOrWhiteSpace(w.Text) ? "HH:mm" : w.Text.Replace("\\n", "\n")); } catch { t = "Formato no válido"; } Set("", t); }); Click(w.Action == "" ? "notif" : w.Action); break;
            case "text": Set("", w.Text.Replace("\\n", "\n")); if (w.Action != "") Click(w.Action); else clickable = false; break;
            case "title":
                text.MaxWidth = w.MaxWidth; text.TextTrimming = TextTrimming.CharacterEllipsis; clickable = false;
                On(() => Set("", Tracker.Windows.FirstOrDefault(x => x.H == Tracker.Active)?.Title ?? "Escritorio")); break;
            case "cpu": On(() => { lastCpu = SystemInfo.Cpu(); Set(G("\uE950"), V(lastCpu + " %")); }); chip.ToolTip = "Procesador"; Click(() => Catalog.Launch("taskmgr.exe")); break;
            case "ram": On(() => { lastRam = SystemInfo.Ram(); Set(G("\uE964"), V(lastRam + " %")); }); chip.ToolTip = "Memoria en uso"; Click(() => Catalog.Launch("taskmgr.exe")); break;
            case "battery":
                On(() =>
                {
                    var (has, pct, ac) = SystemInfo.Battery();
                    int n = Math.Clamp(pct / 10, 0, 10);
                    Set(G(!has ? "\uE945" : ac ? (n == 10 ? "\uEA93" : ((char)(0xE85A + n)).ToString()) : n == 10 ? "\uE83F" : ((char)(0xE850 + n)).ToString()), V(has ? pct + " %" : "CA"));
                });
                Click(() => Catalog.Launch("ms-settings:powersleep")); break;
            case "volume":
                void Vol() { var (v, mute) = SystemInfo.Volume(); Set(G(mute || v == 0 ? "\uE74F" : v < 34 ? "\uE993" : v < 67 ? "\uE994" : "\uE995"), V(v + " %")); }
                On(Vol); chip.ToolTip = "Rueda: subir o bajar · Clic: silenciar";
                if (!preview) chip.MouseWheel += (_, a) => { SystemInfo.AddVolume(a.Delta > 0 ? 2 : -2); Vol(); };
                Click(() => { SystemInfo.ToggleMute(); Vol(); }); break;
            case "network": On(() => { var (ok, wifi, name) = SystemInfo.Net(); Set(G(!ok ? "\uEB55" : wifi ? "\uE701" : "\uE839"), V(name)); }); Click("quick"); break;
            case "media":
                row.Children.Clear(); clickable = false;
                foreach (var (g, k) in new[] { ("\uE892", (byte)0xB1), ("\uE768", (byte)0xB3), ("\uE893", (byte)0xB0) })
                {
                    var b = new Border { Background = Brushes.Transparent, Padding = new(5, 2, 5, 2), Child = new TextBlock { Text = g, FontFamily = Ui.Glyphs, FontSize = fs * 1.1, Foreground = string.IsNullOrWhiteSpace(w.Color) ? Ui.Brush(P.Foreground) : Ui.Brush(w.Color) } };
                    if (!preview) b.MouseLeftButtonUp += (_, _) => Native.Keys(k);
                    b.MouseEnter += (_, _) => b.Opacity = .6; b.MouseLeave += (_, _) => b.Opacity = 1;
                    row.Children.Add(b);
                }
                break;
            default:
                Set(w.Image != "" ? "" : w.Glyph != "" ? w.Glyph : w.Text != "" ? "" : Widgets.Def(w.Type).Glyph, w.Text);
                if (w.Image != "") { var img = new Image { Width = fs * 1.5, Height = fs * 1.5, Margin = new(0, 0, w.Text != "" ? 5 : 0, 0) }; Icons.Load(img, w.Image); RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); row.Children.Insert(0, img); }
                if (w.Tooltips) chip.ToolTip = w.Text != "" ? w.Text : Widgets.Def(w.Type).Name;
                Click(() => Run(w, chip)); break;
        }
        void Click(object what)
        {
            if (preview) return;
            chip.MouseLeftButtonUp += (_, a) => { a.Handled = true; if (what is string s) Widgets.Do(s, chip); else ((Action)what)(); };
        }
        bool liquid = w.Liquid && UsesGlass && w.Type is ("cpu" or "ram" or "battery" or "volume");
        if (liquid)
        {
            var (top, deep) = w.Type switch { "cpu" => ("#35E6FF", "#0A35E8"), "ram" => ("#5CFFC0", "#007A6B"), "volume" => ("#FF6BD6", "#6A12D8"), _ => ("#FFD15C", "#D8480A") };
            double Lv() => w.Type switch { "cpu" => lastCpu, "ram" => lastRam, "battery" => SystemInfo.Battery() is var (has, pct, _) && has ? pct : 100, _ => SystemInfo.Volume() is var (v, m) && !m ? v : 0 } / 100.0;
            double level = Lv(); updaters.Add(() => level = Lv());
            vessels.Add((chip, w.Id, () => level, Ui.Col(w.LiquidTop, Ui.Col(top)), Ui.Col(w.LiquidDeep, Ui.Col(deep))));
            if (!vert && P.Thickness >= 90)
            {
                // Paneles altos: una esfera, como las de Monix.
                double z = Math.Max(20, P.Room - 28 - Math.Max(0, w.Outer.Top + w.Outer.Bottom)); chip.Width = chip.Height = z; chip.Margin = new(Math.Max(6, P.Spacing / 2), 0, Math.Max(6, P.Spacing / 2), 0); chip.Padding = new(0); row.Orientation = Orientation.Vertical;
                text.FontSize = z * .24; text.FontWeight = FontWeights.SemiBold; icon.FontSize = z * .13; icon.HorizontalAlignment = HorizontalAlignment.Center;
            }
            else if (vert) { chip.Width = Math.Max(14, P.Room - 12 - Math.Max(0, w.Outer.Left + w.Outer.Right)); chip.MinHeight = fs * 2.2; chip.HorizontalAlignment = HorizontalAlignment.Center; }
            else { chip.Height = Math.Max(14, P.Room - 14 - Math.Max(0, w.Outer.Top + w.Outer.Bottom)); chip.MinWidth = fs * 6; chip.Padding = new(w.Inner.Left + 2, Math.Max(0, w.Inner.Top - 2), w.Inner.Right + 2, Math.Max(0, w.Inner.Bottom - 2)); chip.VerticalAlignment = VerticalAlignment.Center; }
            text.FontWeight = FontWeights.SemiBold; chip.CornerRadius = new(999); clickable = false;
        }
        // Texto legible sobre cualquier fondo, como en Monix.
        if (UsesGlass) row.Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 1, Direction = 270, Opacity = .6, RenderingBias = RenderingBias.Performance };
        if (clickable)
        {
            chip.MouseEnter += (_, _) => chip.Background = new SolidColorBrush(Color.FromArgb(50, 255, 255, 255));
            chip.MouseLeave += (_, _) => chip.Background = normal.Color.A == 0 ? Brushes.Transparent : normal;
        }
        return chip;
    }
    static bool IsButton(string t) => t is "launcher" or "command" or "power" or "taskview" or "desktop" or "quick" or "notif" or "peek" or "search" or "editor";
    static void Run(WidgetConfig w, UIElement el)
    {
        if (w.Action != "") Widgets.Do(w.Action, el);
        else if (w.Type == "command") Catalog.Launch(w.Command, w.Args);
        else Widgets.Do(w.Type, el);
    }
    double Fit(double icon) => Math.Max(8, Math.Min(icon, P.Room - 2));

    ToolTip Tip(string t) => new() { Content = t, HasDropShadow = false, Placement = P.Edge switch { Edge.Superior => System.Windows.Controls.Primitives.PlacementMode.Bottom, Edge.Izquierda => System.Windows.Controls.Primitives.PlacementMode.Right, Edge.Derecha => System.Windows.Controls.Primitives.PlacementMode.Left, _ => System.Windows.Controls.Primitives.PlacementMode.Top } };

    FrameworkElement DockButton(WidgetConfig w, int zone)
    {
        double s = Fit(w.IconSize);
        FrameworkElement icon;
        if (w.Image != "") { var img = new Image(); Icons.Load(img, w.Image); RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); icon = img; }
        else if (w.Type == "command" && w.Glyph == "" && w.Command != "") { var img = new Image(); Icons.Load(img, w.Command); RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); icon = img; }
        else icon = new TextBlock { Text = w.Glyph != "" ? w.Glyph : Widgets.Def(w.Type).Glyph, FontFamily = Ui.Glyphs, FontSize = s * .55, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Ui.Brush(string.IsNullOrWhiteSpace(w.Color) ? P.Foreground : w.Color) };
        var t = new Tile(P, w, s, icon) { Zone = zone, Still = w.Still };
        if (w.Tooltips) t.Face.ToolTip = Tip(w.Text != "" ? w.Text : Widgets.Def(w.Type).Name);
        if (!preview)
        {
            if (w.Press == LaunchFx.Gelatina) { t.MouseLeftButtonDown += (_, _) => t.Hold(); t.MouseLeave += (_, _) => t.Release(); }
            t.MouseLeftButtonUp += (_, a) => { a.Handled = true; t.Play(w.Press); Run(w, t); };
        }
        tiles.Add(t); return t;
    }

    FrameworkElement Apps(WidgetConfig w, int zone)
    {
        var host = new StackPanel { Orientation = vert ? Orientation.Vertical : Orientation.Horizontal, Background = Brushes.Transparent, MinWidth = 20, MinHeight = 20 };
        double size = Fit(w.IconSize);
        var live = new Dictionary<string, (Tile t, Pin pin, List<Win> wins)>();
        bool first = true;
        void Refresh()
        {
            var wins = Tracker.Windows.Where(x => !w.OnlyThisMonitor || MonitorHandle == 0 || x.Mon == MonitorHandle).ToList();
            var want = new List<(string key, Pin pin, List<Win> wins)>();
            int n = 0;
            foreach (var p in w.Pins) { var mine = wins.Where(x => Tracker.Matches(p, x)).ToList(); wins.RemoveAll(mine.Contains); want.Add(($"pin{n++}:{p.Target}{p.Args}{p.Icon}", p, mine)); }
            if (w.ShowRunning) foreach (var g in wins.GroupBy(x => x.Key)) want.Add(("run:" + g.Key, null, g.ToList()));
            if (!want.Select(x => x.key).SequenceEqual(live.Keys))
            {
                var old = new Dictionary<string, (Tile t, Pin pin, List<Win> wins)>(live);
                foreach (var o in old.Values) tiles.Remove(o.t);
                host.Children.Clear(); live.Clear();
                foreach (var (key, pin, ws) in want)
                {
                    Tile t;
                    if (old.TryGetValue(key, out var o)) t = o.t;
                    else { t = Make(key, pin, ws); if (!first) t.Appear(); }
                    live[key] = (t, pin, ws); host.Children.Add(t); tiles.Add(t);
                }
                dirty = true; first = false;
            }
            foreach (var (key, pin, ws) in want)
            {
                var t = live[key].t; live[key] = (t, pin, ws);
                t.Mark.Opacity = ws.Count == 0 ? 0 : ws.Any(x => x.H == Tracker.Active) ? 1 : .55;
                ToolTipService.SetIsEnabled(t.Face, !w.Previews || ws.Count == 0);   // con ventanas abiertas ya salen las previas
                var name = pin?.Name ?? (ws.Count == 1 ? ws[0].Title : ws[0].Title + $" (+{ws.Count - 1})"); if (w.Tooltips && t.Face.ToolTip is ToolTip tip) tip.Content = name;
                var b = w.Muted.Contains(Badges.Key(pin, ws)) || w.Badge == BadgeStyle.Ninguno ? default : Badges.For(pin, ws, w.BadgeCount, w.BadgeText);
                if (preview && Stage != null && key == want[0].key && b.Count == 0) b = new(3, false, "");   // en el editor siempre hay uno de muestra
                if (t.Notify(b.Count, b.Calling) && w.BadgeJump && !preview) t.Play(LaunchFx.Rebote);
                if (w.Tooltips && !string.IsNullOrEmpty(b.Text) && t.Face.ToolTip is ToolTip tt) tt.Content = name + "\n" + b.Text;
                System.Windows.Automation.AutomationProperties.SetName(t.Face.Child, name + (b.Count > 0 ? $", {b.Count} avisos" : b.Calling ? ", pide atención" : ""));
            }
        }
        Tile Make(string key, Pin pin, List<Win> ws)
        {
            var img = new Image(); RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var src = pin != null ? (pin.Icon != "" ? pin.Icon : pin.Target) : ws[0].Icon;
            Icons.Load(img, src);
            var t = new Tile(P, w, size, img) { Key = key, Zone = zone };
            if (w.Tooltips) t.Face.ToolTip = Tip("");
            if (preview) return t;
            if (w.Previews)
            {
                t.MouseEnter += (_, _) => Previews.Enter(t, this, w, () => live.TryGetValue(key, out var l) ? new(l.pin?.Name ?? "", w.BadgeText && w.Badge != BadgeStyle.Ninguno && !w.Muted.Contains(Badges.Key(l.pin, l.wins)) ? Badges.For(l.pin, l.wins, w.BadgeCount, true).Text : "", l.wins, new(img)) : new("", "", [], null));
                t.MouseLeave += (_, _) => Previews.Leave(t); t.PreviewMouseDown += (_, _) => Previews.Dismiss(t);
            }
            t.MouseLeftButtonUp += (_, a) =>
            {
                a.Handled = true; var (_, p, wl) = live[key];
                if (wl.Count == 0) { t.Play(P.Launch); Open(p, wl); return; }
                int i = wl.FindIndex(x => x.H == Tracker.Active);
                if (wl.Count == 1 && i == 0 && !Native.IsIconic(wl[0].H)) WindowFx.Minimize(wl[0].H);
                else Tracker.Activate(wl[(i + 1) % wl.Count].H);
            };
            t.MouseDown += (_, a) => { if (a.ChangedButton == MouseButton.Middle && live.TryGetValue(key, out var l)) { t.Play(P.Launch); Open(l.pin, l.wins); } };
            t.MouseRightButtonUp += (_, a) =>
            {
                a.Handled = true; var (_, p, wl) = live[key]; var m = new ContextMenu();
                foreach (var x in wl.Take(12)) m.Items.Add(Ui.Item(x.Title.Length > 60 ? x.Title[..60] + "…" : x.Title, () => Tracker.Activate(x.H)));
                if (wl.Count > 0) m.Items.Add(new Separator());
                m.Items.Add(Ui.Item(wl.Count > 0 ? "Abrir otra ventana" : "Abrir", () => { t.Play(P.Launch); Open(p, wl); }));
                if (p == null) m.Items.Add(Ui.Item("Anclar al dock", () => { w.Pins.Add(Catalog.FromWindow(wl[0])); Manager.ConfigEdited(); }));
                else
                {
                    int i = w.Pins.IndexOf(p);
                    m.Items.Add(Ui.Item("Mover antes", () => { w.Pins.RemoveAt(i); w.Pins.Insert(i - 1, p); Manager.ConfigEdited(); }, i > 0));
                    m.Items.Add(Ui.Item("Mover después", () => { w.Pins.RemoveAt(i); w.Pins.Insert(i + 1, p); Manager.ConfigEdited(); }, i < w.Pins.Count - 1));
                    m.Items.Add(Ui.Item("Quitar del dock", () => { w.Pins.Remove(p); Manager.ConfigEdited(); }));
                }
                if (w.Badge != BadgeStyle.Ninguno) { var k = Badges.Key(p, wl); bool off = w.Muted.Contains(k); m.Items.Add(Ui.Item(off ? "Volver a mostrar sus avisos" : "Silenciar sus avisos", () => { if (!w.Muted.Remove(k)) w.Muted.Add(k); Manager.ConfigEdited(); })); }
                if (wl.Count > 0) m.Items.Add(Ui.Item(wl.Count == 1 ? "Cerrar ventana" : $"Cerrar las {wl.Count} ventanas", () => { foreach (var x in wl) Native.PostMessage(x.H, 0x10, 0, 0); }));
                var procs = Killer.Of(p, wl);
                if (procs.Count > 0) m.Items.Add(Ui.Item(procs.Count == 1 ? "Finalizar proceso" : $"Finalizar procesos ({procs.Count})", () => Killer.EndAndTell(p?.Name ?? Catalog.AppName(wl[0]), procs)));
                m.Items.Add(new Separator()); m.Items.Add(Ui.Item("Editar diseño…", Edit));
                Ui.Open(m, t);
            };
            return t;
        }
        static void Open(Pin p, List<Win> wl) { p ??= Catalog.FromWindow(wl[0]); Catalog.Launch(p.Target, p.Args); }
        pinned ??= () => [.. live.Values.Where(l => l.pin != null).Select(l => l.t)];
        updaters.Add(Refresh); Refresh();
        finders.Add(x => live.Values.FirstOrDefault(l => l.wins.Any(q => q.H == x.H)).t ?? live.Values.FirstOrDefault(l => l.pin != null && Tracker.Matches(l.pin, x)).t);
        return host;
    }

    // ---------- Animación al pasar el ratón ----------
    void StartAnim() { if (animating || tiles.Count == 0 || P.Hover == HoverFx.Ninguno) return; animating = true; sw.Restart(); CompositionTarget.Rendering += Frame; }
    void StopAnim() { if (!animating) return; animating = false; CompositionTarget.Rendering -= Frame; }

    /// <summary>Centros de los iconos en reposo: medir contra ellos evita que el efecto se realimente y tiemble.</summary>
    void MeasureRest()
    {
        foreach (var t in tiles) t.SetLen(1);
        shift.X = shift.Y = 0; foreach (var z in zoneShift) z.X = z.Y = 0;
        UpdateLayout();
        foreach (var t in tiles) { var c = t.TransformToAncestor(this).Transform(new Point(t.ActualWidth / 2, t.ActualHeight / 2)); t.Center = vert ? c.Y : c.X; }
        foreach (var t in tiles) t.SetLen(t.Cur);
        dirty = false;
    }
    void Frame(object s, EventArgs e)
    {
        if (PresentationSource.FromVisual(this) == null) { StopAnim(); return; }
        double dt = Math.Min(sw.Elapsed.TotalSeconds, .05); sw.Restart();
        if (dt <= 0) return;
        if (dirty) MeasureRest();
        Native.GetCursorPos(out var cp);
        var pt = PointFromScreen(new Point(cp.X, cp.Y));
        var bar = Bar.TransformToAncestor(this).TransformBounds(new Rect(Bar.RenderSize));
        bool grown = tiles.Any(t => t.H > .05);
        double icon = tiles.Max(t => vert ? t.Width : t.Height);
        if (grown) { double g = icon * (P.HoverScale - 1); var v = Tile.Inward(P.Edge); if (v.Y < 0) { bar.Y -= g; bar.Height += g; } else if (v.Y > 0) bar.Height += g; else if (v.X > 0) bar.Width += g; else { bar.X -= g; bar.Width += g; } }
        bool inside = bar.Contains(pt) && (preview && Native.CursorOverride == null ? IsMouseOver : true) && Mouse.LeftButton != MouseButtonState.Pressed | !preview;
        if (inside) mouse = vert ? pt.Y : pt.X;
        double k = 1 - Math.Exp(-dt * P.Speed), range = P.HoverRange * icon; bool moving = false;
        bool spread = P.Hover is HoverFx.Magnificar or HoverFx.Ola;
        foreach (var t in tiles)
        {
            double d = Math.Abs(mouse - t.Center);
            double f = !inside || t.Still ? 0 : spread ? (d < range ? .5 * (1 + Math.Cos(Math.PI * d / range)) : 0) : d < t.Len / 2 ? 1 : 0;
            t.H += (f - t.H) * k; if (Math.Abs(f - t.H) < .002) t.H = f; else moving = true;
            double z = 1 + (P.HoverScale - 1) * t.H;
            switch (P.Hover)
            {
                case HoverFx.Magnificar: t.Cur = z; t.SetLen(z); t.Scale.ScaleX = t.Scale.ScaleY = z; break;
                case HoverFx.Zoom: t.Scale.ScaleX = t.Scale.ScaleY = z; Panel.SetZIndex(t, t.H > .5 ? 1 : 0); break;
                case HoverFx.Ola: case HoverFx.Elevar: t.Offset(icon * (P.HoverScale - 1) * t.H * .6); break;
                case HoverFx.Brillo: t.Glow.Opacity = Math.Min(1, t.H * P.HoverScale * .6); break;
            }
        }
        if (P.Hover == HoverFx.Magnificar) ApplyShift();
        if (!inside && !moving) { foreach (var t in tiles) t.H = 0; StopAnim(); }
    }
    /// <summary>Compensa el crecimiento para que el icono bajo el cursor siga bajo el cursor.</summary>
    void ApplyShift()
    {
        foreach (var g in P.Fit ? tiles.GroupBy(_ => -1) : tiles.GroupBy(t => t.Zone))
        {
            double total = 0, before = 0;
            foreach (var t in g) { double grow = t.Len * (t.Cur - 1); total += grow; before += grow * Math.Clamp((mouse - (t.Center - t.Len / 2)) / t.Len, 0, 1); }
            double a = !P.Fit ? g.Key / 2.0 : P.Edge == Edge.Flotante || P.Align == AlignMode.Centro ? .5 : P.Align == AlignMode.Inicio ? 0 : 1;
            var tr = P.Fit ? shift : zoneShift[g.Key];
            if (vert) tr.Y = a * total - before; else tr.X = a * total - before;
        }
    }

    // ---------- Mostrar / ocultar ----------
    public bool Hidden { get; private set; }
    public void SetHidden(bool h, double ms = 260)
    {
        Hidden = h; var v = Tile.Inward(P.Edge); double d = h ? -(P.Thickness + P.Near + 14) : 0;
        if (v.X != 0) hide.BeginAnimation(TranslateTransform.XProperty, Ui.To(v.X * d, ms)); else hide.BeginAnimation(TranslateTransform.YProperty, Ui.To(v.Y * d, ms));
    }
    public void Enter()
    {
        if (P.Entry == EntryFx.Fundido) BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450)));
        if (P.Entry == EntryFx.Deslizar && P.Edge != Edge.Flotante)
        {
            var v = Tile.Inward(P.Edge); double d = -(P.Thickness + P.Near + 14);
            var a = new DoubleAnimation(v.X != 0 ? v.X * d : v.Y * d, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            hide.BeginAnimation(v.X != 0 ? TranslateTransform.XProperty : TranslateTransform.YProperty, a);
        }
    }
    public Rect BarRect() => Bar.TransformToAncestor(this).TransformBounds(new Rect(Bar.RenderSize));
}
