using System.Text.Json;
using System.Text.Json.Serialization;
namespace EDeskX;

public enum Edge { Superior, Inferior, Izquierda, Derecha, Flotante }
public enum LengthMode { Completa, Ajustada }
public enum AlignMode { Inicio, Centro, Fin }
public enum HideMode { Nunca, Siempre, Inteligente }
public enum LayerMode { Encima, Escritorio }
public enum HoverFx { Magnificar, Ola, Zoom, Elevar, Brillo, Ninguno }
public enum LaunchFx { Rebote, Pulso, Giro, Ninguno, Gelatina }
public enum EntryFx { Deslizar, Fundido, Ninguno }
/// <summary>Aviso sobre el icono: con número, solo un punto, o nada.</summary>
public enum BadgeStyle { Numero, Punto, Ninguno }
public enum Corner { ArribaDerecha, ArribaIzquierda, AbajoDerecha, AbajoIzquierda }
public enum IndicatorStyle { Punto, Linea, Ninguno }
/// <summary>Cómo se esconde y se recupera una ventana.</summary>
public enum HideFx { Genio, Encoger, Ninguno }
public enum ShowFx { Crecer, Genio, Ninguno }
public enum LauncherMode { PantallaCompleta, Compacto }

public enum Kind { Auto, Color, Font, Monitor, File, Pins, Action, Tray, Box, Muted }

/// <summary>Describe cómo aparece una propiedad en el editor. El inspector se genera a partir de esto.</summary>
[AttributeUsage(AttributeTargets.Property)]
public class PAttribute(string label, string group, double min = 0, double max = 100) : Attribute
{
    public string Label => label; public string Group => group; public double Min => min; public double Max => max;
    public Kind Kind { get; set; }
    public string Types { get; set; }       // solo para estos tipos de widget
    public string Edges { get; set; }       // "flotante" | "borde"
}

public class Pin
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
    public string Args { get; set; } = "";
    public string Icon { get; set; } = "";
    public string Exe { get; set; } = "";
    public string Aumid { get; set; } = "";
    // Solo para el lanzador: carpeta y subcarpeta en las que cae.
    [JsonIgnore] public string Folder { get; set; } = "";
    [JsonIgnore] public string Group { get; set; } = "";
}

public class WidgetConfig
{
    const string Btn = "launcher,command,power,taskview,desktop,quick,notif,peek,search,editor";
    const string Txt = "launcher,command,power,taskview,desktop,quick,notif,peek,search,editor,clock,text,title,cpu,ram,battery,volume,network,media";
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "text";

    [P("Texto / formato", "Contenido", Types = Btn + ",clock,text")] public string Text { get; set; } = "";
    [P("Icono (carácter Segoe Fluent)", "Contenido", Types = Btn)] public string Glyph { get; set; } = "";
    [P("Imagen propia", "Contenido", Kind = Kind.File, Types = Btn)] public string Image { get; set; } = "";
    [P("Al hacer clic", "Contenido", Kind = Kind.Action, Types = Btn + ",clock,text")] public string Action { get; set; } = "";
    [P("Programa, archivo o URL", "Contenido", Kind = Kind.File, Types = "command")] public string Command { get; set; } = "";
    [P("Argumentos", "Contenido", Types = "command")] public string Args { get; set; } = "";
    [P("Mostrar icono", "Contenido", Types = "cpu,ram,battery,volume,network")] public bool ShowIcon { get; set; } = true;
    [P("Mostrar valor", "Contenido", Types = "cpu,ram,battery,volume,network")] public bool ShowValue { get; set; } = true;
    [P("Ancho máximo", "Contenido", 50, 1200, Types = "title")] public double MaxWidth { get; set; } = 420;
    [P("Tamaño", "Contenido", 1, 600, Types = "spacer,separator")] public double Size { get; set; } = 16;

