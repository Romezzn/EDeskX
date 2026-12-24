using System.Windows.Input;
using System.Diagnostics;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
namespace EDeskX;

/// <summary>--selftest carpeta Previas | Navegador: todo queda fuera de la pantalla.</summary>
static class SelfTestPreviews
{
    static readonly string[] colors = ["#FFE5484D", "#FF30A46C", "#FF0090FF", "#FFFFC53D", "#FF8E4EC6", "#FFF76B15", "#FF12A594", "#FFD6409F"];
    public static async Task Guest()
    {
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; var l = new List<Window>();
        while (await Task.Run(Console.In.ReadLine) is { } s)
        {
            if (s.StartsWith("abre ")) for (int i = int.Parse(s[5..]); i > 0; i--)
                {
                    var w = new Window { Title = "Documento " + (l.Count + 1), Left = -21000 - 30 * l.Count, Top = -21000, Width = 900, Height = 560, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Background = Ui.Brush(colors[l.Count % 8]), Content = new TextBlock { Text = (l.Count + 1).ToString(), FontSize = 260, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center } };
                    Native.AddExStyle(new WindowInteropHelper(w).EnsureHandle(), 0x08000000 | 0x40000); w.Show(); w.Closed += (_, _) => l.Remove(w); l.Add(w);
                }
            if (s == "minimiza") Native.ShowWindow(new WindowInteropHelper(l[0]).Handle, 7);
            await Task.Delay(150); Console.WriteLine("ok"); Console.Out.Flush();
        }
    }
    static void Png(BitmapSource b, string f) { if (b == null) return; var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var s = File.Create(f); e.Save(s); }
    static uint Pixel(BitmapSource b, double x, double y) { var p = new uint[1]; b.CopyPixels(new Int32Rect((int)(b.PixelWidth * x), (int)(b.PixelHeight * y), 1, 1), p, 4, 0); return p[0] & 0xFFFFFF; }

