using LightCapture;
using System.Text.Json;

void Check(bool condition,string message) {if(!condition) throw new Exception(message);}
foreach(int digit in Enumerable.Range(0,10))
    Check(Native.Parse("Alt+"+digit).Key==0x30u+digit,"Digit shortcut parsed as a mouse/control key instead of the top-row digit: Alt+"+digit);
Console.WriteLine("PASS: Alt+0..9 use the Windows digit virtual keys.");

foreach(var keys in new[]{new[]{"Ctrl+Z","Alt+F9","Alt+Shift+F10","Alt+F10","Alt+F1","Ctrl+R"},new[]{"Ctrl+Z","Alt+F9","Alt+Shift+F10","Alt+F10","Alt+F1","Ctrl+R","Alt+F2"}})
{
    var value=Settings.FromJson(JsonSerializer.Serialize(new {Hotkeys=keys,ReplaySeconds=300,CacheMegabytes=1024,SaveFolder="D:\\Clips"}));
    Check(value.Hotkeys.SequenceEqual(new[]{"Ctrl+Z","Alt+5","Alt+Shift+F10","Alt+3","Ctrl+R","Alt+2","Alt+4"}),"Legacy action indices were shifted or requested keys were not applied.");
    Check(value.ReplaySeconds==300&&value.CacheMegabytes==1024&&value.SaveFolder=="D:\\Clips","Hotkey migration changed unrelated capture settings.");
    Check(!value.Hotkeys.Contains("Alt+F1"),"Screenshot shortcut was retained.");
}
var defaults=Settings.FromJson("{}");
Check(defaults.Hotkeys.SequenceEqual(new Settings().Hotkeys),"Missing legacy keys migrated with wrong defaults.");
var fromV1=Settings.FromJson("""{"HotkeySchemaVersion":1,"Hotkeys":["Ctrl+M","Alt+D4","Ctrl+T","Alt+3","Alt+R","Alt+2"]}""");
Check(fromV1.Hotkeys.SequenceEqual(new[]{"Ctrl+M","Alt+5","Ctrl+T","Alt+3","Alt+R","Alt+2","Alt+4"}),"The previous recording alias was not moved to Alt+5.");
var conflicts=Settings.FromJson("""{"HotkeySchemaVersion":1,"Hotkeys":["Alt+D5","Ctrl+K","Alt+Shift+1","Alt+D4","Alt+R","Alt+2"]}""");
Check(conflicts.Hotkeys.Take(6).SequenceEqual(new[]{"Alt+D5","Ctrl+K","Alt+Shift+1","Alt+D4","Alt+R","Alt+2"}),"A previously customized action was overwritten.");
Check(conflicts.Hotkeys.Select(Native.Parse).Distinct().Count()==7,"Adding the screenshot introduced a duplicate shortcut.");
var customized=new Settings {Hotkeys=["Ctrl+M","Ctrl+K","Ctrl+T","Ctrl+L","Ctrl+R","Ctrl+J","Ctrl+P"]};
Check(Settings.FromJson(JsonSerializer.Serialize(customized)).Hotkeys.SequenceEqual(customized.Hotkeys),"New-schema custom shortcuts were reset on restart.");
Check(Native.Parse("Alt+F2").Key==0x71,"Function keys regressed.");
Console.WriteLine("PASS: old hotkeys migrate to Alt+4 screenshot / Alt+5 record, preserving other bindings and avoiding collisions.");

var oldDefaults=Settings.FromJson("""{"Quality":23,"GifMaxSide":960,"GifQuality":80,"ReplaySeconds":300,"CacheMegabytes":1024}""");
Check(oldDefaults.Quality==20 && oldDefaults.GifMaxWidth==600 && oldDefaults.GifQuality==85,
    "Upgrading the old defaults did not enable the clearer recording, replay and GIF settings.");
Check(oldDefaults.ReplaySeconds==300 && oldDefaults.CacheMegabytes==1024,"Quality migration changed replay limits.");
Check(oldDefaults.GifLossyQuality==60 && defaults.GifQuality==85 && defaults.GifLossyQuality==60,"Missing or old quality settings did not adopt the tested GIF defaults.");
var oldCustom=Settings.FromJson("""{"Quality":18,"GifMaxSide":1440,"GifQuality":92,"GifFps":24}""");
Check(oldCustom.Quality==18 && oldCustom.GifMaxWidth==600 && oldCustom.GifQuality==92 && oldCustom.GifFps==24 && oldCustom.GifLossyQuality==0,
    "Upgrading customized settings changed the previous encoder behavior.");
var narrow=Settings.FromJson("""{"GifMaxSide":480,"QualityDefaultsVersion":1}""");
Check(narrow.GifMaxWidth==480 && defaults.GifMaxWidth==600,"A smaller legacy limit or the default GIF width was lost.");
var previous=Settings.FromJson("""{"GifMaxSide":1152,"GifLossyQuality":70,"QualityDefaultsVersion":1}""");
Check(previous.GifMaxWidth==600 && previous.GifLossyQuality==70,"Migrating the width changed a saved compression preference.");
var restoredOldValues=new Settings {Quality=23,GifMaxWidth=480,GifQuality=80,GifLossyQuality=66};
var reloaded=Settings.FromJson(JsonSerializer.Serialize(restoredOldValues));
Check(reloaded.Quality==23 && reloaded.GifMaxWidth==480 && reloaded.GifQuality==80 && reloaded.GifLossyQuality==66,"Explicit settings did not survive a restart.");
Console.WriteLine("PASS: fresh, legacy and customized recording/GIF quality settings round-trip.");