    [P("Aplicaciones ancladas", "Aplicaciones", Kind = Kind.Pins, Types = "apps")] public List<Pin> Pins { get; set; } = [];
    [P("Todos a la vista, sin flecha", "Bandeja", Types = "tray")] public bool TrayAll { get; set; }
    [P("Siempre a la vista", "Bandeja", Kind = Kind.Tray, Types = "tray")] public List<string> TrayShown { get; set; }   // null = lo mismo que en Windows
    [P("Mostrar apps abiertas", "Aplicaciones", Types = "apps")] public bool ShowRunning { get; set; } = true;
    [P("Solo las de esta pantalla", "Aplicaciones", Types = "apps")] public bool OnlyThisMonitor { get; set; }
    [P("Nombre al pasar el ratón", "Aplicaciones", Types = "apps,tray," + Btn)] public bool Tooltips { get; set; } = true;
    [P("Indicador de app abierta", "Aplicaciones", Types = "apps")] public IndicatorStyle Indicator { get; set; } = IndicatorStyle.Punto;
    [P("Color del indicador", "Aplicaciones", Kind = Kind.Color, Types = "apps")] public string IndicatorColor { get; set; } = "#FFFFFFFF";

    [P("Aviso en los iconos", "Avisos", Types = "apps")] public BadgeStyle Badge { get; set; } = BadgeStyle.Numero;
    [P("Contar las notificaciones de Windows", "Avisos", Types = "apps")] public bool BadgeCount { get; set; } = true;
    [P("Leer su texto y enseñarlo al pasar el ratón", "Avisos", Types = "apps")] public bool BadgeText { get; set; }
    [P("Dar un salto cuando llega uno", "Avisos", Types = "apps")] public bool BadgeJump { get; set; } = true;
    [P("Color", "Avisos", Kind = Kind.Color, Types = "apps")] public string BadgeColor { get; set; } = "#FFFF3B30";
    [P("Tamaño (% del icono)", "Avisos", 15, 70, Types = "apps")] public double BadgeSize { get; set; } = 38;
    [P("Esquina", "Avisos", Types = "apps")] public Corner BadgeCorner { get; set; } = Corner.ArribaDerecha;
    [P("Aplicaciones que avisan", "Avisos", Kind = Kind.Muted, Types = "apps")] public List<string> Muted { get; set; } = [];

    [P("Enseñar las ventanas al pasar el ratón", "Vistas previas", Types = "apps")] public bool Previews { get; set; } = true;
    [P("Separar las pestañas del navegador", "Vistas previas", Types = "apps")] public bool PreviewTabs { get; set; } = true;
    [P("Solo iconos si hay más de", "Vistas previas", 1, 12, Types = "apps")] public double PreviewMax { get; set; } = 6;
    [P("Altura de cada vista", "Vistas previas", 80, 300, Types = "apps")] public double PreviewSize { get; set; } = 140;
    [P("Espera antes de salir (ms)", "Vistas previas", 0, 1500, Types = "apps")] public double PreviewDelay { get; set; } = 350;

    [P("Comportarse como icono del dock", "Iconos", Types = Btn)] public bool DockStyle { get; set; }
    [P("Quieto al pasar el ratón", "Iconos", Types = Btn)] public bool Still { get; set; } = true;
    [P("Efecto al pulsarlo", "Iconos", Types = Btn)] public LaunchFx Press { get; set; } = LaunchFx.Gelatina;
    [P("Tamaño de icono", "Iconos", 12, 160, Types = "apps,tray," + Btn)] public double IconSize { get; set; } = 48;
    [P("Separación entre iconos", "Iconos", 0, 60, Types = "apps,tray," + Btn)] public double Gap { get; set; } = 8;
    [P("Fondo de cada icono", "Iconos", Kind = Kind.Color, Types = "apps," + Btn)] public string TileColor { get; set; } = "#00000000";
    [P("Margen interior del icono", "Iconos", 0, 40, Types = "apps," + Btn)] public double TilePadding { get; set; }
    [P("Redondeo del icono", "Iconos", 0, 80, Types = "apps," + Btn)] public double TileRadius { get; set; } = 12;

    [P("Mostrar como nivel líquido", "Líquido", Types = "cpu,ram,battery,volume")] public bool Liquid { get; set; }
    [P("Color de la superficie", "Líquido", Kind = Kind.Color, Types = "cpu,ram,battery,volume")] public string LiquidTop { get; set; } = "";
    [P("Color del fondo", "Líquido", Kind = Kind.Color, Types = "cpu,ram,battery,volume")] public string LiquidDeep { get; set; } = "";