    public static async Task Run(Window w, string dir, Action<bool, string> check)
    {
        Previews.Testing = true; var exe = Path.Combine(AppContext.BaseDirectory, "EDeskXVentanas.exe"); File.Copy(Environment.ProcessPath, exe, true); var si = new ProcessStartInfo(exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false }; foreach (var x in new[] { "--selftest", dir, "PreviasInvitado" }) si.ArgumentList.Add(x);
        using var p = Process.Start(si); async Task Say(string s) { p.StandardInput.WriteLine(s); await p.StandardOutput.ReadLineAsync(); await Task.Delay(150); Tracker.Refresh(); }
        try
        {
            var app = new WidgetConfig { Type = "apps", ShowRunning = false, PreviewDelay = 100, Pins = [new Pin { Name = "Ventanas", Target = exe, Exe = exe }, new Pin { Name = "Otra", Target = "notepad.exe", Exe = "nada.exe" }] };
            var pc = new PanelConfig { Edge = Edge.Inferior, Length = LengthMode.Ajustada, Thickness = 76, Glass = false, Blur = true, Center = [app] }; var v = new PanelView(pc, true); w.Content = v; await Task.Delay(300); var icon = new Image(); Icons.Load(icon, exe); await Task.Delay(400);
            List<Win> Mine() => [.. Tracker.Windows.Where(x => x.ExeName == "edeskxventanas.exe").OrderBy(x => x.Title)]; Previews.Info Get() => new("Ventanas", "", Mine(), new(icon));
            async Task<bool> Until(Func<bool> ok, int ms = 3000) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { if (ok()) return true; await Task.Delay(25); } return false; }
            Previews.Enter(v.Tiles[1], v, app, () => new("Otra", "", [], null)); await Task.Delay(400); check(Previews.Open == null, "sin ventanas no sale nada");
            await Say("abre 3"); check(Mine().Count == 3, $"ventanas de prueba: {Mine().Count}"); Previews.Enter(v.Tiles[0], v, app, Get); check(await Until(() => Previews.Open?.LiveCount == 3), $"tres ventanas, tres vistas en directo ({Previews.Open?.LiveCount})"); check(Previews.Open is { Compact: false }, "con imagen grande");
            await Task.Delay(500); var pic = Shots.Print(Previews.Open.Hwnd); Png(pic, Path.Combine(dir, "ventanas.png")); File.WriteAllText(Path.Combine(dir, "color.txt"), $"{Pixel(pic, .12, .85):X6}");
            var r = Previews.Open.Rect.Value; check(Native.GetForegroundWindow() != Previews.Open.Hwnd, "no roba el foco"); var pm = Native.Monitors().First(m => m.Primary).Bounds; check(r.B < pm.B - 80 && r.B > pm.B - 110, "queda justo encima del dock");
            await Say("minimiza"); await Until(() => false, 500); Png(Shots.Print(Previews.Open.Hwnd), Path.Combine(dir, "minimizada.png")); check(Previews.Open.LiveCount >= 2, $"con una minimizada ({Previews.Open.LiveCount} en directo)");
            Previews.Leave(v.Tiles[0]); check(await Until(() => Previews.Open == null, 1500), "al salir se quita"); Previews.Enter(v.Tiles[0], v, app, Get); check(await Until(() => Previews.Open != null), "y vuelve"); await Task.Delay(300); r = Previews.Open.Rect.Value; Previews.Leave(v.Tiles[0]); Native.CursorOverride = new POINT { X = r.L + 20, Y = r.T + 20 }; await Task.Delay(700); check(Previews.Open != null, "se queda mientras el ratón está encima");
            var box = Previews.Open.Hot[0]; box.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent }); Native.CursorOverride = new POINT { X = -30000, Y = -30000 }; check(await Until(() => Previews.Open == null, 1500), "y se va con él");
            await Say("abre 7"); Previews.Enter(v.Tiles[0], v, app, Get); check(await Until(() => Previews.Open is { Compact: true, Cards: 10 }), $"con diez ventanas, solo iconos ({Previews.Open?.Cards})"); await Task.Delay(300);
            Previews.Open.Hot[4].RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent }); await Task.Delay(300); check(Previews.Open.Heading == Mine()[4].Title && Previews.Open.LiveCount == 1, $"al señalar uno sale su ventana ({Previews.Open.Heading})"); Png(Shots.Print(Previews.Open.Hwnd), Path.Combine(dir, "muchas.png"));
            Previews.Dismiss(v.Tiles[0]); await Task.Delay(600); check(Previews.Open == null, "tras pulsar el icono no reaparece"); Previews.Leave(v.Tiles[0]);
            // ---- Con cristal ----
            pc.Glass = true; v = new PanelView(pc, true); w.Content = v; await Task.Delay(300); (app.PreviewMax, app.PreviewSize) = (12, 90); Previews.Enter(v.Tiles[0], v, app, Get); await Until(() => Previews.Open?.LiveCount > 0); await Task.Delay(900); Png(Shots.Print(Previews.Open.Hwnd), Path.Combine(dir, "cristal.png")); check(!Glass.Failed && Previews.Open.LiveCount > 5, $"con cristal ({Previews.Open.LiveCount})"); Previews.Close(); await Task.Delay(300);

            // ---- Soltar programas ----
            var tmp = Directory.CreateDirectory(Path.Combine(dir, "soltar")).FullName; dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); string Lnk(string n, string to, string arg = "") { var f = Path.Combine(tmp, n + ".lnk"); dynamic s = sh.CreateShortcut(f); s.TargetPath = to; s.Arguments = arg; s.Save(); return f; }
            var sys = Environment.SystemDirectory; var lnk = Lnk("Mi calculadora", Path.Combine(sys, "calc.exe")); var keep = Path.Combine(dir, "copias"); var a = Drops.FromPath(lnk, [], keep); check(a.Name == "Mi calculadora" && Path.GetFileName(a.Exe) == "calc.exe" && a.Target.StartsWith(keep) && File.Exists(lnk), "acceso directo: se copia y el original sigue en su sitio");
            var cat = new List<Pin> { new() { Name = "Mi calculadora", Target = "shell:AppsFolder\\X!App", Aumid = "X!App", Exe = @"C:\otra\calc.exe" } }; check(Drops.FromPath(lnk, cat, keep).Aumid == "X!App", "si está en el menú Inicio, usa ese"); check(Drops.FromPath(Path.Combine(sys, "notepad.exe"), []).Exe.EndsWith("notepad.exe"), "un programa suelto"); check(Drops.FromPath(tmp, []).Name == "soltar", "una carpeta");
            var d = new DataObject(); d.SetData(DataFormats.FileDrop, new[] { Path.Combine(sys, "notepad.exe") }); check(Drops.Has(d) && Drops.Read(d).Count == 1, "lo que suelta el Explorador"); Drops.Dragging = cat[0]; check(Drops.Read(new DataObject(Drops.Own, "x"))[0].Aumid == "X!App", "lo que suelta el lanzador"); Drops.Dragging = null; check(!Drops.Has(new DataObject(DataFormats.Text, "hola")), "un texto no");
            var apps = await Catalog.Load(); var real = apps.First(x => x.Aumid.Contains('!')); var pin = Drops.Read(ShellData(real.Aumid)); check(pin.Count == 1 && pin[0].Aumid == real.Aumid && pin[0].Name == real.Name, $"una app del menú Inicio ({real.Aumid} → {string.Join(";", pin.Select(q => q.Aumid + "," + q.Name + "," + q.Target))} / {string.Join(";", Drops.Names(((MemoryStream)ShellData(real.Aumid).GetData("Shell IDList Array")).ToArray()))})");
            var pins = "abcd".Select(c => new Pin { Name = c.ToString(), Target = c.ToString() }).ToList(); string All() => string.Concat(pins.Select(x => x.Name)); Drops.Insert(pins, [new Pin { Name = "x", Target = "x" }], 2); check(All() == "abxcd", "entra donde se suelta"); Drops.Insert(pins, [new Pin { Name = "a", Target = "A" }], 4); check(All() == "bxcad", $"si ya estaba, se mueve ({All()})");
            foreach (var e in new[] { Edge.Inferior, Edge.Izquierda })
            {
                pc = new PanelConfig { Edge = e, Length = LengthMode.Ajustada, Thickness = 76, Center = [new WidgetConfig { Type = "launcher", DockStyle = true }, new WidgetConfig { Type = "apps", ShowRunning = false, Pins = pins }] }; v = new PanelView(pc, true); w.Content = v; await Task.Delay(250); w.UpdateLayout();
                Point C(int i, double f) { var t = v.Tiles[i + 1]; return t.TransformToAncestor(v).Transform(new(t.ActualWidth * (e == Edge.Inferior ? f : .5), t.ActualHeight * (e == Edge.Inferior ? .5 : f))); } check(v.Gap(C(0, .2)).index == 0 && v.Gap(C(0, .8)).index == 1 && v.Gap(C(2, .7)).index == 3 && v.Gap(C(4, .9)).index == 5, $"posición según el ratón: {e}"); v.Mark(true, C(2, .7)); await Task.Delay(250);
                var b = new RenderTargetBitmap((int)v.ActualWidth, (int)v.ActualHeight, 96, 96, PixelFormats.Pbgra32); b.Render(v); Png(b, Path.Combine(dir, $"soltar {e}.png"));
            }
        }
        finally { Previews.Close(); p.Kill(); p.WaitForExit(); try { File.Delete(exe); } catch { } }
    }
    [System.Runtime.InteropServices.DllImport("shell32", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int SHParseDisplayName(string n, IntPtr c, out IntPtr p, uint i, IntPtr o);
    [System.Runtime.InteropServices.DllImport("shell32")] static extern int ILGetSize(IntPtr p);
    static DataObject ShellData(string aumid)
    {
        SHParseDisplayName("shell:AppsFolder\\" + aumid, 0, out var p, 0, 0); int n = ILGetSize(p); var m = new MemoryStream(); var b = new BinaryWriter(m); b.Write(1); b.Write(12); b.Write(14); b.Write((short)0); var x = new byte[n]; System.Runtime.InteropServices.Marshal.Copy(p, x, 0, n); b.Write(x); m.Position = 0; return new DataObject("Shell IDList Array", m);
    }

    /// <summary>Navegadores: uno de verdad ya abierto (solo cuenta, no guarda ni enseña nada) y otro con perfil vacío y páginas nuestras, si se le pasa por el entorno.</summary>
    public static async Task Web(string dir, Action<bool, string> check)
    {
        Previews.Testing = true; Tracker.Refresh(); var skip = Environment.GetEnvironmentVariable("EDESKX_NAVEGADOR"); 
        foreach (var x in Tracker.Windows.Where(x => Browsers.Is(x) && (skip == null || x.ExeName == skip)).ToList())
        {
            bool own = skip != null; Strip s = null; var t = Stopwatch.StartNew(); try { s = await Task.Run(() => Shots.Read(x)); } catch (Exception e) { check(false, $"{x.ExeName}: {e.Message}"); continue; }
            int ic = s.Tabs.Count(q => Shots.Get(x.H, q.Id)?.Icon != null), pg = s.Tabs.Count(q => Shots.Get(x.H, q.Id)?.Page != null); check(s.Tabs.Count > 0 && s.Tabs.Count(q => q.On) == 1, $"{x.ExeName}: {s.Tabs.Count} pestañas, {ic} iconos, {pg} imágenes, página a {s.Top} px, {t.ElapsedMilliseconds} ms"); if (!own) continue;
            Png(Shots.Print(x.H), Path.Combine(dir, "navegador.png")); int n = 0; foreach (var q in s.Tabs) Png(Shots.Get(x.H, q.Id)?.Icon, Path.Combine(dir, $"icono{n++}.png"));
            foreach (var q in s.Tabs) { Browsers.Select(q); await Task.Delay(700); var z = await Task.Run(() => Shots.Read(x)); check(z.Tabs.First(y => y.On).Id == q.Id, "cambia a la pestaña " + q.Name); }
            pg = s.Tabs.Count(q => Shots.Get(x.H, q.Id)?.Page != null); check(pg == s.Tabs.Count, $"imagen de cada pestaña visitada: {pg}");
            var app = new WidgetConfig { Type = "apps", PreviewDelay = 50, ShowRunning = false, Pins = [new Pin { Name = "Navegador", Target = x.Exe, Exe = x.Exe }] }; var pc = new PanelConfig { Edge = Edge.Inferior, Thickness = 76, Glass = false, Blur = true, Center = [app] }; var v = new PanelView(pc, true); var w = new Window { Left = -20000, Top = -20000, Width = 900, Height = 300, ShowActivated = false, ShowInTaskbar = false, Content = v, WindowStartupLocation = WindowStartupLocation.Manual }; w.Show(); await Task.Delay(300); var icon = new Image(); Icons.Load(icon, x.Exe);
            foreach (var max in new[] { 6, 2 }) { app.PreviewMax = max; Previews.Enter(v.Tiles[0], v, app, () => new("Navegador", "", [.. Tracker.Windows.Where(y => y.H == x.H)], new(icon))); await Task.Delay(1500); check(Previews.Open?.Cards == s.Tabs.Count && Previews.Open.Compact == max < s.Tabs.Count, $"previas con límite {max}: {Previews.Open?.Cards}"); if (Previews.Open != null) Png(Shots.Print(Previews.Open.Hwnd), Path.Combine(dir, $"pestañas{max}.png")); Previews.Close(); Previews.Leave(v.Tiles[0]); await Task.Delay(300); }
            w.Close();
        }
    }
}
