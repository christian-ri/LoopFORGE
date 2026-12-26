using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using LoopForge.Core;

namespace LoopForge.Application;

public sealed record InputFact(string Path,string? Value,string Fingerprint,EvidenceStatus Status,string? Source,
    string? Reviewer,DateTimeOffset? RecordedAt,bool Outdated);

// EVD-01 / PHY-002. Inventory the input contract, including omitted false/zero defaults.
// Do not inventory calculated getters, hydrated local catalogs, signatures or solved states.
public static class InputEvidence
{
    static readonly JsonSerializerOptions Options=InputOptions();
    static JsonSerializerOptions InputOptions()
    {
        var resolver=new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(type=>{
            foreach(var p in type.Properties)
            {
                if(p.Get==null || p.Set==null) p.ShouldSerialize=(_,_)=>false;
                else p.ShouldSerialize=(_,value)=>value!=null;
            }
        });
        return new(Engine.Json){TypeInfoResolver=resolver,WriteIndented=false};
    }

    static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    static string Token(string key)=>key.Replace("~","~0").Replace("/","~1");

    public static InputFact[] Inspect(FloorBuilding p)
    {
        var model=p with {Evidence=null,ProcedureB=p.ProcedureB??new()};
        return Read(JsonSerializer.SerializeToElement(model,Options),p.Evidence,p.EnvelopeSource?.Frame==null?null:
            "Revit · "+p.SourceDocument+" · "+ModelSync.Revision(p),
            p.IfcSource is {} source?"IFC · "+source.ProjectId+" · "+source.Revision:null);
    }

    public static InputFact[] Inspect(Project p)=>Read(JsonSerializer.SerializeToElement(p with {Evidence=null},Options),
        p.Evidence,null);

    static InputFact[] Read(JsonElement root,EvidenceMark[]? marks,string? revit,string? ifc=null)
    {
        var index=new Dictionary<string,EvidenceMark>(StringComparer.Ordinal);
        foreach(var m in marks??[])
            if(m==null || string.IsNullOrWhiteSpace(m.Path) || !index.TryAdd(m.Path,m))
                throw new InvalidDataException("Doppelter oder ungültiger Eingabebeleg.");
        var facts=new List<InputFact>();
        void Add(string path,string? value,string owner)
        {
            string key=Hash(JsonSerializer.Serialize(new[]{path,owner,value}));
            index.TryGetValue(path,out var m);
            bool valid=m!=null && value!=null && m.Fingerprint==key && m.RecordedAt!=default &&
                (m.Status==EvidenceStatus.Assumed || (!string.IsNullOrWhiteSpace(m.Source) &&
                 (m.Status==EvidenceStatus.Sourced || m.Status==EvidenceStatus.Reviewed && !string.IsNullOrWhiteSpace(m.Reviewer))));
            string? source=path.StartsWith("/envelopeSource/",StringComparison.Ordinal) || path=="/sourceDocument"?revit:
                path.StartsWith("/ifcSource/elements/",StringComparison.Ordinal)?ifc:null;
            facts.Add(valid
                ? new(path,value,key,m!.Status,m.Source,m.Reviewer,m.RecordedAt,false)
                : new(path,value,key,source==null?EvidenceStatus.Assumed:EvidenceStatus.Sourced,source,null,null,m!=null));
        }
        void Walk(JsonElement item,string path,string owner,bool member=false)
        {
            if(item.ValueKind==JsonValueKind.Object)
            {
                var fields=item.EnumerateObject().ToArray();
                var identity=fields.Where(f=>f.Name is "id" or "storeyId" or "modelElement" or "modelRevision" or
                    "uniqueId" or "revision" or "typeId" or "article" or "roomId" or "wallId" or "sourceDocument" or
                    "modelHostId" or "elementId" or "parentWallId").ToArray();
                if(identity.Length>0) owner=Hash(owner+string.Join("\n",identity.Select(i=>i.ToString())));
                else if(member)owner=Hash(owner+item.GetRawText());
                foreach(var field in fields)
                    Walk(field.Value,path+"/"+Token(field.Name),owner);
                if(item.TryGetProperty("setpointC",out _) && item.TryGetProperty("outline",out _))
                {
                    bool has=item.TryGetProperty("loadInputs",out var load);
                    foreach(var name in new[]{"bridgeWK","pickupW"})
                        if(!has || !load.TryGetProperty(name,out _))Add(path+"/loadInputs/"+name,null,owner);
                }
                if(path=="/procedureB")
                    foreach(var field in typeof(ProcedureBInputs).GetProperties())
                    {
                        var name=JsonNamingPolicy.CamelCase.ConvertName(field.Name);
                        if(!item.TryGetProperty(name,out _))Add(path+"/"+name,null,owner);
                    }
            }
            else if(path.EndsWith("/underlay/image",StringComparison.Ordinal) ||
                path.EndsWith("/underlay/curves",StringComparison.Ordinal))
                Add(path,"SHA256 "+Hash(item.GetRawText()),owner);
            else if(item.ValueKind==JsonValueKind.Array)
            {
                int i=0;
                foreach(var child in item.EnumerateArray())Walk(child,path+"/"+i++,owner,true);
            }
            else if(item.ValueKind!=JsonValueKind.Null)
                Add(path,item.ValueKind==JsonValueKind.String?item.GetString():item.GetRawText(),owner);
        }
        Walk(root,"","");
        return [..facts];
    }

    // A changed value cannot inherit a review from a stale dialog. Retain unrelated current evidence.
    public static EvidenceMark[] Update(InputFact[] current,IEnumerable<InputFact> selection,EvidenceStatus status,
        string? reference,string? reviewer)
    {
        string source=reference?.Trim()??"";
        string? person=status==EvidenceStatus.Reviewed?reviewer?.Trim():null;
        if(!Enum.IsDefined(status) || (status!=EvidenceStatus.Assumed && source.Length==0) ||
            (status==EvidenceStatus.Reviewed && string.IsNullOrEmpty(person)))
            throw new InvalidDataException("Quelle und bei Prüfung den Namen der prüfenden Person angeben.");
        var pending=selection.ToDictionary(f=>f.Path);
        if(pending.Count==0)throw new InvalidDataException("Mindestens einen Wert auswählen.");
        var entries=new List<EvidenceMark>();
        var now=DateTimeOffset.UtcNow;
        foreach(var f in current)
        {
            if(pending.Remove(f.Path,out var before))
            {
                if(before!=f || string.IsNullOrWhiteSpace(f.Value))throw new InvalidDataException("Wert fehlt oder wurde inzwischen verändert.");
                entries.Add(new(f.Path,f.Fingerprint,status,source,person,now));
            }
            else if(f.RecordedAt is {} date)
                entries.Add(new(f.Path,f.Fingerprint,f.Status,f.Source??"",f.Reviewer,date));
        }
        if(pending.Count>0)throw new InvalidDataException("Eingabe nicht mehr vorhanden.");
        return [..entries];
    }

    public static void Write(string directory,InputFact[] inputs)
    {
        Engine.WriteNew(Path.Combine(directory,"evidence.json"),JsonSerializer.Serialize(new {
            SchemaVersion=1,EngineeringApproval=Status.NOT_VERIFIED,Inputs=inputs},Engine.Json));
    }
}