    [P("margin", "Márgenes", -60, 600, Kind = Kind.Box)] public Sides Outer { get; set; }
    [P("padding", "Márgenes", 0, 400, Kind = Kind.Box, Types = Txt)] public Sides Inner { get { Settle(false); return inner.Value; } set => inner = value; }
    Sides? inner;
    // Diseños de antes de que hubiera un valor por lado. Se convierten al leerlos y ya no se guardan.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? PadX { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? PadY { get; set; }
    public void Settle(bool vertical) { double x = PadX ?? 8, y = PadY ?? 2; inner ??= vertical ? new(x, 0, x, 0) : new(y, x, y, x); PadX = PadY = null; }

    [P("Color (vacío = el del panel)", "Estilo", Kind = Kind.Color, Types = Txt + ",separator")] public string Color { get; set; } = "";
    [P("Fondo", "Estilo", Kind = Kind.Color, Types = Txt)] public string Background { get; set; } = "#00000000";
    [P("Tamaño de letra (0 = el del panel)", "Estilo", 0, 200, Types = Txt)] public double FontSize { get; set; }
    [P("Negrita", "Estilo", Types = Txt)] public bool Bold { get; set; }
    [P("Grosor del borde", "Estilo", 0, 10, Types = Txt)] public double BorderSize { get; set; }
    [P("Color del borde", "Estilo", Kind = Kind.Color, Types = Txt)] public string BorderColor { get; set; } = "#60FFFFFF";
    [P("Redondeo", "Estilo", 0, 60, Types = Txt)] public double Radius { get; set; } = 6;
}

