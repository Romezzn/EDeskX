using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
namespace EDeskX;

/// <summary>
/// Entrada directa: tras la contraseña, Windows lanza EDeskX y justo detrás Explorer (el valor Shell admite varios programas).
/// Explorer está siempre en la lista, así que si EDeskX falta o falla se entra igualmente en el escritorio normal.
/// Solo afecta a este usuario.
/// </summary>
public static class DirectStart
{
    const string Winlogon = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon", RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Marker => Path.Combine(Config.Dir, "arranque-en-curso");
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int len, char[] name);

    static string Shell() { using var k = Registry.CurrentUser.OpenSubKey(Winlogon); return k?.GetValue("Shell") as string; }
    static bool Ours(string v) => v != null && v.Contains("EDeskX.exe", StringComparison.OrdinalIgnoreCase);
    public static bool Enabled => Ours(Shell());
    public static bool RunEnabled { get { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue("EDeskX") != null; } }

    /// <summary>Devuelve null si todo fue bien, o el motivo por el que no se pudo.</summary>
    public static string Set(bool on)
    {
        try
        {
            var now = Shell();
            if (!on) { if (Ours(now)) { using var d = Registry.CurrentUser.OpenSubKey(Winlogon, true); d?.DeleteValue("Shell", false); } return null; }
            int n = 0; if (GetCurrentPackageFullName(ref n, null) != 15700) return "EDeskX se abrió desde otra aplicación y Windows no guardaría el cambio. Ciérralo y ábrelo con doble clic desde el Explorador.";
            if (now != null && !Ours(now)) return "Otro programa ya ha cambiado el escritorio de inicio de tu usuario:\n" + now;
            if (Environment.ProcessPath.Contains(',')) return "La ruta de EDeskX no puede contener comas.";
            using var k = Registry.CurrentUser.CreateSubKey(Winlogon); k.SetValue("Shell", $"\"{Environment.ProcessPath}\" --inicio, explorer.exe");
            return Enabled ? null : "Windows o el antivirus ha impedido el cambio.";
        }
        catch (Exception e) { Log.Write("Entrada directa: " + e.Message); return e.Message; }
    }
    public static void SetRun(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue("EDeskX", $"\"{Environment.ProcessPath}\" --inicio"); else k.DeleteValue("EDeskX", false);
    }

    /// <summary>False si el arranque anterior se quedó a medias: se desactiva solo y se entra en el escritorio normal.</summary>
    public static bool Begin()
    {
        if (File.Exists(Marker)) { Log.Write("El arranque anterior no terminó: se desactiva la entrada directa"); Set(false); End(); return false; }
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(Marker, ""); } catch { }
        return true;
    }
    public static void End() { try { File.Delete(Marker); } catch { } }

    /// <summary>Espera a que la barra de Explorer exista y responda, ocultándola en cuanto aparece.</summary>
    public static bool WaitExplorer(int seconds)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed.TotalSeconds < seconds)
        {
            var t = Native.ExplorerTray();
            if (t != 0)
            {
                Native.ShowWindowAsync(t, 0);
                var d = new Native.APPBARDATA { cb = Marshal.SizeOf<Native.APPBARDATA>() };
                if (Native.SHAppBarMessage(5, ref d) != 0 && d.rc.W > 0) return true;
            }
            Thread.Sleep(10);
        }
        return false;
    }
}

/// <summary>Telón liso que cubre las pantallas mientras se monta el escritorio. Va en su propio hilo y se retira solo pase lo que pase.</summary>
public static class Curtain
{
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string t, int st, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern int GetSystemMetrics(int i);
    [DllImport("user32")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint f);
    [DllImport("user32")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint r);
    [DllImport("user32")] static extern IntPtr DispatchMessage(ref MSG m);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WNDCLASSEX { public int cb, style; public IntPtr proc; public int a, b; public IntPtr inst, icon, cursor, brush; public string menu, name; public IntPtr sm; }
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WNDCLASSEX c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    static readonly WndProc proc = DefWindowProc;
    [DllImport("gdi32")] static extern IntPtr CreateSolidBrush(uint c);
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public POINT p; }
    static volatile bool lift; static Thread thread;

    public static void Drop(int maxSeconds = 20)
    {
        lift = false; var up = new ManualResetEventSlim();
        thread = new Thread(() =>
        {
            var c = new WNDCLASSEX { cb = Marshal.SizeOf<WNDCLASSEX>(), proc = Marshal.GetFunctionPointerForDelegate(proc), brush = CreateSolidBrush(0x140F0F), name = "EDeskX.Telon" }; RegisterClassEx(ref c);
            var h = CreateWindowEx(0x08080088, "EDeskX.Telon", "EDeskX telón", unchecked((int)0x80000000), GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79), 0, 0, 0, 0);
            if (h == 0) { up.Set(); return; }
            SetLayeredWindowAttributes(h, 0, 255, 2);
            Native.SetWindowPos(h, -1, 0, 0, 0, 0, 0x53); up.Set();
            var sw = Stopwatch.StartNew(); double fade = -1;
            while (true)
            {
                while (PeekMessage(out var m, 0, 0, 0, 1)) DispatchMessage(ref m);
                Native.SetWindowPos(h, -1, 0, 0, 0, 0, 0x13);       // por encima de los paneles que se van creando
                if (fade < 0 && (lift || sw.Elapsed.TotalSeconds > maxSeconds)) fade = sw.Elapsed.TotalMilliseconds;
                if (fade >= 0) { double k = (sw.Elapsed.TotalMilliseconds - fade) / 350; if (k >= 1) break; SetLayeredWindowAttributes(h, 0, (byte)(255 * (1 - k)), 2); }
                Thread.Sleep(fade >= 0 ? 8 : 20);
            }
            DestroyWindow(h);
        }) { IsBackground = true, Name = "telón" };
        thread.Start(); up.Wait(1000);
    }
    public static void Lift() => lift = true;
}
