using Avalonia.Input;
using Avalonia.Platform.Storage;
using LoopForge.Application;
using LoopForge.Core;
using Path = System.IO.Path;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    async Task<bool> Leave()
    {
        if(buildingWorkspace is {} study)return await study.LeaveStudy();
        if(!Dirty)return true;
        var choice=await Ask("Änderungen speichern?",Model.Network.Name+" enthält ungespeicherte Änderungen.","Speichern","Verwerfen");
        if(choice==2){files.Forget();return true;}
        return choice==1 && await SaveProject();
    }

    async Task<bool> SaveProject(bool copy=false)
    {
        if(pending && commitInputs!=null){await commitInputs();if(pending)return false;}
        string? path=copy?null:filePath;
        string? expected=copy?null:originalHash;
        if(path==null)
        {
            var name=string.Concat(Model.Network.Name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c));
            var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Projekt speichern",
                SuggestedFileName=name+(copy?" – Kopie":"")+"."+ProjectFormat.Extension,DefaultExtension=ProjectFormat.Extension,ShowOverwritePrompt=true,
                FileTypeChoices=[new FilePickerFileType("LoopFORGE"){Patterns=[ProjectFormat.Pattern]}]});
            if(file?.TryGetLocalPath() is not string destination)return false;
            path=destination;
            if(File.Exists(path))expected=path==filePath?originalHash:ProjectFiles.Fingerprint(Engine.Read(path));
        }
        await Store(path,expected);
        return true;
    }

    async Task Store(string path,string? expected)
    {
        var model=Model;
        originalHash=await Task.Run(()=>ProjectFiles.Save(path,model,expected));
        filePath=path;saved=model;SaveNetworkRecovery();
        Tell("Gespeichert   ·   "+path);
        Remember(path,model);
        Refresh();
    }

    void Remember(string path,Project? project)
    {
        try{files.Remember(path,project);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        { Tell("Liste der letzten Projekte konnte nicht aktualisiert werden.",true); }
    }

    async Task ReplaceProject(Project p,string? path=null,byte[]? source=null,bool example=false)
    {
        p=Drafts.Prepare(p);
        var first=p.Network.Links.OfType<Emitter>().FirstOrDefault()?.Id??p.Network.Links.FirstOrDefault()?.Id;
        var revision=await Evaluate(p,first);
        var oldHash=originalHash;
        if(!await Leave())return;
        if(path!=null && filePath==path && oldHash!=originalHash && originalHash!=ProjectFiles.Fingerprint(source!))
        {
            Tell("Die Datei wurde zwischenzeitlich geändert. Bitte nochmals öffnen.",true);
            return;
        }
        ReleaseBuilding();
        current=revision;drawing=null;
        saved=path!=null || example?p:null;
        filePath=path!=null && ProjectFormat.IsCurrent(path)?path:null;
        originalHash=filePath==null?null:ProjectFiles.Fingerprint(source!);
        history.Clear();tool=null;metric=BranchView;mode=0;camera.Fit();
        Mount(shell);Section(0);SaveNetworkRecovery();
        if(path!=null)Remember(path,p);
    }

    async Task Open()
    {
        if (await Pick(ProjectFormat.Extension,"loopforge","json","ifc","dxf","dwg") is string path)await Load(path);
    }

    public Task OpenPath(string path)=>Guard(()=>Load(path));

    async Task Load(string path,double? scale=null,bool importBuilding=false)
    {
        path=Path.GetFullPath(path);
        if(Path.GetExtension(path).ToLowerInvariant() is ".ifc" or ".dxf" or ".dwg")
        {
            if(pending){Tell("Bitte Änderungen an den Eigenschaften übernehmen oder verwerfen.",true);return;}
            if(Path.GetExtension(path).Equals(".ifc",StringComparison.OrdinalIgnoreCase) && await OpenIfc(path,importBuilding))return;
            var input=await Task.Run(()=>Drawing.Open(path,scale));
            if(current==null)await ReplaceProject(Drafts.Empty(Path.GetFileNameWithoutExtension(path)));
            if(current==null)return;
            drawing=input;Section(3);return;
        }
        var bytes=await Task.Run(()=>Engine.Read(path));
        using var doc=ProjectFormat.ReadObject(bytes);
        if(ProjectFormat.ContainsBuilding(doc.RootElement))
        {
            var building=Engine.Parse<FloorBuilding>(bytes);
            if(await Leave())ShowBuilding(building,path,ProjectFiles.Fingerprint(bytes));
        }
        else if(doc.RootElement.TryGetProperty("network",out _))await ReplaceProject(Engine.Parse<Project>(bytes),path,bytes);
        else if(doc.RootElement.TryGetProperty("ports",out _))await Compile(Engine.Parse<Snapshot>(bytes));
        else await ReplaceProject(new Project(Engine.Parse<Network>(bytes),false),path,bytes);
    }

    void ShowBuilding(FloorBuilding building,string? path=null,string? hash=null)
    {
        var next=new FloorStudyWindow(this,building,path,hash);
        ReleaseBuilding();
        current=null;saved=null;pending=false;commitInputs=null;canvas=null;drawing=null;
        buildingWorkspace=next;
        Mount(next);
        if(path!=null)RememberBuilding(path,building);
    }

    void ReleaseBuilding()
    {
        buildingWorkspace?.Release();
        buildingWorkspace=null;
    }

    void RememberBuilding(string path,FloorBuilding building)
    {
        try{files.RememberBuilding(path,building);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {Tell("Liste der letzten Projekte konnte nicht aktualisiert werden.",true);}
    }

    async Task Compile(Snapshot snapshot)
    {
        Tell("Geprüfte Zuordnung für "+snapshot.Document+" wählen.");
        if(await Pick("json") is not string path)return;
        var compiled=Mapping.Compile(snapshot,Engine.Parse<Enrichment>(Engine.Read(path)));
        if(compiled.Network==null)throw new InvalidDataException(string.Join(" ",compiled.Issues.Select(x=>x.Message)));
        await ReplaceProject(new(compiled.Network,true));
    }
}
