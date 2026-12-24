using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Shapes;
namespace EDeskX;

/// <summary>Muestra de color con selector: matiz, saturación, brillo, opacidad y código.</summary>
public class ColorField : DockPanel
{
    double h, s, v, a = 1; bool busy; string value; readonly Action<string> changed; readonly bool allowEmpty;
    readonly Border swatch = new() { Width = 40, Height = 24, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = new SolidColorBrush(Color.FromArgb(90, 128, 128, 128)) };
    readonly TextBox hex = new() { FontFamily = new("Cascadia Mono, Consolas"), VerticalContentAlignment = VerticalAlignment.Center };
    readonly Popup pop = new() { StaysOpen = false, AllowsTransparency = true, Placement = PlacementMode.Left };
    readonly Border hueBase = new() { CornerRadius = new(6) }; readonly Ellipse knob = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 0 } };
    readonly Slider hue = new() { Maximum = 360 }, alpha = new() { Maximum = 100 };
    const double W = 230, H = 150;
    static Color Hsv(double h, double s, double v)
    {
        double F(double n) { double k = (n + h / 60) % 6; return v - v * s * Math.Max(0, Math.Min(Math.Min(k, 4 - k), 1)); }
        return Color.FromRgb((byte)Math.Round(F(5) * 255), (byte)Math.Round(F(3) * 255), (byte)Math.Round(F(1) * 255));
    }
    public ColorField(string val, string label, bool allowEmpty, Action<string> changed)
    {
        this.changed = changed; this.allowEmpty = allowEmpty;
        var b = new Button { Content = swatch, Padding = new(3), Margin = new(0, 0, 6, 0) };
        System.Windows.Automation.AutomationProperties.SetName(b, label); System.Windows.Automation.AutomationProperties.SetName(hex, label + ", código");
        b.Click += (_, _) => { pop.PlacementTarget = b; pop.IsOpen = true; };
        Children.Add(b); Children.Add(hex);
        var sat = new Border { CornerRadius = new(6), Background = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0) };
        var val2 = new Border { CornerRadius = new(6), Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90) };
        var cv = new Canvas { IsHitTestVisible = false }; cv.Children.Add(knob);
        var sq = new Grid { Width = W, Height = H, Cursor = Cursors.Cross }; foreach (UIElement e in new UIElement[] { hueBase, sat, val2, cv }) sq.Children.Add(e);
        void Pick(MouseEventArgs e) { var p = e.GetPosition(sq); s = Math.Clamp(p.X / W, 0, 1); v = 1 - Math.Clamp(p.Y / H, 0, 1); Emit(); }
        sq.MouseLeftButtonDown += (_, e) => { sq.CaptureMouse(); Pick(e); }; sq.MouseMove += (_, e) => { if (sq.IsMouseCaptured) Pick(e); }; sq.MouseLeftButtonUp += (_, _) => sq.ReleaseMouseCapture();
        var rb = new LinearGradientBrush { EndPoint = new(1, 0) }; for (int i = 0; i <= 6; i++) rb.GradientStops.Add(new(Hsv(i * 60 % 360, 1, 1), i / 6.0));
        hue.ValueChanged += (_, _) => { if (!busy) { h = hue.Value; Emit(); } }; alpha.ValueChanged += (_, _) => { if (!busy) { a = alpha.Value / 100; Emit(); } };
        var st = new StackPanel { Width = W };
        st.Children.Add(sq); st.Children.Add(new TextBlock { Text = "Tono", Margin = new(0, 10, 0, 2) }); st.Children.Add(new Border { Height = 8, CornerRadius = new(4), Background = rb, Margin = new(0, 2, 0, 0) }); st.Children.Add(hue);
        st.Children.Add(new TextBlock { Text = "Opacidad", Margin = new(0, 6, 0, 0) }); st.Children.Add(alpha);
        var sw = new UniformGrid { Columns = 8, Margin = new(0, 6, 0, 0) };
        foreach (var c in new[] { "#FFFFFF", "#101018", "#5E6472", "#E5484D", "#F2994A", "#F2C94C", "#30A46C", "#00B8D9", "#3E63DD", "#8E4EC6", "#FF2BD6", "#00E5FF", "#1B1E25", "#E95420", "#3DAEE9", "#A3BE8C" })
        {
            var x = new Border { Height = 22, Margin = new(2), CornerRadius = new(4), Background = Ui.Brush(c), Cursor = Cursors.Hand };
            x.MouseLeftButtonUp += (_, _) => { FromColor(Ui.Col(c), true); Emit(); }; sw.Children.Add(x);
        }
        st.Children.Add(sw);
        pop.Child = new Border { Child = st, Padding = new(14), CornerRadius = new(10), Background = Ui.Brush("#FF2B2B30"), BorderBrush = Ui.Brush("#40FFFFFF"), BorderThickness = new(1) };
        TextElement.SetForeground(pop.Child, Brushes.White);
        hex.LostFocus += (_, _) => Typed(); hex.KeyDown += (_, e) => { if (e.Key == Key.Enter) Typed(); };
        value = val ?? ""; if (value != "") FromColor(Ui.Col(value), false); Show();
    }
    void Typed()
    {
        var t = hex.Text.Trim(); if (t == value) return;
        if (t == "" && allowEmpty) { value = ""; Show(); changed(""); return; }
        if (!t.StartsWith('#') && t.All(Uri.IsHexDigit)) t = "#" + t;
        try { FromColor((Color)ColorConverter.ConvertFromString(t), false); Emit(); } catch { Show(); }
    }
    void FromColor(Color c, bool keepAlpha)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), d = mx - mn;
        v = mx; s = mx == 0 ? 0 : d / mx;
        if (d > 0) h = 60 * (mx == r ? ((g - b) / d + 6) % 6 : mx == g ? (b - r) / d + 2 : (r - g) / d + 4);
        if (!keepAlpha) a = c.A / 255.0; else if (a < .05) a = 1;
    }
    void Emit() { var c = Hsv(h, s, v); c.A = (byte)Math.Round(a * 255); value = c.ToString(); Show(); changed(value); }
    void Show()
    {
        busy = true; hex.Text = value; swatch.Background = value == "" ? Brushes.Transparent : Ui.Brush(value);
        hueBase.Background = new SolidColorBrush(Hsv(h, 1, 1)); Canvas.SetLeft(knob, s * W - 7); Canvas.SetTop(knob, (1 - v) * H - 7);
        hue.Value = h; alpha.Value = a * 100; busy = false;
    }
}
