using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
namespace EDeskX;

/// <summary>--selftest carpeta Ventanas (o VentanasB, con el plan B): anima una ventana de otro proceso por todos los caminos y comprueba cómo queda.</summary>
static class SelfTestWindows
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool SetWindowText(IntPtr h, string t);
    [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr d);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr d, int w, int h);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr d, IntPtr o);
    [DllImport("gdi32")] static extern bool BitBlt(IntPtr d, int x, int y, int w, int h, IntPtr s, int sx, int sy, int op);
    static readonly RECT Stage = new() { L = 260, T = 200, R = 1060, B = 1000 };

    /// <summary>El otro proceso: una ventana corriente, con texto y líneas finas para que se note cualquier escalón.</summary>
    public static async Task Guest(bool classic)
    {
        if (classic)
        {
            var c = CreateWindowEx(8, "Edit", WindowFx.TestTitle, 0x00CF0004, 400, 260, 520, 360, 0, 0, 0, 0); SetWindowText(c, WindowFx.TestTitle); Native.ShowWindow(c, 4);
            Console.Out.WriteLine(c); Console.Out.Flush(); await Task.Delay(26000); return;
        }
        var g = new Grid { Background = Ui.Brush("#FF3B2F8F") }; for (int i = 0; i < 12; i++) g.Children.Add(new Border { Width = 1.5, Background = Brushes.White, Opacity = .5, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(20 + i * 42, 90, 0, 10) });
        g.Children.Add(new TextBlock { Text = "Ventana de prueba", FontSize = 30, Foreground = Brushes.White, Margin = new(30) });
        var w = new Window { Title = WindowFx.TestTitle, Left = 400, Top = 260, Width = 520, Height = 360, ShowActivated = false, Topmost = true, Content = g };
        w.Show(); Console.Out.WriteLine(new WindowInteropHelper(w).Handle); Console.Out.Flush(); await Task.Delay(26000);
    }
    /// <summary>Graba la zona de la prueba y guarda una tira con los fotogramas pedidos (en milisegundos).</summary>
    static Task Film(string file, params int[] at) => Task.Run(() =>
    {
        IntPtr s = GetDC(0); var shots = new List<IntPtr>(); var t = Stopwatch.StartNew();
        foreach (var ms in at) { while (t.ElapsedMilliseconds < ms) Thread.Sleep(1); var d = CreateCompatibleDC(s); var b = CreateCompatibleBitmap(s, Stage.W, Stage.H); SelectObject(d, b); BitBlt(d, 0, 0, Stage.W, Stage.H, s, Stage.L, Stage.T, 0xCC0020); SelectObject(d, 0); shots.Add(b); }
        var v = new DrawingVisual(); using (var c = v.RenderOpen()) for (int i = 0; i < shots.Count; i++) c.DrawImage(Imaging.CreateBitmapSourceFromHBitmap(shots[i], 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()), new Rect(i % 3 * Stage.W, i / 3 * Stage.H, Stage.W, Stage.H));
        var r = new RenderTargetBitmap(3 * Stage.W, (shots.Count + 2) / 3 * Stage.H, 96, 96, PixelFormats.Pbgra32); r.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using var f = File.Create(file); e.Save(f);
    });
    public static async Task Run(string dir, bool planB, Action<bool, string> check)
    {
        WindowFx.Testing = true;
        if (planB)
        {
            // La función interna "se rompe": el proceso de prueba muere y este ni se entera.
            Environment.SetEnvironmentVariable("EDESKX_FALLO", "1"); WindowFx.Recheck(); var t0 = Stopwatch.StartNew(); while (WindowFx.Notice == "" && t0.ElapsedMilliseconds < 12000) await Task.Delay(20);
            check(WindowFx.Notice.Contains("provoca un cierre"), $"un cierre en la función interna solo la desactiva ({t0.ElapsedMilliseconds} ms)");
            var ins = new Inspector(() => { }, () => { }); ins.Show(new Config()); var all = ins.Children.OfType<Expander>().Select(x => x.Content).OfType<StackPanel>().SelectMany(x => x.Children.Cast<object>()).ToList();
            check(all.OfType<TextBlock>().Any(x => x.Text.Contains(WindowFx.Notice)) && all.OfType<Button>().Any(), "el editor lo avisa y deja volver a comprobarlo");
        }
        else { WindowFx.Recheck(); await Task.Delay(1500); check(WindowFx.Notice == "" && WindowFx.On, "la función interna pasa la comprobación"); }
        var back = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, Left = 0, Top = 0, Width = 10, Height = 10, Background = Ui.Brush("#FFE9EDF2") };
        back.SourceInitialized += (_, _) => { var x = new WindowInteropHelper(back).Handle; Native.AddExStyle(x, 0x80); Native.SetWindowPos(x, 0, Stage.L, Stage.T, Stage.W, Stage.H, 0x14); }; back.Show(); await Task.Delay(300);
        WindowFx.Where = h => new DockSpot(new RECT { L = 860, T = 920, R = 920, B = 980 }, Edge.Inferior, 900, 0, Native.MonitorFromWindow(h, 2), null);
        var i = new ProcessStartInfo(Environment.ProcessPath) { RedirectStandardOutput = true, UseShellExecute = false }; foreach (var a in new[] { "--selftest", dir, planB ? "VentanaClasica" : "VentanaInvitada" }) i.ArgumentList.Add(a);
        using var p = Process.Start(i); var h = nint.Parse(await p.StandardOutput.ReadLineAsync()); long Ex() => Native.GetLong(h, -20).ToInt64() & 0x80000; string tag = planB ? "B " : "";
        try
        {
            async Task<bool> Until(Func<bool> f, int ms = 2500) { var t = Stopwatch.StartNew(); while (t.ElapsedMilliseconds < ms) { if (f()) return true; await Task.Delay(8); } return false; }
            bool Hidden() => planB ? Ex() != 0 && !Native.Cloaked(h) : Native.Cloaked(h); bool Calm() => WindowFx.Idle && !WindowFx.Holds(h) && !Native.Cloaked(h) && Ex() == 0;
            check(await Until(() => WindowFx.Holds(h) && Hidden()), "al abrirse espera oculta"); check(await Until(Calm) && !Native.IsIconic(h), "y acaba a la vista"); await Task.Delay(200);
            for (int k = 0; k < 2; k++)
            {
                var film = k == 0 ? Film(Path.Combine(dir, tag + "esconder.png"), 40, 130, 200, 270, 340, 400) : Task.CompletedTask;
                WindowFx.Minimize(h); check(await Until(() => Native.IsIconic(h) && !WindowFx.Idle, 700), "esconder desde el dock"); check(await Until(Calm), "termina de esconderse"); await film;
                film = k == 0 ? Film(Path.Combine(dir, tag + "recuperar.png"), 60, 150, 240, 330, 420, 700) : Task.CompletedTask;
                var t = Stopwatch.StartNew(); check(WindowFx.Restore(h), "recuperar desde el dock"); check(await Until(() => !Native.IsIconic(h)) && await Until(Calm), $"vuelve a la vista en {t.ElapsedMilliseconds} ms"); await film; await Task.Delay(120);
            }
            int n = WindowFx.Played; Native.ShowWindowAsync(h, 6); check(await Until(() => WindowFx.Played > n) && await Until(Calm) && Native.IsIconic(h), "esconder por fuera");
            var film2 = Film(Path.Combine(dir, tag + "por fuera.png"), 10, 40, 80, 200, 320, 600); Native.ShowWindowAsync(h, 9); check(await Until(() => WindowFx.Holds(h), 700), "recuperar por fuera"); check(await Until(() => Calm() && !Native.IsIconic(h)), "y acaba a la vista"); await film2; await Task.Delay(120);
            for (int k = 0; k < 7; k++) { if (k % 2 == 0) WindowFx.Minimize(h); else WindowFx.Restore(h); await Task.Delay(130); }   // clics nerviosos: el último esconde
            check(await Until(Calm) && await Until(() => Native.IsIconic(h), 500), "varios clics seguidos: queda escondida"); WindowFx.Restore(h); check(await Until(() => !Native.IsIconic(h)) && await Until(Calm), "y se recupera");
            check(WindowFx.Drawn, "dibujado con la tarjeta gráfica"); var beats = WindowFx.Beats.Where(b => b > 1).ToList(); double step = beats.Order().ElementAt(beats.Count / 2);
            check(beats.Count(b => b > step * 1.5) <= beats.Count * .08, $"ritmo: {beats.Count} fotogramas de {step:0.0} ms, {beats.Count(b => b > step * 1.5)} con retraso"); check(WindowFx.Worst < 60, $"cálculo más lento: {WindowFx.Worst:0.0} ms");
            // A medias, como si EDeskX muriera: queda apuntada y el rescate la devuelve.
            n = WindowFx.Played; WindowFx.Minimize(h); await Until(() => Native.IsIconic(h)); await Until(Calm); Native.ShowWindowAsync(h, 9); await Until(() => WindowFx.Holds(h) && Hidden(), 900); WindowFx.Stop(); check(await Until(() => !Native.Cloaked(h) && Ex() == 0, 300), "parar a media animación no deja nada oculto");
        }
        finally { WindowFx.Stop(); p.Kill(); back.Close(); if (planB) { Environment.SetEnvironmentVariable("EDESKX_FALLO", null); try { File.Delete(Path.Combine(Config.Dir, "comprobacion.txt")); } catch { } } }
    }
}
