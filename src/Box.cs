using System.Globalization;
using System.Text.Json.Serialization;
using System.Windows.Input;
namespace EDeskX;

/// <summary>Las cuatro medidas de un margin o un padding, en el orden de CSS.</summary>
public record struct Sides(double Top, double Right, double Bottom, double Left)
{
    public static implicit operator Thickness(Sides s) => new(s.Left, s.Top, s.Right, s.Bottom);
    /// <summary>Lo mismo al pasar de horizontal a vertical o al revés: lo que iba a lo largo sigue yendo a lo largo.</summary>
    [JsonIgnore] public readonly Sides Turned => new(Left, Bottom, Right, Top);
    /// <summary>Como se escribe en CSS: de uno a cuatro números.</summary>
    [JsonIgnore] public readonly string Css
    {
        get { static string N(double v) => v.ToString("0.##", CultureInfo.InvariantCulture); return Left != Right ? $"{N(Top)} {N(Right)} {N(Bottom)} {N(Left)}" : Top != Bottom ? $"{N(Top)} {N(Right)} {N(Bottom)}" : Top != Right ? $"{N(Top)} {N(Right)}" : N(Top); }
    }
    public static Sides? Parse(string t)
    {
        var v = new List<double>(); foreach (var x in t.Trim().TrimEnd(';').Split(' ', StringSplitOptions.RemoveEmptyEntries)) if (Number(x) is { } n) v.Add(n); else return null;
        return v.Count switch { 1 => new(v[0], v[0], v[0], v[0]), 2 => new(v[0], v[1], v[0], v[1]), 3 => new(v[0], v[1], v[2], v[1]), 4 => new(v[0], v[1], v[2], v[3]), _ => null };
    }
    public static double? Number(string t) { t = t.Trim().Replace(',', '.'); if (t.EndsWith("px", StringComparison.OrdinalIgnoreCase)) t = t[..^2]; return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null; }
    public readonly Sides Clamp(double min, double max) => new(Math.Clamp(Top, min, max), Math.Clamp(Right, min, max), Math.Clamp(Bottom, min, max), Math.Clamp(Left, min, max));
    public readonly double this[int i] => i switch { 0 => Top, 1 => Right, 2 => Bottom, _ => Left };
    public readonly Sides With(int i, double v) => i switch { 0 => this with { Top = v }, 1 => this with { Right = v }, 2 => this with { Bottom = v }, _ => this with { Left = v } };
    // Cerca = lado del borde de la pantalla; lejos = lado del centro.
    public readonly double Near(Edge e) => e switch { Edge.Superior => Top, Edge.Inferior => Bottom, Edge.Izquierda => Left, Edge.Derecha => Right, _ => 0 };
    public static Sides From(Edge e, double near, double far, double start, double end) => e switch { Edge.Inferior => new(far, end, near, start), Edge.Izquierda => new(start, far, end, near), Edge.Derecha => new(start, near, end, far), _ => new(near, end, far, start) };
    public static Edge Opposite(Edge e) => e switch { Edge.Superior => Edge.Inferior, Edge.Inferior => Edge.Superior, Edge.Izquierda => Edge.Derecha, _ => Edge.Izquierda };
    /// <summary>Al llevar un panel de un borde a otro, la distancia al borde sigue siendo distancia al borde.</summary>
    public readonly Sides Moved(Edge from, Edge to) { bool v = from is Edge.Izquierda or Edge.Derecha; return From(to, Near(from), Near(Opposite(from)), v ? Top : Left, v ? Bottom : Right); }
}