public class PanelConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [P("Nombre", "General")] public string Name { get; set; } = "Panel";
    [P("Visible", "General")] public bool Enabled { get; set; } = true;

    [P("Posición", "Disposición")] public Edge Edge { get; set; } = Edge.Superior;
    [P("Pantalla", "Disposición", Kind = Kind.Monitor)] public string Monitor { get; set; } = "Principal";
    [P("Longitud", "Disposición", Edges = "borde")] public LengthMode Length { get; set; } = LengthMode.Completa;
    [P("Alineación", "Disposición", Edges = "borde")] public AlignMode Align { get; set; } = AlignMode.Centro;
    [P("Horizontal X (%)", "Disposición", 0, 100, Edges = "flotante")] public double X { get; set; } = 50;
    [P("Vertical Y (%)", "Disposición", 0, 100, Edges = "flotante")] public double Y { get; set; } = 30;
    [P("En vertical", "Disposición", Edges = "flotante")] public bool Vertical { get; set; }
    [P("Grosor", "Disposición", 16, 260)] public double Thickness { get; set; } = 32;

    [P("margin", "Márgenes", 0, 2000, Kind = Kind.Box)] public Sides Outer { get { Settle(); return outer.Value; } set => outer = value; }
    [P("padding", "Márgenes", 0, 600, Kind = Kind.Box)] public Sides Inner { get { Settle(); return inner.Value; } set => inner = value; }
    [P("Espacio entre widgets (gap)", "Márgenes", 0, 60)] public double Spacing { get; set; } = 2;
    Sides? outer, inner;
    // Diseños de antes de que hubiera un valor por lado (y forma corta para las plantillas). Se convierten al leerlos y ya no se guardan.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Margin { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? SideMargin { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? Padding { get; set; }
    void Settle()
    {
        if (outer == null) { double s = SideMargin ?? 0; outer = Edge == Edge.Flotante ? default : Sides.From(Edge, Margin ?? 0, 0, s, s); }
        if (inner == null) { double p = Padding ?? 8; inner = IsVertical ? new(p, 0, p, 0) : new(0, p, 0, p); }
        Margin = SideMargin = Padding = null;
    }
    /// <summary>Lo normaliza todo, widgets incluidos.</summary>
    public void SettleAll() { Settle(); foreach (var w in Zones.SelectMany(z => z)) w.Settle(IsVertical); }
    /// <summary>Último borde en el que estuvo, mientras es flotante: así los márgenes vuelven a su sitio.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Edge? LastEdge { get; set; }
    /// <summary>Lleva el panel a otro borde girando sus márgenes con él.</summary>
    public void MoveTo(Edge e, bool? vertical = null)
    {
        SettleAll(); bool was = IsVertical; var from = Edge == Edge.Flotante ? LastEdge ?? e : Edge;
        if (e == Edge.Flotante) LastEdge = from == Edge.Flotante ? null : from; else { Outer = Outer.Moved(from, e); LastEdge = null; }
        Edge = e; if (vertical is { } v) Vertical = v; if (IsVertical == was) return;
        Inner = Inner.Turned; foreach (var w in Zones.SelectMany(z => z)) { w.Inner = w.Inner.Turned; w.Outer = w.Outer.Turned; }
    }
    /// <summary>Margen del lado del borde de la pantalla, y grosor total con los dos márgenes.</summary>
    [JsonIgnore] public double Near => Outer.Near(Edge);
    [JsonIgnore] public double Depth => Thickness + (Edge == Edge.Flotante ? 0 : Near + Outer.Near(Sides.Opposite(Edge)));
    /// <summary>Grosor que queda para los widgets.</summary>
    [JsonIgnore] public double Room => Math.Max(6, Thickness - (IsVertical ? Inner.Left + Inner.Right : Inner.Top + Inner.Bottom));

    [P("Fondo", "Aspecto", Kind = Kind.Color)] public string Background { get; set; } = "#B0202028";
    [P("Degradado", "Aspecto")] public bool Gradient { get; set; }
    [P("Segundo color", "Aspecto", Kind = Kind.Color)] public string Background2 { get; set; } = "#B0503080";
    [P("Ángulo del degradado", "Aspecto", 0, 360)] public double GradientAngle { get; set; } = 90;
    [P("Desenfocar lo de detrás", "Aspecto")] public bool Blur { get; set; } = true;
    [P("Redondeo de esquinas", "Aspecto", 0, 130)] public double Radius { get; set; }
    [P("Grosor del borde", "Aspecto", 0, 10)] public double BorderSize { get; set; }
    [P("Color del borde", "Aspecto", Kind = Kind.Color)] public string BorderColor { get; set; } = "#40FFFFFF";
    [P("Sombra", "Aspecto", 0, 60)] public double Shadow { get; set; }

    [P("Usar cristal líquido (el fondo hace de tinte)", "Cristal líquido")] public bool Glass { get; set; }
    [P("Desenfoque", "Cristal líquido", 0, 30)] public double GlassBlur { get; set; } = 2.5;
    [P("Oscurecer lo claro, para leer el texto (%)", "Cristal líquido", 0, 100)] public double GlassDim { get; set; } = 30;
    [P("Refracción de los bordes", "Cristal líquido", 0, 2.5)] public double Refraction { get; set; } = 1;
    [P("Corrientes (0 = quieto, gasta menos)", "Cristal líquido", 0, 3)] public double GlassFlow { get; set; } = 1;

    [P("Color del texto", "Texto", Kind = Kind.Color)] public string Foreground { get; set; } = "#FFFFFFFF";
    [P("Fuente", "Texto", Kind = Kind.Font)] public string Font { get; set; } = "Segoe UI Variable Text";
    [P("Tamaño de letra", "Texto", 7, 72)] public double FontSize { get; set; } = 13;

    [P("Efecto al pasar el ratón", "Animaciones")] public HoverFx Hover { get; set; } = HoverFx.Magnificar;
    [P("Intensidad", "Animaciones", 1, 3)] public double HoverScale { get; set; } = 1.6;
    [P("Alcance (nº de iconos)", "Animaciones", 1, 8)] public double HoverRange { get; set; } = 2.6;
    [P("Velocidad", "Animaciones", 2, 40)] public double Speed { get; set; } = 18;
    [P("Efecto al abrir una app", "Animaciones")] public LaunchFx Launch { get; set; } = LaunchFx.Rebote;
    [P("Entrada del panel", "Animaciones")] public EntryFx Entry { get; set; } = EntryFx.Deslizar;

    [P("Ocultar automáticamente", "Comportamiento", Edges = "borde")] public HideMode AutoHide { get; set; } = HideMode.Nunca;
    [P("Reservar espacio (las ventanas no lo tapan)", "Comportamiento", Edges = "borde")] public bool Reserve { get; set; } = true;
    [P("Capa", "Comportamiento")] public LayerMode Layer { get; set; } = LayerMode.Encima;

    public List<WidgetConfig> Start { get; set; } = [];
    public List<WidgetConfig> Center { get; set; } = [];
    public List<WidgetConfig> End { get; set; } = [];

    [JsonIgnore] public bool IsVertical => Edge is Edge.Izquierda or Edge.Derecha || (Edge == Edge.Flotante && Vertical);
    [JsonIgnore] public bool Fit => Edge == Edge.Flotante || Length == LengthMode.Ajustada;
    [JsonIgnore] public List<WidgetConfig>[] Zones => [Start, Center, End];
}

