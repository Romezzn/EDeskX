using System.Windows.Threading;
namespace EDeskX;

public class App : Application
{
    static Mutex mutex; static readonly Queue<DateTime> errors = new();
    const string MutexName = "EDeskX.Instancia", EventName = "EDeskX.Mostrar", StopName = "EDeskX.Restaurar";

    public static bool AnotherRunning() { if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return true; } return false; }

    [STAThread]
    public static void Main(string[] a)
    {
        if (a.Length == 2 && a[0] == "--watchdog") { ShellGuard.Watchdog(int.Parse(a[1])); return; }
        if (a.Contains("--comprobar")) Environment.Exit(WindowFx.Trial());
        if (a.Contains("--restore"))
        {
            if (EventWaitHandle.TryOpenExisting(StopName, out var stop)) { stop.Set(); for (int i = 0; i < 20 && ShellGuard.Pending; i++) Thread.Sleep(200); }
            DirectStart.Set(false); DirectStart.SetRun(false); DirectStart.End(); ShellGuard.Restore(); return;
        }
        if (a.Length >= 2 && a[0] == "--selftest")
        {
            var t = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            t.Startup += async (_, _) => { int r = 99; try { r = await SelfTest.Run(a[1], a.Length > 2 ? a[2] : ""); } catch (Exception e) { Log.Write(e); } t.Shutdown(r); }; Environment.ExitCode = t.Run(); return;
        }
        mutex = new Mutex(true, MutexName, out var mine);
        bool boot = a.Contains("--inicio");
        if (!mine && boot) return;
        if (!mine) { if (EventWaitHandle.TryOpenExisting(EventName, out var ev)) ev.Set(); return; }
        if (boot)
        {
            // Al iniciar sesión: el telón se baja antes de cargar nada más, para que no llegue a verse el escritorio clásico.
            if (Config.IsActive() && DirectStart.Begin()) { Curtain.Drop(); Timing("telón"); }
            else { if (ShellGuard.Pending) ShellGuard.Restore(); return; }
        }
        try { new App().Run(); }
        catch (Exception e) { Log.Write(e); throw; }
        finally { ShellGuard.Restore(); }
    }
    protected override void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        DispatcherUnhandledException += (_, x) =>
        {
            Log.Write(x.Exception); x.Handled = true; errors.Enqueue(DateTime.Now);
            while (errors.Count > 0 && (DateTime.Now - errors.Peek()).TotalSeconds > 10) errors.Dequeue();
            if (errors.Count > 5) { ShellGuard.Restore(); Environment.Exit(1); }   // demasiados errores seguidos: devolver Windows y salir
        };
        SessionEnding += (_, _) => Manager.SessionEnd();
        if (e.Args.Contains("--inicio")) { Boot(); return; }
        if (ShellGuard.Pending) ShellGuard.Restore();                               // la sesión anterior no acabó bien
        WindowFx.Rescue(); Manager.C = Config.Load();
        Listen(EventName, Manager.OpenEditor); Listen(StopName, () => Manager.SetActive(false));
        Manager.Init(); Icons.Warm();
        if (Manager.C.Active) Manager.Apply();
        Manager.OpenEditor();
    }
    static void Timing(string what) => Log.Write($"Arranque: {what} a los {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0} ms");
    async void Boot()
    {
        try
        {
            bool ready = await Task.Run(() => DirectStart.WaitExplorer(15));
            if (!ready)
            {
                // Explorer no ha montado su barra: se quita la entrada directa y se lanza como escritorio normal.
                Log.Write("Explorer no respondió al iniciar sesión: se desactiva la entrada directa"); DirectStart.Set(false);
                Catalog.Launch("explorer.exe"); if (!await Task.Run(() => DirectStart.WaitExplorer(15))) { Curtain.Lift(); DirectStart.End(); await Task.Delay(500); Shutdown(); return; }
            }
            Timing("Explorer listo");
            Manager.C = Config.Load(); Listen(EventName, Manager.OpenEditor); Listen(StopName, () => Manager.SetActive(false));
            Manager.Init(); Manager.Apply(); Timing("paneles creados"); await Task.Delay(700);
        }
        catch (Exception x) { Log.Write(x); DirectStart.Set(false); ShellGuard.Restore(); }
        Curtain.Lift(); DirectStart.End(); Timing("telón arriba"); Icons.Warm();
    }
    void Listen(string name, Action a)
    {
        var ev = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        new Thread(() => { while (true) { ev.WaitOne(); Dispatcher.BeginInvoke(a); } }) { IsBackground = true }.Start();
    }
    public static void Quit() { Manager.Save(); Manager.Shutdown(); Current.Shutdown(); }
}
