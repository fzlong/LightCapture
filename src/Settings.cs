using System.Text.Json;
using System.Diagnostics;
using Microsoft.Win32;
namespace LightCapture;
sealed class Settings
{
    public string SaveFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"LightCapture");
    public int Fps { get; set; } = 60;
    public int ReplaySeconds { get; set; } = 60;
    public int Quality { get; set; } = 20;
    public int CacheMegabytes { get; set; } = 512;
    public int DisplayIndex { get; set; }
    // OBS display capture: 0 auto, 1 WGC, 2 DXGI. Same values retained for screenshot compatibility.
    public int CaptureMethod { get; set; }
    public bool SystemAudio { get; set; } = true;
    public bool StartMinimized { get; set; }
    public bool ReplayOnLaunch { get; set; }
    public int GifFps { get; set; } = 15;
    public const int GifWidthLimit = 600;
    public int GifMaxWidth { get; set; } = GifWidthLimit;
    public int GifMaxSeconds { get; set; } = 60;
    public int GifQuality { get; set; } = 85;
    public int GifLossyQuality { get; set; } = 60; // Zero lets gifski follow GifQuality.
    public int QualityDefaultsVersion { get; set; } = 1;
    public int HotkeySchemaVersion { get; set; } = 2;
    public string[] Hotkeys { get; set; } = ["Alt+Z","Alt+5","Alt+Shift+F10","Alt+3","Alt+R","Alt+2","Alt+4"];
    public static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LightCapture");
    public static Settings Load()
    {
        try { return FromJson(File.ReadAllText(Path.Combine(DataFolder,"settings.json"))); }
        catch { return new(); }
    }
    internal static Settings FromJson(string json)
    {
        var value=JsonSerializer.Deserialize<Settings>(json)??new();
        using var document=JsonDocument.Parse(json);
        var root=document.RootElement;
        if(!root.TryGetProperty(nameof(QualityDefaultsVersion),out _) || value.QualityDefaultsVersion<1)
        {
            var defaults=new Settings();
            if(value.Quality==23) value.Quality=defaults.Quality;
            if(!root.TryGetProperty(nameof(GifQuality),out _) || value.GifQuality==80)
                value.GifQuality=defaults.GifQuality;
            else if(!root.TryGetProperty(nameof(GifLossyQuality),out _))
                value.GifLossyQuality=0; // Older custom quality settings controlled both stages.
            value.QualityDefaultsVersion=defaults.QualityDefaultsVersion;
        }
        if(!root.TryGetProperty(nameof(GifMaxWidth),out _) && root.TryGetProperty("GifMaxSide",out var side) &&
            side.ValueKind==JsonValueKind.Number && side.TryGetInt32(out int oldLimit))
            value.GifMaxWidth=Math.Min(oldLimit,GifWidthLimit);
        if(!root.TryGetProperty(nameof(HotkeySchemaVersion),out _)) value.HotkeySchemaVersion=0;
        if(!root.TryGetProperty(nameof(Hotkeys),out _)) value.Hotkeys=[];
        return Upgrade(value);
    }
    internal static Settings Upgrade(Settings value)
    {
        var defaults=new Settings();
        string Key(int index,string fallback)=>value.Hotkeys?.ElementAtOrDefault(index) is {Length:>0} saved?saved:fallback;
        if(value.HotkeySchemaVersion<2)
        {
            // v0 had a snapshot before FPS. v1 removed that slot. Append the new action after GIF.
            string[] existing=value.HotkeySchemaVersion<1
                ? [Key(0,defaults.Hotkeys[0]),"Alt+4",Key(2,defaults.Hotkeys[2]),"Alt+3",Key(5,defaults.Hotkeys[4]),"Alt+2"]
                : [Key(0,defaults.Hotkeys[0]),Key(1,"Alt+4"),Key(2,defaults.Hotkeys[2]),Key(3,"Alt+3"),Key(4,defaults.Hotkeys[4]),Key(5,"Alt+2")];
            var used=new HashSet<(uint Mods,uint Key)>();
            bool moveRecording=false;
            for(int i=0;i<existing.Length;i++)
            {
                try
                {
                    var binding=Native.Parse(existing[i]);
                    if(i==1 && binding==Native.Parse("Alt+4")) moveRecording=true;
                    else used.Add(binding);
                }
                catch(ArgumentException) { } // The settings UI reports existing malformed bindings.
            }
            string Available(string preferred)
            {
                if(used.Add(Native.Parse(preferred))) return preferred;
                return Enumerable.Range(1,9).Select(n=>"Alt+Shift+"+n).First(key=>used.Add(Native.Parse(key)));
            }
            if(moveRecording) existing[1]=Available(defaults.Hotkeys[1]);
            value.Hotkeys=[..existing,Available(defaults.Hotkeys[6])];
            value.HotkeySchemaVersion=2;
        }
        else value.Hotkeys=defaults.Hotkeys.Select((key,i)=>Key(i,key)).ToArray();
        value.GifFps=Math.Clamp(value.GifFps,8,30); value.GifMaxWidth=Math.Clamp(value.GifMaxWidth,320,GifWidthLimit); value.GifMaxSeconds=Math.Clamp(value.GifMaxSeconds,10,300);
        value.GifQuality=Math.Clamp(value.GifQuality,50,100);
        value.GifLossyQuality=Math.Clamp(value.GifLossyQuality,0,100);
        return value;
    }
    public void Save() { Directory.CreateDirectory(DataFolder); File.WriteAllText(Path.Combine(DataFolder,"settings.json"),JsonSerializer.Serialize(this,new JsonSerializerOptions { WriteIndented=true })); }
    public static bool AutoStart
    {
        get { try { using var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); return k?.GetValue("LightCapture")!=null; } catch(System.Security.SecurityException) { return false; } catch(UnauthorizedAccessException) { return false; } }
        set
        {
            using var k=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
            if(value) k.SetValue("LightCapture",StartupCommand,RegistryValueKind.String); else k.DeleteValue("LightCapture",false);
            if(value ? k.GetValue("LightCapture") as string!=StartupCommand : k.GetValue("LightCapture")!=null)
                throw new IOException("Windows 开机启动项写入后校验失败。");
        }
    }
    internal static string StartupCommand=>$"\"{Environment.ProcessPath??throw new IOException("无法确定主程序路径")}\" --background";
    internal static bool RefreshAutoStartPath()
    {
        using var key=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if(key?.GetValue("LightCapture") is not string old || old==StartupCommand) return false;
        // Only migrate an existing entry for this app; a disabled/missing entry stays disabled.
        string executable=old.StartsWith('"')?old.Split('"').ElementAtOrDefault(1)??"":old.Split(' ',2)[0];
        if(!string.Equals(Path.GetFileName(executable),"LightCapture.exe",StringComparison.OrdinalIgnoreCase)) return false;
        var registered=ExecutableVersion(executable);var current=ExecutableVersion(Environment.ProcessPath!);
        if(registered!=null && current!=null && registered>current) return false;
        AutoStart=true;return true;
    }
    static Version? ExecutableVersion(string executable)
    {
        try {return File.Exists(executable)&&Version.TryParse(FileVersionInfo.GetVersionInfo(executable).FileVersion,out var version)?version:null;}
        catch(IOException) {return null;}
        catch(UnauthorizedAccessException) {return null;}
    }
}
static class Tools
{
    public static string Find(string name)
    {
        foreach(var dir in new[]{AppContext.BaseDirectory,Path.Combine(AppContext.BaseDirectory,"tools"),Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","tools")),@"C:\ffmpeg\bin"}.Concat((Environment.GetEnvironmentVariable("PATH")??"").Split(';')))
        { var p=Path.Combine(dir,name); if(File.Exists(p)) return p; }
        throw new FileNotFoundException($"缺少 {name}，请将它放在程序的 tools 文件夹。");
    }
    public static ProcessStartInfo Info(string exe, params string[] args)
    {
        var p=new ProcessStartInfo(exe) { UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardInput=true,RedirectStandardOutput=true };
        foreach(var a in args) p.ArgumentList.Add(a); return p;
    }
    public static async Task Run(string exe, params string[] args)
    {
        using var p=Process.Start(Info(exe,args))!; var err=p.StandardError.ReadToEndAsync(); var output=p.StandardOutput.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try { await p.WaitForExitAsync(timeout.Token); } catch { try { p.Kill(true); } catch { } throw; }
        await output; var error=await err;
        if(p.ExitCode!=0) throw new IOException(error[^Math.Min(error.Length,2500)..]);
    }
}
