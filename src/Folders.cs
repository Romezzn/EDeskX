using System.Text.Json;
using System.Text.RegularExpressions;
namespace EDeskX;

/// <summary>Lo que el usuario ha cambiado en el lanzador. Va aparte del diseño para que deshacer en el editor no lo toque.</summary>
public class LauncherData
{
    public Dictionary<string, string> Folders { get; set; } = [];   // app → carpeta elegida a mano
    public List<string> Favorites { get; set; } = [];
    public List<string> Hidden { get; set; } = [];
    public Dictionary<string, int> Uses { get; set; } = [];

    static string FilePath => Path.Combine(Config.Dir, "lanzador.json");
    static LauncherData cur;
    public static LauncherData Current { get { if (cur == null) try { cur = JsonSerializer.Deserialize<LauncherData>(File.ReadAllText(FilePath)); } catch (Exception e) { if (File.Exists(FilePath)) Log.Write("lanzador.json: " + e.Message); } return cur ??= new(); } }
    public void Save()
    {
        try { Directory.CreateDirectory(Config.Dir); File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); File.Move(FilePath + ".tmp", FilePath, true); }
        catch (Exception e) { Log.Write("lanzador.json: " + e.Message); }
    }
}

/// <summary>Reparte las aplicaciones en carpetas según de dónde salen (tienda de juegos, menú Inicio, carpeta de Windows…) y, si no basta, por su nombre.</summary>
public static class Folders
{
    public const string Games = "Juegos", Net = "Internet y chat", Media = "Multimedia y creación", AI = "Inteligencia artificial", Tools = "Oficina y utilidades", Dev = "Desarrollo", Sys = "Sistema", Other = "Otras", Docs = "Manuales y webs";
    public static readonly (string name, string glyph)[] All =
    [
        (Games, "\uE7FC"), (Net, "\uE774"), (Media, "\uE8B2"), (AI, "\uE99A"), (Tools, "\uE821"), (Dev, "\uE943"), (Sys, "\uE713"), (Other, "\uE71D"), (Docs, "\uE736"),
    ];
    public static string Glyph(string f) => All.FirstOrDefault(x => x.name == f).glyph ?? "\uE8B7";

