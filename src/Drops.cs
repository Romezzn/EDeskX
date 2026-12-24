using System.Runtime.InteropServices;
namespace EDeskX;

/// <summary>Convierte en anclajes del dock lo que se arrastra hasta él: accesos directos, programas, carpetas, archivos y apps del menú Inicio o del lanzador.</summary>
public static class Drops
{
    public const string Own = "EDeskX.Pin"; const string Shell = "Shell IDList Array", AppsFolder = "{4234d49b-0245-4df3-b780-3893943456e1}";
    public static bool Has(IDataObject d) => d.GetDataPresent(Own) || d.GetDataPresent(DataFormats.FileDrop) || d.GetDataPresent(Shell);
    /// <summary>Copia de los accesos directos soltados: así se puede borrar el del escritorio sin romper el dock.</summary>
    static string Keep => Path.Combine(Config.Dir, "accesos");

    /// <summary>Lo que se arrastra desde nuestro lanzador, mientras dura.</summary>
    public static Pin Dragging;
    public static List<Pin> Read(IDataObject d)
    {
        if (Dragging != null) return [Clone(Dragging)];
        var apps = Catalog.All?.IsCompletedSuccessfully == true ? Catalog.All.Result : []; if (d.GetData(DataFormats.FileDrop) is string[] f && f.Length > 0) return [.. f.Take(20).Select(p => FromPath(p, apps))];
        var l = new List<Pin>();
        if (d.GetData(Shell) is MemoryStream m) foreach (var n in Names(m.ToArray()).Take(20))
            {
                int i = n.IndexOf(AppsFolder, StringComparison.OrdinalIgnoreCase); if (i < 0 && (File.Exists(n) || Directory.Exists(n))) { l.Add(FromPath(n, apps)); continue; }
                // De las apps del menú Inicio llega su identificador, con o sin la carpeta delante.
                var id = i < 0 ? n : n[(i + AppsFolder.Length)..].TrimStart('\\'); var a = apps.FirstOrDefault(p => p.Aumid.Equals(id, StringComparison.OrdinalIgnoreCase)); if (a == null && !id.Contains('!')) continue; l.Add(a != null ? Clone(a) : new Pin { Name = id.Split('!')[^1], Target = "shell:AppsFolder\\" + id, Aumid = id });
            }
        return l;
    }
    static Pin Clone(Pin p) => new() { Name = p.Name, Target = p.Target, Args = p.Args, Icon = p.Icon, Exe = p.Exe, Aumid = p.Aumid };
    public static Pin FromPath(string path, List<Pin> apps, string keep = null)
    {
        var p = Catalog.FromFile(path); var ext = Path.GetExtension(path).ToLowerInvariant(); if (Directory.Exists(path)) { p.Name = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path; return p; }
        if (ext == ".exe") { p.Name = Catalog.AppName(new Win(0, p.Name, path, "", 0)); return p; } if (ext is not (".lnk" or ".url")) return p;
        // El mismo programa en el menú Inicio: ese acceso no depende de que el del escritorio siga ahí.
        if (p.Exe != "" && apps.FirstOrDefault(a => a.Name.Equals(p.Name, StringComparison.CurrentCultureIgnoreCase) && Path.GetFileName(a.Exe).Equals(Path.GetFileName(p.Exe), StringComparison.OrdinalIgnoreCase)) is { } same) return Clone(same);
        try
        {
            keep ??= Keep; Directory.CreateDirectory(keep); var name = Path.GetFileNameWithoutExtension(path); var to = Path.Combine(keep, name + ext); for (int i = 2; File.Exists(to) && !File.ReadAllBytes(to).AsSpan().SequenceEqual(File.ReadAllBytes(path)); i++) to = Path.Combine(keep, $"{name} ({i}){ext}");
            if (!File.Exists(to)) File.Copy(path, to); p.Target = to;
        }
        catch (Exception e) { Log.Write("Copiar acceso directo: " + e.Message); }
        return p;
    }
    /// <summary>Los coloca a partir de esa posición. Si alguno ya estaba en el dock, se mueve en vez de repetirse.</summary>
    public static void Insert(List<Pin> pins, List<Pin> add, int at)
    {
        at = Math.Clamp(at, 0, pins.Count);
        foreach (var p in add) { int i = pins.FindIndex(q => Same(q, p)); var x = p; if (i >= 0) { x = pins[i]; pins.RemoveAt(i); if (i < at) at--; } pins.Insert(at++, x); }
    }
    static bool Same(Pin a, Pin b)
    {
        bool E(string x, string y) => x != "" && x.Equals(y, StringComparison.OrdinalIgnoreCase); static bool Link(Pin p) => Path.GetExtension(p.Target).ToLowerInvariant() is ".lnk" or ".url";
        return E(a.Target, b.Target) && a.Args == b.Args || E(a.Aumid, b.Aumid) || !Link(a) && !Link(b) && a.Args == b.Args && E(a.Exe, b.Exe);
    }
    internal static unsafe List<string> Names(byte[] d)
    {
        var l = new List<string>(); if (d.Length < 12) return l;
        fixed (byte* p = d)
        {
            uint n = *(uint*)p; if (n > 200 || d.Length < 4 + 4 * (n + 1)) return l; var off = (uint*)(p + 4); for (uint i = 0; i <= n; i++) if (off[i] >= d.Length) return l;
            for (uint i = 1; i <= n; i++) { var full = ILCombine((IntPtr)(p + off[0]), (IntPtr)(p + off[i])); if (full == 0) continue; if (SHGetNameFromIDList(full, 0x80028000, out var s) == 0) { l.Add(Marshal.PtrToStringUni(s)); Marshal.FreeCoTaskMem(s); } ILFree(full); }
        }
        return l;
    }
    [DllImport("shell32")] static extern IntPtr ILCombine(IntPtr a, IntPtr b);
    [DllImport("shell32")] static extern void ILFree(IntPtr p);
    [DllImport("shell32")] static extern int SHGetNameFromIDList(IntPtr p, uint kind, out IntPtr s);
}
