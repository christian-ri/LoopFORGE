using System.Diagnostics;
using System.Text.Json;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal record RecoveryDraft(int Version, int ProcessId, DateTimeOffset SavedAt, string? Original,
    string? OriginalHash, FloorBuilding? Building, Project? Network)
{
    public string Name() => Building?.Name ?? Network!.Network.Name;
}

internal sealed partial class ProjectFiles
{
    string? activeDraft;
    string RecoveryFolder => Path.Combine(directory,"recovery");

    public void Capture(FloorBuilding? building,Project? network,string? path,string? hash)
    {
        Directory.CreateDirectory(RecoveryFolder);
        var draft=new RecoveryDraft(1,Environment.ProcessId,DateTimeOffset.Now,path,hash,building,network);
        var data=JsonSerializer.SerializeToUtf8Bytes(draft,Engine.Json);
        activeDraft??=Path.Combine(RecoveryFolder,Guid.NewGuid().ToString("N")+".json");
        AtomicWrite(activeDraft,data,true);
    }

    public void Forget()
    {
        if(activeDraft==null)return;
        File.Delete(activeDraft);
        activeDraft=null;
    }

    public IEnumerable<(string File,RecoveryDraft Draft)> Recoverable()
    {
        if(!Directory.Exists(RecoveryFolder))yield break;
        foreach(var file in Directory.GetFiles(RecoveryFolder,"*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            RecoveryDraft draft;
            try
            {
                draft=Engine.Parse<RecoveryDraft>(File.ReadAllBytes(file));
                if(draft.Version!=1 || (draft.Building==null)==(draft.Network==null))continue;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { continue; }
            try
            {
                using var process=Process.GetProcessById(draft.ProcessId);
                if(process.StartTime.ToUniversalTime()<=draft.SavedAt.UtcDateTime)continue;
            }
            catch(ArgumentException) { } // The original process has exited.
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or
                InvalidOperationException or System.ComponentModel.Win32Exception) { continue; }
            yield return (file,draft);
        }
    }
}

internal sealed partial class Workspace
{
    void SaveRecovery(FloorBuilding? building,Project? network,string? path,string? hash)
    {
        try
        {
            if(building==null && network==null)files.Forget();
            else files.Capture(building,network,path,hash);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException)
        { Tell("Automatische Sicherung fehlgeschlagen · "+e.Message,true); }
    }

    void SaveNetworkRecovery() => SaveRecovery(null,Dirty?Model:null,filePath,originalHash);

    async Task RestoreDraft(string file,RecoveryDraft draft)
    {
        if(draft.Building is {} building)
        {
            ShowBuilding(building);
            buildingWorkspace!.MarkUnsaved();
        }
        else await ReplaceProject(draft.Network!);
        // Keep the previous snapshot until its replacement has been flushed.
        files.Capture(draft.Building,draft.Network,null,null);
        File.Delete(file);
        Tell("Entwurf wiederhergestellt · als neue Projektdatei speichern.");
    }
}
