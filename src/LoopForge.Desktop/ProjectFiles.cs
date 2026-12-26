using System.Security.Cryptography;
using System.Text.Json;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Desktop;

internal record Recent(string Path,string Name,DateTimeOffset Opened,int Parts)
{
    public string? Kind { get; init; }
}

internal record StudioPreferences(bool SidebarCollapsed,bool InspectorHidden,double InspectorWidth)
{
    public int GeometryMode { get; init; }
    public bool Guided {get;init;}=true;
}

internal sealed partial class ProjectFiles(string directory)
{
    readonly string index = Path.Combine(directory,"recent.json");
    static readonly StringComparer Paths = OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
    public Recent[] Read()
    {
        try
        {
            return Engine.Parse<Recent[]>(Engine.Read(index))
                .Where(r=>r!=null && Path.IsPathFullyQualified(r.Path) && !string.IsNullOrWhiteSpace(r.Name))
                .DistinctBy(r=>r.Path, Paths).Take(12).ToArray();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { return []; }
    }

    public void Remember(string path,Project? model) =>
        RememberEntry(path,model==null?null:new(path,model.Network.Name,DateTimeOffset.Now,model.Network.Links.Length){Kind="Rohrnetz"});

    public void RememberBuilding(string path,FloorBuilding building)
    {
        int count=building.Rooms.Length+(building.Layout?.Levels.Sum(l=>l.Draft?.Rooms.Length??0)??0);
        RememberEntry(path,new(path,building.Name,DateTimeOffset.Now,count){Kind="Gebäude"});
    }

    void RememberEntry(string path,Recent? item)
    {
        var list=Read().Where(r=>!Paths.Equals(path,r.Path)).ToList();
        if(item!=null)list.Insert(0,item);
        Directory.CreateDirectory(directory);
        AtomicWrite(index,JsonSerializer.SerializeToUtf8Bytes(list.Take(12),Engine.Json),true);
    }

    public StudioPreferences ReadStudio()
    {
        try
        {
            var value=Engine.Parse<StudioPreferences>(Engine.Read(Path.Combine(directory,"studio.json")));
            return value.InspectorWidth is >=260 and <=470 ? value : value with {InspectorWidth=340};
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return new(false,false,340);}
    }

    public void StoreStudio(StudioPreferences value)
    {
        Directory.CreateDirectory(directory);
        AtomicWrite(Path.Combine(directory,"studio.json"),JsonSerializer.SerializeToUtf8Bytes(value,Engine.Json),true);
    }

    public static string Fingerprint(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));

    public static void CheckRevision(string? path,string? original)
    {
        if(original!=null && (path==null || !File.Exists(path) || original!=Fingerprint(Engine.Read(path))))
            throw new IOException("Die Projektdatei wurde extern geändert oder verschoben. Bitte eine Kopie speichern.");
    }

    public static string Save(string path,Project model,string? original) =>
        SaveDocument(path,Drafts.Prepare(model),original);

    public static string Save(string path,FloorBuilding model,string? original) =>
        SaveDocument(path,model,original);

    static string SaveDocument<T>(string path,T model,string? original)
    {
        if(!ProjectFormat.IsCurrent(path))
            throw new InvalidDataException("Bitte die Dateiendung .lpfg verwenden.");
        var data=JsonSerializer.SerializeToUtf8Bytes(model,Engine.Json);
        if(data.Length>4_194_304)throw new IOException("Projekt über 4 MiB. Bitte die Referenzgeometrie vereinfachen.");
        CheckRevision(path,original);
        AtomicWrite(path,data,original!=null,original);
        return Fingerprint(data);
    }

    static void AtomicWrite(string path,byte[] data,bool overwrite,string? original=null)
    {
        string temp=Path.Combine(Path.GetDirectoryName(path)!, $".loopforge-{Guid.NewGuid():N}.tmp");
        try
        {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
            {
                file.Write(data);
                file.Flush(true);
            }
            LocalFiles.PublishFile(temp,path,overwrite,()=>CheckRevision(path,original));
        }
        finally { if(File.Exists(temp))File.Delete(temp); }
    }
}
