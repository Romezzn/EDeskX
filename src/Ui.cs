using System.Windows.Media.Animation;
namespace EDeskX;

public static class Ui
{
    public static readonly FontFamily Glyphs = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static Color Col(string s, Color fallback = default)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        try { return (Color)ColorConverter.ConvertFromString(s); } catch { return fallback; }
    }
    public static SolidColorBrush Brush(string s, Color fallback = default) { var b = new SolidColorBrush(Col(s, fallback)); b.Freeze(); return b; }
    public static FontFamily Font(string s) { try { return new FontFamily(string.IsNullOrWhiteSpace(s) ? "Segoe UI" : s); } catch { return new FontFamily("Segoe UI"); } }
    public static DoubleAnimation To(double v, double ms, IEasingFunction e = null) => new(v, TimeSpan.FromMilliseconds(ms)) { EasingFunction = e ?? new CubicEase { EasingMode = EasingMode.EaseOut } };
    public static MenuItem Item(string t, Action a, bool enabled = true) { var m = new MenuItem { Header = new TextBlock { Text = t }, IsEnabled = enabled }; m.Click += (_, _) => a(); return m; }

    static ResourceDictionary fluent;
    /// <summary>En las pruebas, recibe el menú en vez de abrirlo en pantalla.</summary>
    internal static Action<ContextMenu> Catch;
    /// <summary>Los paneles no toman el foco, así que el menú debe activarse para poder cerrarse al pulsar fuera.</summary>
    public static void Open(ContextMenu m, UIElement target)
    {
        if (Catch != null) { Catch(m); return; }
        m.PlacementTarget = target;
        m.Resources.MergedDictionaries.Add(fluent ??= new() { Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Themes/Fluent.Dark.xaml") });
        // Si la ventana ya está activa no hay que quitarle el foco: el menú se cerraría nada más abrirse.
        bool active = PresentationSource.FromVisual(target) is System.Windows.Interop.HwndSource o && o.Handle == Native.GetForegroundWindow();
        m.Opened += (_, _) => { if (!active && PresentationSource.FromVisual(m) is System.Windows.Interop.HwndSource s) Native.SetForegroundWindow(s.Handle); };
        m.IsOpen = true;
    }
}

public record WidgetDef(string Type, string Name, string Glyph, Func<WidgetConfig> Make = null);
public static class Widgets
{
    public static readonly WidgetDef[] All =
    [
        new("apps", "Aplicaciones (dock)", "\uE71D"), new("launcher", "Lanzador de apps", "\uF0E2"), new("title", "Ventana activa", "\uE737"),
        new("clock", "Reloj y fecha", "\uE823"), new("cpu", "Procesador", "\uE950"), new("ram", "Memoria", "\uE964"),
        new("battery", "Batería", "\uE83F"), new("volume", "Volumen", "\uE767"), new("network", "Red", "\uE701"),
        new("media", "Controles multimedia", "\uE768"), new("quick", "Ajustes rápidos", "\uE9E9"), new("notif", "Notificaciones", "\uEA8F"),
        new("tray", "Iconos de la bandeja", "\uE75B"), new("peek", "Ver barra de Windows", "\uE70E"), new("search", "Buscar en Windows", "\uE721"), new("taskview", "Vista de tareas", "\uE7C4"),
        new("desktop", "Mostrar escritorio", "\uE7F4"), new("power", "Energía", "\uE7E8"), new("editor", "Abrir el editor", "\uE70F"),
        new("command", "Botón propio", "\uE756"), new("text", "Texto", "\uE8D2"), new("separator", "Separador", "\uE746"), new("spacer", "Espacio", "\uE799"),
    ];
    public static readonly (string id, string name)[] Actions =
    [
        ("", "Lo normal del widget"), ("launcher", "Abrir el lanzador"), ("winstart", "Menú Inicio de Windows"), ("search", "Buscar en Windows"),
        ("quick", "Ajustes rápidos"), ("notif", "Notificaciones y calendario"), ("taskview", "Vista de tareas"), ("desktop", "Mostrar escritorio"),
        ("prevdesk", "Escritorio virtual anterior"), ("nextdesk", "Escritorio virtual siguiente"), ("peek", "Ver la barra de Windows un momento"), ("power", "Menú de energía"),
        ("lock", "Bloquear"), ("settings", "Configuración de Windows"), ("editor", "Abrir el editor de EDeskX"),
    ];
    public static WidgetDef Def(string t) => All.FirstOrDefault(d => d.Type == t) ?? new(t, t, "\uE9CE");
    public static WidgetConfig New(string type)
    {
        var w = new WidgetConfig { Type = type };
        if (type == "clock") w.Text = "ddd d MMM  HH:mm";
        if (type == "tray") w.IconSize = 16;
        if (type == "text") w.Text = "Texto";
        if (type == "apps") w.Pins = Catalog.TaskbarPins();
        return w;
    }

    public static void Do(string a, UIElement from)
    {
        const byte Win = 0x5B, Ctrl = 0x11;
        switch (a)
        {
            case "launcher": LauncherWindow.Toggle(); break;
            case "winstart": Native.Keys(Win); break;
            case "search": Native.Keys(Win, 0x53); break;
            case "quick": Native.Keys(Win, 0x41); break;
            case "notif": Native.Keys(Win, 0x4E); break;
            case "taskview": Native.Keys(Win, 0x09); break;
            case "desktop": Native.Keys(Win, 0x44); break;
            case "prevdesk": Native.Keys(Ctrl, Win, 0x25); break;
            case "nextdesk": Native.Keys(Ctrl, Win, 0x27); break;
            case "peek": ShellGuard.Peek(); break;
            case "lock": Native.LockWorkStation(); break;
            case "settings": Catalog.Launch("ms-settings:"); break;
            case "editor": Manager.OpenEditor(); break;
            case "power":
                var m = new ContextMenu();
                m.Items.Add(Ui.Item("Configuración de Windows", () => Do("settings", from)));
                m.Items.Add(Ui.Item("Administrador de tareas", () => Catalog.Launch("taskmgr.exe")));
                m.Items.Add(new Separator());
                m.Items.Add(Ui.Item("Bloquear", () => Native.LockWorkStation()));
                m.Items.Add(Ui.Item("Suspender", () => Catalog.Launch("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0")));
                m.Items.Add(Ui.Item("Cerrar sesión…", () => Ask("¿Cerrar la sesión?", "/l")));
                m.Items.Add(Ui.Item("Reiniciar…", () => Ask("¿Reiniciar el equipo?", "/r /t 0")));
                m.Items.Add(Ui.Item("Apagar…", () => Ask("¿Apagar el equipo?", "/s /t 0")));
                Ui.Open(m, from); break;
        }
    }
    static void Ask(string q, string args)
    {
        if (MessageBox.Show(q + "\nGuarda antes tu trabajo.", "EDeskX", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
            Catalog.Launch("shutdown.exe", args);
    }
}