public class Config
{
    [P("Ocultar la barra de tareas de Windows", "Escritorio")] public bool HideTaskbar { get; set; } = true;
    [P("Ocultar los iconos del escritorio", "Escritorio")] public bool HideDesktopIcons { get; set; }
    [P("Ocultar paneles con apps a pantalla completa", "Escritorio")] public bool HideOnFullscreen { get; set; } = true;
    [P("Formato", "Lanzador de apps")] public LauncherMode Launcher { get; set; } = LauncherMode.PantallaCompleta;
    [P("Fondo", "Lanzador de apps", Kind = Kind.Color)] public string LauncherBackground { get; set; } = "#D8101018";
    [P("Color del texto", "Lanzador de apps", Kind = Kind.Color)] public string LauncherForeground { get; set; } = "#FFFFFFFF";
    [P("Tamaño de icono", "Lanzador de apps", 24, 128)] public double LauncherIcon { get; set; } = 64;
    [P("Cristal líquido (el fondo hace de tinte)", "Lanzador de apps")] public bool LauncherGlass { get; set; }
    [P("Imágenes por segundo", "Cristal líquido", 5, 60)] public double GlassFps { get; set; } = 30;
    [P("Al esconder y recuperar una ventana", "Animaciones de ventanas")] public HideFx HideFx { get; set; } = HideFx.Genio;
    [P("Al abrir una ventana", "Animaciones de ventanas")] public ShowFx ShowFx { get; set; } = ShowFx.Crecer;
    [P("Duración (milisegundos)", "Animaciones de ventanas", 150, 1200)] public double WindowMs { get; set; } = 420;
    public bool Active { get; set; }
    /// <summary>Ya se ofreció una vez el permiso para contar notificaciones; a partir de ahí, solo desde el editor.</summary>
    public bool AskedNotices { get; set; }
    public int Version { get; set; }
    public List<PanelConfig> Panels { get; set; } = [];

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    // Fuera de AppData a propósito: así la ruta es la misma se lance como se lance.
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".edeskx");
    static string FilePath => Path.Combine(Dir, "config.json");

    public string ToJson() => JsonSerializer.Serialize(this, Opt);
    public static Config FromJson(string s)
    {
        var c = JsonSerializer.Deserialize<Config>(s, Opt) ?? new Config();
        c.Panels ??= [];
        foreach (var p in c.Panels) { p.Start ??= []; p.Center ??= []; p.End ??= []; foreach (var w in p.Zones.SelectMany(z => z)) { w.Pins ??= []; w.Muted ??= []; } p.SettleAll(); }
        if (c.Version < 2)
        {
            // Desde la versión 2 la bandeja está integrada y ocupa el sitio del botón que mostraba la de Windows.
            foreach (var w in c.Panels.SelectMany(p => p.Zones).SelectMany(z => z).Where(w => w.Type == "peek" && !w.DockStyle)) { w.Type = "tray"; w.IconSize = 16; w.Gap = 8; }
            c.Version = 2;
        }
        return c;
    }
    public static T Clone<T>(T o) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(o, Opt), Opt);

    public void Save()
    {
        Directory.CreateDirectory(Dir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, ToJson());
        File.Move(tmp, FilePath, true);
    }
    /// <summary>Consulta rápida para el arranque, sin cargar todo el diseño.</summary>
    public static bool IsActive() { try { return System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(FilePath), "\"Active\":\\s*true"); } catch { return false; } }
    public static Config Load()
    {
        try { if (File.Exists(FilePath)) return FromJson(File.ReadAllText(FilePath)); }
        catch (Exception e)
        {
            Log.Write("Configuración dañada: " + e.Message);
            try { File.Copy(FilePath, FilePath + ".danada", true); } catch { }
        }
        var c = new Config { Version = 2 }; Presets.Apply(c, Presets.Names[0]); return c;
    }
}

public static class Log
{
    public static void Write(object o)
    {
        try { Directory.CreateDirectory(Config.Dir); File.AppendAllText(Path.Combine(Config.Dir, "log.txt"), $"{DateTime.Now:s} {o}\n"); } catch { }
    }
}
