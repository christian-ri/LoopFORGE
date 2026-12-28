using System.IO.Compression;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public static class PanelLibrary
{
    sealed record Index(int SchemaVersion,PanelSource[] Products);
    sealed record Review(int SchemaVersion,string IndexSha256,Dictionary<string,PanelAudit> Rows);
    // Pin the reviewed cross-check as well as the complete uncompressed catalog payload.
    const string AuditHash="0C210370A5C9A1CAEE5240FC2985C8D48D2B138A66829EE6FE2F86B7901B5F9D";
    static string Hash(byte[] bytes)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    static readonly Lazy<PanelSource[]> cache=new(Load);

    internal static string CatalogPath
    {
        get
        {
            if(Environment.GetEnvironmentVariable("LOOPFORGE_PANEL_CATALOG") is {Length:>0} path)
                return Path.GetFullPath(path);
            string root=OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Library","Application Support")
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(root,"LoopFORGE","artifacts","catalog","panels.json.gz");
        }
    }

    static PanelSource[] Load()
    {
        var path=CatalogPath;
        if(!File.Exists(path))return [];
        using var stream=File.OpenRead(path);
        using var gzip=new GZipStream(stream,CompressionMode.Decompress);
        using var json=new MemoryStream();
        var buffer=new byte[65536];
        int length;
        while((length=gzip.Read(buffer))!=0)
        {
            if(json.Length+length>32*1024*1024)throw new InvalidDataException("Produktindex zu groß.");
            json.Write(buffer,0,length);
        }
        var payload=json.ToArray();
        var index=JsonSerializer.Deserialize<Index>(payload,Engine.Json);
        if(index is not {SchemaVersion:1,Products.Length:>0} ||
            index.Products.Any(x=>x==null || x.Audit!=null || string.IsNullOrWhiteSpace(x.Id) || x.SourceSha256 is not {Length:64} ||
                x.SourceLine<1 || x.WidthM<=0 || x.HeightM<=0 || x.DepthM<=0 || x.RatedWatts<=0 ||
                x.RatedExcessK!=50 || x.Exponent<=0 || x.MinimumExcessK!=null || x.MaximumExcessK!=null ||
                x.ResistancePaS2M6!=null) || index.Products.DistinctBy(x=>x.Id).Count()!=index.Products.Length)
            throw new InvalidDataException("Unbekannter oder beschädigter Produktindex.");
        var file=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!,"panel-audit.json");
        if(!File.Exists(file) || !LocalPanelAuditConverter.Available)return index.Products;
        var bytes=Engine.Read(file);
        if(Hash(bytes)!=AuditHash)return index.Products;
        var audit=JsonSerializer.Deserialize<Review>(bytes,Engine.Json);
        if(audit is not {SchemaVersion:1} || !Hash(payload).Equals(audit.IndexSha256,StringComparison.OrdinalIgnoreCase))
            return index.Products;
        return index.Products.Select(p=>p with {Audit=audit.Rows.GetValueOrDefault(p.Id)}).ToArray();
    }

    public static int Count=>cache.Value.Length;
    public static int ReviewedCount=>cache.Value.Count(p=>PanelConversion.Grid(p)!=null);

    // Explicit, non-destructive upgrade of matching old drafts. Never overwrite manual curves or dimensions.
    public static (FloorBuilding Candidate,int Changes) ReviewDrafts(FloorBuilding project)
    {
        var panels=cache.Value.ToDictionary(x=>x.Id);
        int changes=0;
        RadiatorGroup Update(RadiatorGroup group)
        {
            var input=group.Input;
            if(input.Catalog is not {Audit:null} old || !panels.TryGetValue(old.Id,out var current) ||
                PanelConversion.Grid(current)==null || old!=(current with {Audit=null}) ||
                (input with {Resistance=null,Ports=null})!=old.Select(input.Count,input.ViaHeader))return group;
            changes++;
            return group with {Input=current.Select(input.Count,input.ViaHeader) with {Resistance=input.Resistance,Ports=input.Ports}};
        }
        var rooms=project.Rooms.Select(room=>{
            if(room.Heating is not {} heating)return room;
            int before=changes;
            var groups=heating.Groups().Select(Update).ToArray();
            return before==changes?room:room with {Heating=RoomHeating.Compose(heating.FloorShare,heating.ReserveFraction,groups)};
        }).ToArray();
        return (changes==0?project:project with {Rooms=rooms},changes);
    }
    public static IEnumerable<PanelSource> Find(string query)
    {
        var terms=query.Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return cache.Value.Where(p=>terms.All(t=>p.Label.Contains(t,StringComparison.OrdinalIgnoreCase) ||
            p.Id.Equals(t,StringComparison.OrdinalIgnoreCase)));
    }
}
