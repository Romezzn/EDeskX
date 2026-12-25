using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace EDeskX;

/// <summary>EDeskX.exe --selftest carpeta [Inferior|Izquierda|Superior|Derecha|Plantillas|Bandeja|Lanzador|Ventanas|VentanasB|Margenes|Detras|Avisos|Previas|Navegador|Pulsar|Iconos|Finalizar|Inteligente]: comprueba el dock con un cursor simulado, fuera de pantalla, y guarda una imagen de cada plantilla.</summary>
public static class SelfTest
{
    static async Task<PanelView> Host(Window w, PanelConfig p) { var v = new PanelView(p, true); w.Content = v; await Task.Delay(120); w.UpdateLayout(); return v; }
    static void Save(FrameworkElement e, string file, double scale = 1)
    {
        var b = new RenderTargetBitmap((int)(e.ActualWidth * scale), (int)(e.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(e);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(file); enc.Save(f);
    }
    public static async Task<int> Run(string dir, string part = "")
    {
        Directory.CreateDirectory(dir); var log = new List<string>(); int fails = 0;
        void Check(bool ok, string what) { if (!ok) fails++; log.Add((ok ? "OK    " : "FALLO ") + what); }
        if (part is "VentanaInvitada" or "VentanaClasica") { await SelfTestWindows.Guest(part == "VentanaClasica"); return 0; }
        if (part == "PreviasInvitado") { await SelfTestPreviews.Guest(); return 0; }
        if (part == "AvisosInvitado") { await SelfTestBadges.Guest(); return 0; }
        if (part is "FinalizarInvitado" or "FinalizarHijo") { await SelfTestKiller.Guest(dir, part == "FinalizarHijo"); return 0; }
        if (part == "SinPermiso")
        {
            // Lo lanza un proceso con menos permisos que la ventana (EDESKX_VENTANA), igual que EDeskX frente a un programa de administrador.
            var h = nint.Parse(Environment.GetEnvironmentVariable("EDESKX_VENTANA")!); async Task<bool> Is(Func<bool> f) { for (int i = 0; i < 40; i++) { if (f()) return true; await Task.Delay(25); } return false; }
            Console.WriteLine($"rechazada la orden normal: {!Native.ShowWindowAsync(h, 9)}"); Native.Restore(h); Console.WriteLine($"recuperar: {await Is(() => !Native.IsIconic(h))}"); Native.Minimize(h); Console.WriteLine($"esconder: {await Is(() => Native.IsIconic(h))}");
            WindowFx.Restore(h); Tracker.Activate(h); Console.WriteLine($"desde el dock: {await Is(() => !Native.IsIconic(h))}"); Native.Close(h); Console.WriteLine($"cerrar: {await Is(() => !Native.IsWindowVisible(h))}"); Console.Out.Flush(); return 0;
        }
        Manager.C = new Config();
        var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = -20000, Width = 1720, Height = 720, Background = Ui.Brush("#FF2A4365"), WindowStartupLocation = WindowStartupLocation.Manual };
        Native.CursorOverride = new POINT { X = -30000, Y = -30000 }; w.Show();
        var pins = Enumerable.Range(0, 9).Select(i => new Pin { Name = "App " + i, Target = "explorer.exe", Args = i.ToString() }).ToList();
        foreach (var edge in new[] { Edge.Inferior, Edge.Izquierda, Edge.Superior, Edge.Derecha }.Where(e => part == "" || part == e.ToString()))
            foreach (var len in Enum.GetValues<LengthMode>())
                foreach (var al in len == LengthMode.Completa ? [AlignMode.Centro] : Enum.GetValues<AlignMode>())
                {
                    var p = new PanelConfig { Edge = edge, Length = len, Align = al, Thickness = 66, Margin = 8, Center = [new WidgetConfig { Type = "apps", Pins = pins, ShowRunning = false }] };
                    var v = await Host(w, p); int good = 0; string bad = "";
                    Native.CursorOverride = At(v, v.Tiles[0]); v.Nudge(); await Task.Delay(60); Native.CursorOverride = new POINT { X = -30000, Y = -30000 }; await Task.Delay(500);
                    for (int i = 0; i < v.Tiles.Count; i += 2)
                    {
                        var t = v.Tiles[i]; var q = At(v, t); Native.CursorOverride = q; v.Nudge(); await Task.Delay(450);
                        var hit = VisualTreeHelper.HitTest(v, v.PointFromScreen(new Point(q.X, q.Y)))?.VisualHit as DependencyObject;
                        while (hit != null && hit is not Tile) hit = VisualTreeHelper.GetParent(hit);
                        if (hit == t && Math.Abs(t.Cur - p.HoverScale) < .05) good++; else bad += $" [{i}→{v.Tiles.IndexOf(hit as Tile)} x{t.Cur:0.00}]";
                        if (i == 4 && edge == Edge.Inferior && al == AlignMode.Centro && len == LengthMode.Ajustada) Save(v, Path.Combine(dir, "magnificar.png"));
                        Native.CursorOverride = new POINT { X = -30000, Y = -30000 }; await Task.Delay(420);
                    }
                    Check(bad == "", $"cursor sobre icono: {edge}/{len}/{al} {good}{bad}"); Check(v.Tiles.All(t => t.Cur == 1), $"vuelve a reposo: {edge}/{len}/{al}");
                }
        foreach (var edge in new[] { Edge.Inferior, Edge.Izquierda, Edge.Superior, Edge.Derecha }.Where(e => part == e.ToString()))
            foreach (var fx in Enum.GetValues<HoverFx>().Where(f => f != HoverFx.Ninguno))
            {
                var b = new WidgetConfig { Type = "launcher", DockStyle = true }; var p = new PanelConfig { Edge = edge, Length = LengthMode.Ajustada, Thickness = 66, Margin = 8, Hover = fx, Center = [b, new WidgetConfig { Type = "separator" }, new WidgetConfig { Type = "apps", Pins = pins, ShowRunning = false }] };
                async Task<(double own, double app, bool under)> On(int i)
                {
                    var v = await Host(w, p); var q = At(v, v.Tiles[i]); Native.CursorOverride = q; v.Nudge(); await Task.Delay(450);
                    var hit = VisualTreeHelper.HitTest(v, v.PointFromScreen(new Point(q.X, q.Y)))?.VisualHit as DependencyObject; while (hit != null && hit is not Tile) hit = VisualTreeHelper.GetParent(hit);
                    if (fx == HoverFx.Magnificar && edge == Edge.Inferior && b.Still) Save(v, Path.Combine(dir, $"quieto{i}.png")); Native.CursorOverride = new POINT { X = -30000, Y = -30000 }; return (Moved(v.Tiles[0]), Moved(v.Tiles[1]), hit == v.Tiles[i]);
                }
                static double Moved(Tile t) => Math.Abs(t.Scale.ScaleX - 1) + Math.Abs(t.Lift.X) + Math.Abs(t.Lift.Y) + t.Glow.Opacity + Math.Abs(t.Cur - 1);
                var on = await On(0); var near = await On(1); b.Still = false; var free = await On(0);
                Check(on.own == 0 && near.own == 0 && on.under, $"botón quieto: {edge}/{fx} ({on.own:0.00}, {near.own:0.00}, {on.under})"); Check(near.app > .1 && free.own > .1, $"los demás sí, y él si se le deja: {edge}/{fx} ({near.app:0.00}, {free.own:0.00})");
            }
        var mon = new Monitor(0, "t", new RECT { R = 1720, B = 720 }, true, 1);
        if (part is "" or "Plantillas")
        {
            // Fondo conocido para el cristal: el mismo degradado que se pone detrás.
            var pic = new Grid { Width = 1720, Height = 720, Background = Stripes() }; pic.Measure(new(1720, 720)); pic.Arrange(new(0, 0, 1720, 720)); var rb = new RenderTargetBitmap(1720, 720, 96, 96, PixelFormats.Pbgra32); rb.Render(pic); var px = new byte[1720 * 720 * 4]; rb.CopyPixels(px, 1720 * 4, 0); Glass.Picture = (mon.Bounds, px);
        }
        foreach (var n in Presets.Names.Where(_ => part is "" or "Plantillas"))
        {
            var c = new Config { Version = 2 }; Presets.Apply(c, n); Manager.C = c; var g = new Grid { Background = Stripes(), Width = 1720, Height = 720 }; w.Content = g; EditorWindow.Compose(g, c, mon, [mon]);
            await Task.Delay(n == "Liquid Glass" ? 2500 : 500); if (n == "Liquid Glass") Check(!Glass.Failed && Glass.Frames > 5, $"el cristal dibuja ({Glass.Frames} imágenes)"); Save(g, Path.Combine(dir, n + ".png")); File.WriteAllText(Path.Combine(dir, n + ".edeskx"), c.ToJson()); Check(Config.FromJson(c.ToJson()).ToJson() == c.ToJson(), "guardar y cargar: " + n);
        }
        if (part is "" or "Plantillas")
        {
            var c = new Config { Version = 2, Panels = [new() { Name = "Sensores", Edge = Edge.Flotante, Glass = true, Background = Presets.GlassTint, Thickness = 190, Radius = 30, Padding = 20, Shadow = 14, X = 50, Y = 50, Center = [.. new[] { "cpu", "ram", "battery", "volume" }.Select(t => new WidgetConfig { Type = t, Liquid = true })] }] };
            Manager.C = c; var g = new Grid { Background = Stripes(), Width = 1720, Height = 720 }; w.Content = g; EditorWindow.Compose(g, c, mon, [mon]); await Task.Delay(1500); Save(g, Path.Combine(dir, "Esferas.png")); Check(!Glass.Failed, "esferas de líquido");
        }
        if (part == "Pulsar")
            foreach (var edge in new[] { Edge.Inferior, Edge.Izquierda, Edge.Superior, Edge.Derecha })
            {
                var b = new WidgetConfig { Type = "launcher", Action = "nada", DockStyle = true, TileColor = "#66FFFFFF" }; Check(b.Press == LaunchFx.Gelatina, "gelatina de serie");
                var v = new PanelView(new PanelConfig { Edge = edge, Length = LengthMode.Ajustada, Thickness = 66, Margin = 8, Center = [b] }, false); w.Content = v; await Task.Delay(300); var t = v.Tiles[0]; bool tall = edge is Edge.Izquierda or Edge.Derecha;
                void Mouse(RoutedEvent e) => t.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Left) { RoutedEvent = e });
                (double flat, double wide) Now() => tall ? t.Jelly : (t.Jelly.Y, t.Jelly.X);
                Point Mid() => t.Face.TransformToAncestor(v).Transform(new(t.Face.ActualWidth / 2, t.Face.ActualHeight / 2));
                var home = Mid(); double off = 0, max = 0, min = 9; bool moved = false;
                Mouse(UIElement.MouseLeftButtonDownEvent); await Task.Delay(400); var held = Now(); off = Math.Max(off, (Mid() - home).Length); Save(v, Path.Combine(dir, $"pulsar-{edge}.png"), 2);
                Check(t.Held && Math.Abs(held.flat - .76) < .01 && held.wide > 1.1, $"hundido mientras se pulsa: {edge} ({held.flat:0.00}, {held.wide:0.00})");
                Mouse(UIElement.MouseLeftButtonUpEvent); var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 900) { await Task.Delay(10); var n = Now(); max = Math.Max(max, n.flat); min = Math.Min(min, n.wide); off = Math.Max(off, (Mid() - home).Length); moved |= t.Moved.Length > 0; }
                Check(max > 1.08 && min < .96, $"tiembla al soltar: {edge} ({max:0.00}, {min:0.00})"); Check(!moved && off < .01, $"no salta ni se mueve: {edge} ({off:0.000} px)"); Check(t.Jelly == (1, 1) && !t.Held, $"vuelve a su forma: {edge}");
                Mouse(UIElement.MouseLeftButtonDownEvent); await Task.Delay(150); t.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = UIElement.MouseLeaveEvent }); await Task.Delay(800); Check(t.Jelly == (1, 1) && !t.Held, $"si sales sin soltar, también vuelve: {edge}");
            }
        if (part == "Iconos")
        {
            // Con las ventanas que haya abiertas de verdad: solo se miran, no se tocan.
            Tracker.Refresh(); await Catalog.Load(); var blank = Path.GetFullPath(Path.Combine(dir, "vacio.exe")); File.WriteAllText(blank, "");
            static byte[] Px(BitmapSource b) { if (b == null) return []; var p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); return p; }
            void Out(BitmapSource b, string f) { if (b == null) return; var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var o = File.Create(Path.Combine(dir, f)); e.Save(o); }
            var none = Px(Icons.Get(blank)); Check(none.Length > 0, "icono genérico de referencia");
            foreach (var x in Tracker.Windows.GroupBy(x => x.Key).Select(g => g.First()))
            {
                var b = Icons.Get(x.Icon); var p = Px(b); var old = Px(Icons.Get(x.Exe)); Out(b, x.ExeName + ".png"); if (x.Store) Out(Icons.Get(x.Exe), x.ExeName + "-antes.png");
                Check(p.Length > 0 && !p.SequenceEqual(none), $"{x.ExeName} tiene icono (store={x.Store}, {x.Aumid}, solo con el exe: {(old.Length == 0 ? "nada" : old.SequenceEqual(none) ? "genérico" : "sí")})");
                if (x.Store) { var q = Catalog.FromWindow(x); Check(Tracker.Matches(q, x) && q.Target.StartsWith("shell:AppsFolder"), $"anclada sin depender de la versión: {q.Name} → {q.Target}"); }
            }
            Check(Px(Icons.Get("shell:AppsFolder\\No.Existe_x!App|" + Path.Combine(Environment.SystemDirectory, "notepad.exe"))).Length > 0, "si falta la ficha, se usa el programa");
        }
        if (part == "Margenes") await SelfTestBox.Margins(w, Check, (e, f) => Save(e, Path.Combine(dir, f), 1.5));
        if (part == "Avisos") await SelfTestBadges.Run(w, dir, Check, (e, f) => Save(e, Path.Combine(dir, f), 1.5));
        if (part == "Inteligente") await SelfTestBox.Smart(Check);
        if (part == "Finalizar") await SelfTestKiller.Run(w, dir, Check);
        if (part == "Previas") await SelfTestPreviews.Run(w, dir, Check);
        if (part == "Navegador") await SelfTestPreviews.Web(dir, Check);
        if (part == "Detras") await SelfTestBox.Behind(Check);
        if (part == "Bandeja") await SelfTestTray.Run(w, dir, Check, (e, f) => Save(e, Path.Combine(dir, f), 2));
        if (part is "Ventanas" or "VentanasB") await SelfTestWindows.Run(dir, part == "VentanasB", Check);
        if (part == "Lanzador")
        {
            var all = await Catalog.Load(); File.WriteAllLines(Path.Combine(dir, "apps.txt"), all.OrderBy(a => a.Folder).ThenBy(a => a.Group).ThenBy(a => a.Name).Select(a => $"{a.Folder} | {a.Group} | {a.Name} | {a.Exe}"));
            Check(Folders.Classify("Steam juego", "steam://rungameid/1", "", "Steam").folder == Folders.Games, "un juego de Steam va a Juegos");
            Check(Folders.Classify("Visual Studio 2022", "x", @"C:\VS\devenv.exe", @"Visual Studio 2022\Tools") == (Folders.Dev, "Visual Studio"), "la versión se quita del nombre de la subcarpeta");
            Check(Folders.Skip("Uninstall aMule", @"C:\a\Uninstall.exe") && !Folders.Skip("Display Driver Uninstaller", @"C:\d\Display Driver Uninstaller.exe"), "desinstaladores fuera, programas dentro");
            Check(all.All(a => a.Folder != ""), $"las {all.Count} apps tienen carpeta; sin clasificar: {all.Count(a => a.Folder == Folders.Other)}");
            foreach (var m in Enum.GetValues<LauncherMode>())
            {
                Manager.C = new Config { Launcher = m };
                foreach (var (v, g, q) in new[] { ("", "", ""), (Folders.Dev, "", ""), (Folders.Dev, "Python", ""), (Folders.Games, "", ""), ("*", "", ""), ("", "", "pyth"), ("", "", "cámara"), ("", "", "zzqq") })
                {
                    if (m == LauncherMode.Compacto && v + q is not ("" or Folders.Games)) continue;
                    var l = await LauncherWindow.Test(v, g, q); await Task.Delay(v + q == "" ? 2500 : 700); var c = (FrameworkElement)l.Content; string id = $"{m} {(v == "*" ? "Todas" : v == "" && q == "" ? "Inicio" : v)} {g}{q}".Trim();
                    Save(c, Path.Combine(dir, $"lanzador {id}.png"), m == LauncherMode.Compacto ? 1 : .5);
                    Check(q == "zzqq" ? l.Count == 0 : l.Count > 0, $"{id}: {l.Count} elementos"); if (q == "pyth") Check(l.Names != "" && l.Count >= 10, "buscar encuentra también los manuales"); if (q == "cámara") Check(l.Names.Contains("Cámara"), "buscar con acentos"); l.Close();
                }
            }
        }
        w.Close(); File.WriteAllLines(Path.Combine(dir, $"resultado{part}.txt"), log); return fails;
    }
    static Brush Stripes()
    {
        var d = new DrawingGroup(); d.Children.Add(new GeometryDrawing(new LinearGradientBrush(Ui.Col("#FF2B6CB0"), Ui.Col("#FF6B46C1"), 45), null, new RectangleGeometry(new(0, 0, 1720, 720))));
        for (int i = 0; i < 40; i++) d.Children.Add(new GeometryDrawing(Ui.Brush(new[] { "#FFFFC857", "#FFFFFFFF", "#FFE84855", "#FF0B1026" }[i % 4]), null, new EllipseGeometry(new Point(i * 397 % 1720, i * 211 % 720), 26 + i % 5 * 9, 26 + i % 5 * 9)));
        d.ClipGeometry = new RectangleGeometry(new(0, 0, 1720, 720)); return new DrawingBrush(d);
    }
    static POINT At(PanelView v, Tile t) { var o = v.PointToScreen(t.TransformToAncestor(v).Transform(new Point(t.ActualWidth / 2, t.ActualHeight / 2))); return new POINT { X = (int)o.X, Y = (int)o.Y }; }
}