/// <summary>Recuadro de margin y padding como el de los inspectores web. Las flechas suben y bajan de 1 en 1 (con Mayús, de 10 en 10).</summary>
public class BoxEditor : StackPanel
{
    public static readonly Color MarginColor = Ui.Col("#FFF6B26B"), PaddingColor = Ui.Col("#FF93C47D");
    readonly List<Action> refresh = [];
    public BoxEditor(string center, params (string name, Color color, double min, double max, Func<Sides> get, Action<Sides> set)[] boxes)
    {
        FrameworkElement inner = new Border { Background = Ui.Brush("#FF4A7FB5"), CornerRadius = new(3), Padding = new(10, 7, 10, 7), Child = new TextBlock { Text = center, FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } };
        foreach (var (name, color, min, max, get, set) in boxes.Reverse())
        {
            var g = new Grid(); foreach (var l in new[] { GridLength.Auto, new(1, GridUnitType.Star), GridLength.Auto }) { g.RowDefinitions.Add(new() { Height = l }); g.ColumnDefinitions.Add(new() { Width = l }); }
            void Put(UIElement e, int r, int c) { Grid.SetRow(e, r); Grid.SetColumn(e, c); g.Children.Add(e); }
            Put(new TextBlock { Text = name, FontSize = 10.5, Opacity = .85, Margin = new(6, 4, 0, 0), VerticalAlignment = VerticalAlignment.Top }, 0, 0); Put(inner, 1, 1);
            foreach (var (i, r, c, side) in new[] { (0, 0, 1, "arriba"), (1, 1, 2, "derecha"), (2, 2, 1, "abajo"), (3, 1, 0, "izquierda") }) Put(Field($"{name} {side}", 42, () => get()[i].ToString("0.##"), t => Sides.Number(t) is { } v ? get().With(i, Math.Clamp(v, min, max)) : null, get, set, true), r, c);
            inner = new Border { Child = g, CornerRadius = new(4), BorderThickness = new(1), BorderBrush = new SolidColorBrush(color), Background = new SolidColorBrush(Color.FromArgb(38, color.R, color.G, color.B)), Margin = new(0) };
        }
        Children.Add(inner);
        foreach (var (name, color, min, max, get, set) in boxes)
        {
            var d = new DockPanel { Margin = new(0, 6, 0, 0) }; d.Children.Add(new Border { Width = 10, Height = 10, CornerRadius = new(2), Background = new SolidColorBrush(color), Margin = new(0, 0, 6, 0) });
            d.Children.Add(new TextBlock { Text = name + ":", FontFamily = new("Consolas"), FontSize = 12, Width = 62, VerticalAlignment = VerticalAlignment.Center });
            d.Children.Add(Field(name + " en CSS", double.NaN, () => get().Css, t => Sides.Parse(t)?.Clamp(min, max), get, set, false)); Children.Add(d);
        }
        Children.Add(new TextBlock { Text = "Un número vale para los cuatro lados; \"8 12\" es arriba-abajo y lados; cuatro van en el orden arriba, derecha, abajo, izquierda.", FontSize = 11, Opacity = .6, TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) });
    }
    TextBox Field(string label, double width, Func<string> show, Func<string, Sides?> read, Func<Sides> get, Action<Sides> set, bool step)
    {
        var t = new TextBox { Text = show(), Width = width, MinWidth = 0, FontSize = 12, Padding = new(3, 3, 3, 3), Margin = new(step ? 3 : 0), TextAlignment = step ? TextAlignment.Center : TextAlignment.Left, HorizontalAlignment = step ? HorizontalAlignment.Center : HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        if (!step) t.FontFamily = new("Consolas"); System.Windows.Automation.AutomationProperties.SetName(t, label); t.ToolTip = label;
        refresh.Add(() => { if (!t.IsKeyboardFocused) t.Text = show(); });
        void Apply(bool tidy) { if (read(t.Text) is { } v) { if (v != get()) { set(v); foreach (var r in refresh) r(); } } if (tidy) t.Text = show(); }
        t.TextChanged += (_, _) => { if (t.IsKeyboardFocused && step) Apply(false); };   // se ve mientras se escribe
        t.LostKeyboardFocus += (_, _) => Apply(true); t.GotKeyboardFocus += (_, _) => t.SelectAll();
        t.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; Apply(true); t.SelectAll(); }
            else if (step && e.Key is Key.Up or Key.Down && Sides.Number(t.Text) is { } v) { e.Handled = true; t.Text = (v + (e.Key == Key.Up ? 1 : -1) * (Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1)).ToString("0.##"); Apply(true); t.SelectAll(); }
        };
        return t;
    }
    /// <summary>La zona entre dos rectángulos, para señalar en el lienzo el margin o el padding.</summary>
    public static System.Windows.Shapes.Path Ring(Rect outer, Rect inner, Color c) => new() { Fill = new SolidColorBrush(Color.FromArgb(120, c.R, c.G, c.B)), Data = new GeometryGroup { FillRule = FillRule.EvenOdd, Children = { new RectangleGeometry(outer), new RectangleGeometry(inner) } } };
    public static Rect Grow(Rect r, Sides s, double k) => new(new Point(r.X - s.Left * k, r.Y - s.Top * k), new Size(Math.Max(0, r.Width + (s.Left + s.Right) * k), Math.Max(0, r.Height + (s.Top + s.Bottom) * k)));
}