    static Regex R(string s) => new(s, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex
        docName = R(@"\b(manuals?|module docs|documentation|documentación|release notes?|revision history|read ?me|license|licencia|copyright|website|sitio web|faq|user manual|help|ayuda|example scripts)\b|^more\.\.\.$"),
        docFile = R(@"\.(txt|rtf|pdf|html?|chm|url|md|msi)$"),
        gameUrl = R(@"^(steam://|uplay://|com\.epicgames|googleplaygames:|goggalaxy:|origin2?:|ea:|battlenet:|roblox)"),
        gamePath = R(@"\\(steamapps\\common|games|juegos|epic games\\(?!launcher)|gog games|ubisoft game launcher\\games|xboxgames|ea games|origin games|riot games)\\"),
        gameName = R(@"^(steam|epic games launcher|gog galaxy|battle\.net|ubisoft connect|ea( app)?|origin|rockstar.*|xbox|minecraft.*|game bar|accesorios de xbox|roblox.*|hydra.*|vortex|blitz|ldplayer.*|ldmultiplayer|bluestacks.*|cliente de riot|riot client|league of legends|valorant|meta horizon link|heroic.*|playnite|prism launcher|curseforge|overwolf|geforce now|retroarch|.*\bemulator)$"),
        dev = R(@"visual studio|developer (command|powershell)|native tools|cross tools|\b(git|github|gitlab|python|idle|node\.js|npm|anaconda|miniconda|docker|wsl|wslview|wsl settings|ubuntu|debian|virtualbox|vmware|windbg|gflags|global flags|nsight|cuda|visual profiler|inno setup|opencode|powershell|terminal|cursor|android studio|jetbrains|intellij|pycharm|webstorm|rider|postman|insomnia|dbeaver|sublime|notepad\+\+|unity|unreal|godot|rust|java|application verifier|debuggable package|gpuview|performance (analyzer|recorder)|app cert kit|software development kit|windows sandbox|nvidia-workbench|putty|winscp|filezilla|símbolo del sistema|command prompt)\b"),
        ai = R(@"^(chatgpt|claude|copilot|gemini|ollama|lm studio|perplexity|hermes agent|codex|skydive|jan|msty|comfyui|pinokio|stability matrix|click to do)\b"),
        net = R(@"\b(firefox|chrome|edge|brave|opera|vivaldi|tor browser|discord|whatsapp|telegram|signal|slack|teams|zoom|skype|messenger|qtox|outlook|thunderbird|correo|mail|amule\w*|emule|deluge|qbittorrent|utorrent|transmission|jdownloader|freenet|localsend|rustdesk\w*|anydesk|teamviewer|escritorio remoto|remote desktop|enlace móvil|phone link|dropbox|onedrive|google drive|filezilla)\b|^x$"),
        media = R(@"\b(vlc|netflix|spotify|spotube|disney|prime video|plex|kodi|blender|fl studio|ableton|audacity|reaper|capcut|davinci|premiere|after effects|photoshop|illustrator|lightroom|gimp|inkscape|krita|figma|canva|handbrake|obs|paint|cámara|camera|fotos|photos|grabadora|media player|reproductor|recortes|snipping|broadcast|sonic (radar|studio|suite)|realtek audio|nahimic|voicemeeter|clipchamp|\w+craft launcher|(photo|vector|solid|art)craft|craft anything|autocad|fusion|freecad|cura|bambu)\b"),
        tools = R(@"\b(bloc de notas|notepad|calculadora|calculator|notas rápidas|sticky|word|excel|powerpoint|onenote|access|libreoffice|pdf\w*|acrobat|escáner|scan|brother|epson|canon|hp smart|reloj|clock|el tiempo|weather|calendario|7-zip|winrar|wiztree|agent ransack|everything|notion|obsidian|evernote|todo|to do|mapa de caracteres|unlocker|keepass|bitwarden|1password)\b"),
        sys = R(@"\b(nzxt|libre hardware|hwinfo|hwmonitor|cpu-z|gpu-z|msi afterburner|crystaldisk\w*|asus|ai suite|armoury|intel|amd|nvidia app|driver|wallpaper engine|rainmeter|powertoys|ccleaner|harden system|ext2|microsoft store|configuración|seguridad de windows|panel de control|explorador de archivos|introducción|copias de seguridad|asistencia rápida|openmouse|monitor de)\b"),
        version = R(@"[\s\-]*\(?v?\d+(\.\d+)*\)?(\s*\(.*\))?$");

    /// <summary>Cosas que no pintan nada en un lanzador: los desinstaladores (pero no programas que se llamen así, como Display Driver Uninstaller).</summary>
    public static bool Skip(string name, string exe) => R(@"^(desinstalar|uninstall)\b").IsMatch(name) || R(@"^unins").IsMatch(Path.GetFileName(exe));

    /// <param name="menu">Carpeta del menú Inicio de la que sale, si la hay.</param>
    public static (string folder, string group) Classify(string name, string id, string exe, string menu)
    {
        string ext = ""; try { ext = Path.GetExtension(exe); } catch { }
        if (docFile.IsMatch(exe) || docFile.IsMatch(id) || docName.IsMatch(name) || exe != "" && ext == "" && Directory.Exists(exe)) return (Docs, "");
        string file = Path.GetFileName(exe).ToLowerInvariant(), top = menu.Split('\\')[0];
        if (R(@"^wallpaper engine|^asus|^nvidia app|^administrador de tareas|^task manager").IsMatch(name)) return (Sys, "");
        if (gameName.IsMatch(name) || gameUrl.IsMatch(id) || gameUrl.IsMatch(exe) || gamePath.IsMatch(exe)) return (Games, "");
        // Accesos directos que abren un juego a través de su tienda: el ejecutable es la tienda, pero el nombre no.
        if (file is "hydra.exe" or "heroic.exe" or "steam.exe" or "galaxyclient.exe" or "epicgameslauncher.exe" or "playnite.desktopapp.exe" or "dnplayer.exe") return (Games, "");
        string group = top == "" || top is "Accessories" or "Startup" or "System Tools" ? "" : version.Replace(top, "");
        if (R(@"^(windows kits|visual studio|python|node\.js|git|anaconda|inno setup|cuda)").IsMatch(top) || file is "wsl.exe" or "bash.exe" or "ubuntu.exe") return (Dev, group);
        if (ai.IsMatch(name)) return (AI, "");
        if (R(@"^(java|sun)$").IsMatch(top)) return (Sys, "Java");
        if (dev.IsMatch(name)) return (Dev, name.StartsWith("Python") ? "Python" : name.Contains("Nsight") || name.Contains("Visual Profiler") ? "NVIDIA" : name.Contains("PowerShell ISE") || top == "Windows PowerShell" ? "Windows PowerShell" : group);
        if (net.IsMatch(name) || top.StartsWith("Web Apps", StringComparison.OrdinalIgnoreCase) || file is "firefox.exe" or "chrome.exe" or "msedge.exe") return (Net, "");
        if (media.IsMatch(name)) return (Media, "");
        if (tools.IsMatch(name)) return (Tools, "");
        if (sys.IsMatch(name)) return (Sys, "");
        // Lo que vive en la carpeta de Windows son herramientas de administración y accesibilidad.
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (exe.StartsWith(win, StringComparison.OrdinalIgnoreCase) || ext.Equals(".msc", StringComparison.OrdinalIgnoreCase) || R(@"^(\{1AC14E77|\{D65231B0|\{F38BF404|microsoft\.windows\.|microsoftwindows\.client)").IsMatch(id)) return (Sys, "Herramientas de Windows");
        return (LooksLikeGame(exe) ? Games : Other, "");
    }
    /// <summary>Los motores de juego dejan archivos reconocibles junto al ejecutable.</summary>
    static bool LooksLikeGame(string exe)
    {
        try
        {
            var d = Path.GetDirectoryName(exe); if (string.IsNullOrEmpty(d) || !File.Exists(exe)) return false; var n = Path.Combine(d, Path.GetFileNameWithoutExtension(exe));
            return new[] { "UnityPlayer.dll", "steam_api64.dll", "steam_api.dll", "steam_emu.ini", "EOSSDK-Win64-Shipping.dll", "bink2w64.dll" }.Any(f => File.Exists(Path.Combine(d, f))) || Directory.EnumerateFiles(d).Any(f => R(@"^(_elamigos|goggame-|steam_appid|.*onlinefix)").IsMatch(Path.GetFileName(f))) || Directory.Exists(n + "_Data") || Directory.Exists(Path.Combine(d, "Engine", "Binaries"));
        }
        catch { return false; }
    }
}
