namespace EDeskX;

public static class Presets
{
    public static readonly string[] Names = ["Liquid Glass", "macOS", "GNOME", "KDE Plasma", "Islas", "Neón", "Vacío"];
    public const string GlassTint = "#0D0A0F1F";
    static WidgetConfig W(string t, Action<WidgetConfig> f = null) { var w = Widgets.New(t); f?.Invoke(w); return w; }

    public static void Apply(Config c, string name)
    {
        // Las apps que ya hayas anclado se conservan al cambiar de plantilla.
        var pins = c.Panels.SelectMany(p => p.Zones).SelectMany(z => z).Where(w => w.Type == "apps").OrderByDescending(w => w.Pins.Count).FirstOrDefault()?.Pins ?? Catalog.TaskbarPins();
        WidgetConfig Dock(double size, Action<WidgetConfig> f = null) => W("apps", w => { w.Pins = pins; w.IconSize = size; f?.Invoke(w); });
        WidgetConfig Launch(double size, string tile = "#00000000") => W("launcher", w => { w.DockStyle = true; w.IconSize = size; w.TileColor = tile; });
        WidgetConfig[] status() => [W("network", w => w.ShowValue = false), W("volume", w => w.ShowValue = false), W("tray")];
        // Fondo del lanzador: solo se toca si lo puso una plantilla.
        const string Dark = "#D8101018", Tint = "#4D0A0F1F"; bool glass = name == "Liquid Glass";
        c.LauncherGlass = glass; if (c.LauncherBackground is Dark or Tint) c.LauncherBackground = glass ? Tint : Dark;
        WidgetConfig Level(string t) => W(t, w => w.Liquid = true);
        c.Panels = name switch
        {
            // El cristal líquido de Monix: mismo desenfoque, refracción, tinte y colores de los líquidos.
            "Liquid Glass" =>
            [
                new() { Name = "Barra superior", Glass = true, Background = GlassTint, Thickness = 38, Margin = 8, SideMargin = 12, Radius = 19, Padding = 12, Shadow = 10, Spacing = 4,
                    Start = [W("launcher", w => { w.Glyph = "\uE80A"; w.FontSize = 15; }), W("title", w => w.Bold = true)], Center = [W("clock", w => w.Text = "dddd, d MMMM")],
                    End = [Level("cpu"), Level("ram"), .. status(), W("quick"), W("power"), W("clock", w => { w.Text = "HH:mm"; w.Bold = true; w.FontSize = 17; })] },
                new() { Name = "Dock", Glass = true, Background = GlassTint, Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 76, Margin = 10, Radius = 28, Padding = 14, Shadow = 12,
                    Center = [Launch(52), W("separator"), Dock(52)] },
            ],
            "macOS" =>
            [
                new() { Name = "Barra superior", Thickness = 30, Background = "#66101018", Start = [W("launcher", w => { w.Glyph = "\uE80A"; w.FontSize = 14; }), W("title", w => w.Bold = true)],
                    End = [W("cpu"), W("ram"), .. status(), W("quick"), W("power"), W("clock")] },
                new() { Name = "Dock", Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 68, Margin = 8, Radius = 20, Padding = 8, Background = "#55303040", BorderSize = 1, Shadow = 18,
                    Center = [Launch(50, "#33FFFFFF"), W("separator"), Dock(50)] },
            ],
            "GNOME" =>
            [
                new() { Name = "Barra superior", Thickness = 32, Background = "#FF000000", Blur = false, Font = "Cantarell, Segoe UI", Start = [W("taskview", w => { w.Text = "Actividades"; w.Bold = true; })],
                    Center = [W("clock", w => { w.Bold = true; w.Text = "d MMM  HH:mm"; })], End = [.. status(), W("battery", w => w.ShowValue = false), W("power")] },
                new() { Name = "Dash", Edge = Edge.Izquierda, Thickness = 72, Background = "#E6181818", Hover = HoverFx.Brillo, Launch = LaunchFx.Pulso, HoverScale = 1.4,
                    Start = [Dock(48, w => w.IndicatorColor = "#FFE95420")], End = [Launch(48)] },
            ],
            "KDE Plasma" =>
            [
                new() { Name = "Panel", Edge = Edge.Inferior, Thickness = 50, Margin = 8, SideMargin = 8, Radius = 12, Background = "#D01B1E25", BorderSize = 1, BorderColor = "#30FFFFFF", Shadow = 14, Hover = HoverFx.Elevar, HoverScale = 1.2,
                    Start = [Launch(36), Dock(36, w => { w.Indicator = IndicatorStyle.Linea; w.IndicatorColor = "#FF3DAEE9"; })],
                    End = [.. status(), W("notif"), W("clock", w => w.Text = "HH:mm\\nd/M/yyyy"), W("desktop")] },
            ],
            "Islas" =>
            [
                new() { Name = "Isla izquierda", Reserve = false, Length = LengthMode.Ajustada, Align = AlignMode.Inicio, Thickness = 38, Margin = 8, SideMargin = 12, Radius = 19, Background = "#E614141C", Center = [W("launcher"), W("title", w => w.MaxWidth = 300)] },
                new() { Name = "Isla del reloj", Length = LengthMode.Ajustada, Thickness = 38, Margin = 8, Radius = 19, Background = "#E614141C", Center = [W("clock", w => w.Bold = true)] },
                new() { Name = "Isla de estado", Reserve = false, Length = LengthMode.Ajustada, Align = AlignMode.Fin, Thickness = 38, Margin = 8, SideMargin = 12, Radius = 19, Background = "#E614141C", End = [W("cpu"), .. status(), W("power")] },
                new() { Name = "Dock", Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 64, Margin = 10, Radius = 32, Padding = 16, Background = "#E614141C", AutoHide = HideMode.Inteligente, Hover = HoverFx.Ola, Center = [Dock(44)] },
            ],
            "Neón" =>
            [
                new() { Name = "Barra superior", Thickness = 34, Margin = 6, SideMargin = 10, Radius = 10, Gradient = true, GradientAngle = 0, Background = "#CC0B1030", Background2 = "#CC3A0B45", BorderSize = 1, BorderColor = "#FF00E5FF", Foreground = "#FF9BF6FF", Font = "Cascadia Mono",
                    Start = [W("launcher"), W("title")], Center = [W("clock", w => w.Text = "HH:mm:ss")], End = [W("cpu"), W("ram"), .. status(), W("power")] },
                new() { Name = "Dock", Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 66, Margin = 10, Radius = 16, Padding = 10, Gradient = true, GradientAngle = 0, Background = "#CC0B1030", Background2 = "#CC3A0B45", BorderSize = 1.5, BorderColor = "#FFFF2BD6", Launch = LaunchFx.Giro,
                    Center = [Dock(46, w => w.IndicatorColor = "#FF00E5FF")] },
                new() { Name = "Reloj de escritorio", Edge = Edge.Flotante, Layer = LayerMode.Escritorio, Blur = false, X = 50, Y = 22, Thickness = 170, Background = "#00000000", Foreground = "#FF9BF6FF", Font = "Segoe UI Variable Display", Center = [W("clock", w => { w.Text = "HH:mm"; w.FontSize = 120; w.Bold = true; })] },
            ],
            _ => [],
        };
    }
}
