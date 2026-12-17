using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace : Window
{
    async Task<string?> Pick(params string[] types)
    {
        var files=await StorageProvider.OpenFilePickerAsync(new() {AllowMultiple=false,Title="Datei öffnen",
            FileTypeFilter=[new FilePickerFileType(string.Join(", ",types)){Patterns=types.Select(t=>"*."+t).ToArray()}]});
        return files.FirstOrDefault()?.TryGetLocalPath();
    }
    async Task Save(string extension,Drawing data)
    {
        var f=await StorageProvider.SaveFilePickerAsync(new(){Title="Neue Datei erstellen",SuggestedFileName="LoopFORGE."+extension,
            DefaultExtension=extension,FileTypeChoices=[new FilePickerFileType(extension){Patterns=["*."+extension]}]});
        if(f?.TryGetLocalPath() is not string path)return;
        if(!path.EndsWith("."+extension,StringComparison.OrdinalIgnoreCase))throw new IOException("Dateiendung prüfen.");
        if(extension=="json" && data.Ports!=null)Engine.WriteNew(path,JsonSerializer.Serialize(data.Ports,Engine.Json));
        else await Task.Run(()=>Engine.ExportDrawing(data,path));
        Tell("Gespeichert   ·   "+path);
    }
    void EngineExport(string folder)=>Engine.Export(run with { Original=Model },folder,true);
    async Task Export()
    {
        var revision=current;
        if(revision?.Result==null || pending)return;
        var folders=await StorageProvider.OpenFolderPickerAsync(new(){Title="Ziel für neuen Berichtsordner"});
        if(folders.FirstOrDefault()?.TryGetLocalPath() is not string path)return;
        string folder=Path.Combine(path,"LoopFORGE-"+DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        if(!ReferenceEquals(revision,current) || pending)throw new IOException("Projekt geändert. Bericht erneut anfordern.");
        ProjectFiles.CheckRevision(filePath,originalHash);
        var report=revision.Result with { Original=revision.Project };
        await Task.Run(()=>Engine.Export(report,folder,true));Tell("Bericht   ·   "+Path.Combine(folder,"report.html"));
    }
}
