using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Windows.Interop;
namespace EDeskX;

/// <summary>--selftest carpeta Finalizar: solo finaliza programas de prueba abiertos por ella, fuera de la pantalla.</summary>
static class SelfTestKiller
{
    [DllImport("advapi32")] static extern bool SetKernelObjectSecurity(IntPtr h, int what, byte[] sd);
    [DllImport("kernel32")] static extern IntPtr GetCurrentProcess();
    static Process Run(string exe, string dir, string part, string mode = "")
    {
        var si = new ProcessStartInfo(exe) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false }; foreach (var x in new[] { "--selftest", dir, part }) si.ArgumentList.Add(x);
        si.Environment["EDESKX_MODO"] = mode; return Process.Start(si);
    }
    public static async Task Guest(string dir, bool child)
    {
        _ = Task.Run(async () => { await Task.Delay(60000); Environment.Exit(0); });
        if (child) { await Task.Delay(-1); return; }
        var mode = Environment.GetEnvironmentVariable("EDESKX_MODO"); string mine = Environment.ProcessPath, other = Path.Combine(AppContext.BaseDirectory, "EDeskXOtro.exe");
        if (mode == "niega") { var sd = new RawSecurityDescriptor("D:(D;;0x1;;;WD)(A;;0x1FFFFF;;;WD)"); var b = new byte[sd.BinaryLength]; sd.GetBinaryForm(b, 0); SetKernelObjectSecurity(GetCurrentProcess(), 4, b); }
        string pids = mode == "familia" ? $" {Run(mine, dir, "FinalizarHijo").Id} {Run(other, dir, "FinalizarHijo").Id}" : "";
        long h = 0;
        if (mode != "fondo") { var w = new Window { Title = "Para finalizar", Left = -21000, Top = -21000, Width = 300, Height = 200, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual }; h = new WindowInteropHelper(w).EnsureHandle(); Native.AddExStyle((IntPtr)h, 0x08000000 | 0x40000); w.Show(); }
        Console.WriteLine(h + pids); Console.Out.Flush(); if (mode == "cuelga") { await Task.Delay(300); Thread.Sleep(-1); }
        await Task.Delay(-1);
    }
    public static async Task Run(Window w, string dir, Action<bool, string> check)
    {
        dir = Path.GetFullPath(dir); string exe = Path.Combine(AppContext.BaseDirectory, "EDeskXFinal.exe"), other = Path.Combine(AppContext.BaseDirectory, "EDeskXOtro.exe"); File.Copy(Environment.ProcessPath, exe, true); File.Copy(Environment.ProcessPath, other, true);
        var mine = new List<Process>(); ContextMenu menu = null; Ui.Catch = m => menu = m; var elevate = Killer.Elevate;
        async Task<(Process p, IntPtr h, int[] kids)> Open(string mode) { var p = Run(exe, dir, "FinalizarInvitado", mode); mine.Add(p); var l = (await p.StandardOutput.ReadLineAsync()).Split(' '); var k = l.Skip(1).Select(int.Parse).ToArray(); mine.AddRange(k.Select(Process.GetProcessById)); await Task.Delay(400); Tracker.Refresh(); return (p, nint.Parse(l[0]), k); }
        static bool Up(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch (ArgumentException) { return false; } }
        async Task<bool> Down(int pid) { for (int i = 0; i < 100 && Up(pid); i++) await Task.Delay(50); return !Up(pid); }
        static string Text(object i) => ((i as MenuItem)?.Header as TextBlock)?.Text ?? "";
        var pin = new Pin { Name = "Prueba", Target = exe, Exe = exe };
        async Task<MenuItem> Menu(Pin q) { var v = new PanelView(new PanelConfig { Center = [new WidgetConfig { Type = "apps", ShowRunning = false, Pins = [q] }] }, false); w.Content = v; await Task.Delay(250); menu = null; v.Tiles[0].RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, System.Windows.Input.MouseButton.Right) { RoutedEvent = UIElement.MouseRightButtonUpEvent }); return menu?.Items.OfType<MenuItem>().FirstOrDefault(i => Text(i).StartsWith("Finalizar")); }
        static void Click(MenuItem i) => i.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        try
        {
            check(await Menu(pin) == null && menu != null, "cerrado del todo: no sale la opción");
            var a = await Open("familia"); var lone = await Open("fondo"); var it = await Menu(pin);
            check(Text(it) == "Finalizar procesos (2)", $"con ventana y un hijo: «{Text(it)}»"); check(Text(menu.Items[menu.Items.IndexOf(it) - 1]) == "Cerrar ventana", "debajo de «Cerrar ventana»"); check(Up(a.p.Id) && Up(a.kids[0]), "abrir el menú no finaliza nada");
            Click(it); check(await Down(a.p.Id) && await Down(a.kids[0]), "finaliza el programa y su hijo"); check(Up(a.kids[1]), "lo que abrió y es otro programa sigue"); check(Up(lone.p.Id), "otra copia sin relación sigue");
            await Task.Delay(300); check(Tracker.Windows.All(x => x.H != a.h), "la ventana sale del dock");
            it = await Menu(pin); check(Text(it) == "Finalizar proceso", $"sin ventana, pero funcionando de fondo: «{Text(it)}»"); check(Killer.Of(new Pin { Exe = exe, Target = exe, Args = "x" }, []).Count == 0, "de fondo y con argumentos propios: no se ofrece"); Click(it); check(await Down(lone.p.Id), "finaliza el de fondo");
            var c = await Open("cuelga"); it = await Menu(pin); Click(it); check(await Down(c.p.Id), "finaliza uno que no responde");
            var d = await Open("niega"); int asked = 0; Killer.Elevate = l => { asked = l.Count; d.p.Kill(); d.p.WaitForExit(3000); }; it = await Menu(pin); check(it != null, "protegido y con ventana: se ofrece"); Click(it); check(await Down(d.p.Id) && asked == 1, $"si no hay permiso, se pide ({asked})");
            var e = await Open("niega"); Killer.Elevate = _ => throw new System.ComponentModel.Win32Exception(1223); var es = Killer.Of(pin, [.. Tracker.Windows.Where(x => x.H == e.h)]); check(es.Count == 1 && Killer.End(es) == null && Up(e.p.Id), "si se cancela el permiso, no pasa nada");
            Killer.Elevate = _ => { }; check(Killer.End(es)?.Count == 1, "y si no se puede, lo dice");
            check(Killer.End([new((uint)lone.p.Id, 0, exe)])?.Count == 0, "uno que ya no está no es un error");
            check(await Menu(Catalog.Explorer()) == null && menu != null, "el Explorador no se ofrece"); Tracker.Refresh();
            // Solo se consulta lo que hay abierto de verdad; no se finaliza.
            var sw = Stopwatch.StartNew(); var seen = new List<string>(); bool safe = true;
            foreach (var g in Tracker.Windows.Where(x => x.H != e.h).GroupBy(x => x.Key))
            {
                var l = Killer.Of(null, [.. g]); seen.Add($"{g.Key}={l.Count}"); bool steam = g.Key == "steamwebhelper.exe"; var names = l.Select(x => Path.GetFileName(x.Path).ToLowerInvariant()).ToList();
                safe &= l.All(x => x.Pid != Environment.ProcessId) && names.All(x => x != "explorer.exe" && (steam ? x is "steam.exe" or "steamwebhelper.exe" : x == names[0]));
                if (steam) check(names.Contains("steam.exe"), "Steam: el programa y sus ayudantes");
            }
            check(safe, $"lo abierto ahora: cada icono, solo su programa ({string.Join(", ", seen)}; {sw.ElapsedMilliseconds / Math.Max(1, seen.Count)} ms cada uno)");
        }
        finally { Ui.Catch = null; Killer.Elevate = elevate; foreach (var p in mine) try { if (!p.HasExited) { p.Kill(); p.WaitForExit(3000); } } catch { } try { File.Delete(exe); File.Delete(other); } catch { } }
    }
}
