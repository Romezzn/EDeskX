using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace EDeskX;

/// <summary>--selftest carpeta Avisos: una ventana de otro proceso, fuera de la pantalla, pide atención de verdad; el resto se simula.</summary>
static class SelfTestBadges
{
    [StructLayout(LayoutKind.Sequential)] struct FLASH { public int cb; public IntPtr h; public int f, n, t; }
    [DllImport("user32")] static extern bool FlashWindowEx(ref FLASH f);
    public static async Task Guest()
    {
        var w = new Window { Title = "Mensajes", Left = -21000, Top = -21000, Width = 300, Height = 200, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual }; var h = new WindowInteropHelper(w).EnsureHandle(); Native.AddExStyle(h, 0x08000000 | 0x40000); w.Show(); Console.WriteLine(h); Console.Out.Flush();
        while (await Task.Run(Console.In.ReadLine) is { } s) { if (s == "llama") { var f = new FLASH { cb = Marshal.SizeOf<FLASH>(), h = h, f = 2, n = 2 }; FlashWindowEx(ref f); } else if (s.StartsWith("titulo ")) w.Title = s[7..]; }
    }
    public static async Task Run(Window w, string dir, Action<bool, string> check, Action<FrameworkElement, string> save)
    {
        Badges.Frozen = true;
        // ---- Lector de Windows ----
        Access a = 0; try { a = await Task.Run(Toasts.Status); check(true, $"Windows contesta por el permiso: {a}"); } catch (Exception e) { check(false, "permiso: " + e.Message); }
        try { var l = await Task.Run(() => Toasts.List(false)); check(a != Access.Allowed || l != null, $"lectura con permiso {a}: {(l == null ? "sin respuesta" : l.Count + " notificaciones de " + l.Select(n => n.Aumid).Distinct().Count() + " aplicaciones: " + string.Join(", ", l.Select(n => n.App).Distinct()))}"); } catch (Exception e) { check(a != Access.Allowed, $"lectura con permiso {a}: {e.Message}"); }
        // ---- Título ----
        check(new[] { ("(3) WhatsApp", 3), ("[12] Correo", 12), ("(99+) Chat", 99), ("Informe (2)", 0), ("(borrador) a", 0), ("2 pestañas", 0), ("(4)", 0) }.All(t => Badges.InTitle(t.Item1) == t.Item2), "número en el título");
        // ---- Una ventana ajena de verdad ----
        var src = new HwndSource(new HwndSourceParameters("EDeskX prueba avisos") { WindowStyle = 0, ExtendedWindowStyle = 0x80, Width = 0, Height = 0 }); src.AddHook((IntPtr h, int m, IntPtr x, IntPtr y, ref bool z) => { Badges.Hook(m, x, y); return 0; }); Badges.Start(src.Handle);
        var exe = Path.Combine(AppContext.BaseDirectory, "EDeskXInvitado.exe"); File.Copy(Environment.ProcessPath, exe, true); var si = new ProcessStartInfo(exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false }; foreach (var x in new[] { "--selftest", dir, "AvisosInvitado" }) si.ArgumentList.Add(x);
        using var p = Process.Start(si);
        try
        {
            var h = nint.Parse(await p.StandardOutput.ReadLineAsync()); await Task.Delay(300); Tracker.Refresh();
            var app = new WidgetConfig { Type = "apps", ShowRunning = false, Pins = [new Pin { Name = "Mensajes", Target = exe, Exe = exe }, new Pin { Name = "Correo", Target = "explorer.exe", Aumid = "Correo.App!App" }, new Pin { Name = "Otra", Target = "notepad.exe", Exe = "notepad.exe" }] };
            var pc = new PanelConfig { Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 76, Margin = 10, Radius = 26, Center = [app] }; PanelView v = null; async Task Show() { v = new PanelView(pc, true); w.Content = v; await Task.Delay(250); w.UpdateLayout(); }
            await Show(); string Labels() => string.Join(",", v.Tiles.Select(t => t.Badge.Visibility != Visibility.Visible ? "-" : t.BadgeLabel == "" ? "punto" : t.BadgeLabel)); async Task<bool> Until(string want, int ms = 2500) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { if (Labels() == want) return true; await Task.Delay(20); } return false; }
            check(Labels() == "-,-,-", "sin avisos, nada"); p.StandardInput.WriteLine("llama"); check(await Until("punto,-,-"), $"una ventana que parpadea pone el punto ({Labels()})"); save(v, "punto.png");
            p.StandardInput.WriteLine("titulo (7) Mensajes"); await Task.Delay(200); Tracker.Refresh(); check(await Until("7,-,-"), $"y el número de su título ({Labels()})");
            // ---- Notificaciones ----
            Badges.Set([new(1, "Correo.App!App", "Ana: Hola"), new(2, "correo.app!app", "Luis: Reunión"), new(3, exe, ""), new(4, "Desconocida", "")]); check(await Until("7,2,-"), $"las notificaciones van a su icono ({Labels()})");
            Badges.Set([.. Enumerable.Range(10, 120).Select(i => new Notice((uint)i, "Correo.App!App", ""))]); check(await Until("7,99+,-"), $"más de 99 ({Labels()})"); await Task.Delay(500); save(v, "numeros.png");
            app.Muted = [Badges.Key(app.Pins[1], [])]; await Show(); check(Labels() == "7,-,-", $"silenciar una aplicación ({Labels()})"); app.Muted = []; app.BadgeCount = false; await Show(); check(Labels() == "7,-,-", "sin contar las de Windows"); app.BadgeCount = true;
            app.Badge = BadgeStyle.Punto; app.BadgeCorner = Corner.AbajoIzquierda; app.BadgeColor = "#FFFFD60A"; await Show(); check(Labels() == "punto,punto,-", $"solo punto ({Labels()})"); save(v, "solo punto.png"); app.Badge = BadgeStyle.Ninguno; await Show(); check(v.Tiles.All(t => t.Badge == null), "apagados"); app.Badge = BadgeStyle.Numero; app.BadgeText = true;
            Badges.Set([new(1, "Correo.App!App", "Ana: Hola"), new(3, exe, "Luis: Reunión")]); check(Badges.For(app.Pins[1], [], true, true).Text == "Ana: Hola" && Badges.For(app.Pins[1], [], true, false).Text == "", "el texto, solo si se pide");
            var ff = new Pin { Name = "Firefox", Target = "x", Exe = @"C:\\x\\firefox.exe" }; var ub = new Pin { Name = "Ubisoft Connect", Target = "x", Exe = @"C:\\x\\upc.exe" }; await Catalog.Load(); await Task.Delay(100); Badges.Set([new(1, "FirefoxToast-308046B0AF4A39CB", "", "Firefox"), new(2, "Ubisoft.UPC.MainProcess", "", "Ubisoft Connect")]);
            check(Badges.For(ff, [], true, false).Count == 1 && Badges.For(ub, [], true, false).Count == 1 && Badges.For(app.Pins[1], [], true, false).Count == 0, $"Firefox y Ubisoft, por su identificador y su nombre ({Badges.For(ff, [], true, false).Count}, {Badges.For(ub, [], true, false).Count}, {Badges.For(app.Pins[1], [], true, false).Count}; {Badges.ExeOf("308046B0AF4A39CB")})");
            var past = new List<Notice> { new(50, "Correo.App!App", "") }; Badges.Set([]); Badges.Old(past); Badges.Set([.. past, new(51, "Correo.App!App", "")]); check(Badges.For(app.Pins[1], [], true, false).Count == 1, "lo que ya estaba al arrancar no cuenta"); Badges.Set([new(1, "Correo.App!App", "Ana: Hola"), new(3, exe, "Luis: Reunión")]);
            // ---- Atenderla ----
            p.StandardInput.WriteLine("titulo Mensajes"); await Task.Delay(200); Tracker.Refresh(); await Show(); check(Labels() == "1,1,-", $"antes de abrirla ({Labels()})"); Tracker.Active = h; Badges.Tidy(); check(await Until("-,1,-"), $"al usar la aplicación se quitan los suyos ({Labels()})");
            Tracker.Active = 0; Badges.Set([new(1, "Correo.App!App", ""), new(3, exe, ""), new(5, exe, "")]); check(await Until("1,1,-"), $"y luego solo cuenta lo nuevo ({Labels()})"); Badges.Set([]); check(await Until("-,-,-"), "al borrarlas en Windows desaparecen");
            // ---- Editor ----
            var ins = new Inspector(() => { }, () => { }) { Width = 312 }; ins.Show(app); w.Content = new ScrollViewer { Content = ins }; await Task.Delay(900); var all = ins.Children.OfType<Expander>().First(x => (string)x.Header == "Avisos").Content as StackPanel;
            var perm = all.Children[2] as StackPanel; check(perm.Children.Count == (a == Access.Allowed ? 1 : 2), "el editor dice si falta el permiso y deja darlo"); var boxes = ((StackPanel)((StackPanel)all.Children[^1]).Children[1]).Children.OfType<CheckBox>().ToList(); check(boxes.Count == 3 && boxes.All(b => b.IsChecked == true), "lista de aplicaciones que avisan");
            boxes[1].IsChecked = false; boxes[1].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); check(app.Muted.SequenceEqual(["correo.app!app"]), "desmarcar una la silencia"); check(Config.FromJson(new Config { Version = 2, Panels = [pc] }.ToJson()).Panels[0].Center[0].Muted.Count == 1, "y se guarda");
            var ask = new PermissionWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000 }; ask.Show(); await Task.Delay(400); var c = (FrameworkElement)ask.Content; var back = new Border { Background = Ui.Brush("#FF202024") }; ask.Content = null; back.Child = c; ask.Content = back; await Task.Delay(200); save(back, "permiso.png"); ask.Close();
        }
        finally { p.Kill(); p.WaitForExit(); try { File.Delete(exe); } catch { } }
    }
}
