using System.Text.Json.Serialization;

namespace LoopForge.Core;

// Immutable supplier evidence. No implicit operating envelope or conversion into verified product data.
public sealed record PanelSource(string Id,string Brand,string Series,string Variant,double WidthM,double HeightM,
    double DepthM,double RatedWatts,double RatedExcessK,double Exponent,double? MinimumExcessK,double? MaximumExcessK,
    double? ResistancePaS2M6,string SourceSha256,int SourceLine,string Revision)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public PanelAudit? Audit {get;init;}
    [JsonIgnore] public string Model=>$"{Brand} {Series} {(Variant.StartsWith("Typ ",StringComparison.Ordinal)?"":"Typ ")}{Variant}";
    [JsonIgnore] public string Label=>$"{Model} · {WidthM*1000:0} × {HeightM*1000:0} × {DepthM*1000:0} mm · {RatedWatts:0.##} W";
    [JsonIgnore] public string Reference=>$"{Brand} VDI 3805/6 · {Revision} · {Id} · Z. {SourceLine}"+
        (Audit==null?"":$" · {Audit.Article} · {Audit.Note}");
    public EmitterInput Select(int count,bool viaHeader)=>new(Model,Reference,RatedWatts,RatedExcessK,Exponent,
        null,null,null,count,viaHeader,WidthM,HeightM,DepthM,this);
}

public sealed record EmitterInput(string? Product,string? Source,double? Watts,double? Excess,double? Exponent,
    double? Minimum,double? Maximum,double? Resistance,int Count,bool ViaHeader,double? WidthM,double? HeightM,
    double? DepthM,PanelSource? Catalog)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public RadiatorPorts? Ports {get;init;}

    public static EmitterInput From(RoomHeating? heating)
    {
        if(heating?.Draft is {} draft)return draft;
        var p=heating?.Radiator;
        var layout=heating?.Layout;
        return new(p?.ProductId,p?.Evidence,p?.RatedWatts,p?.RatedExcessK,p?.Exponent,p?.MinimumExcessK,p?.MaximumExcessK,
            p?.ResistancePaS2M6,layout?.Count??1,layout?.ViaHeader??false,layout?.WidthM,layout?.HeightM,layout?.DepthM,heating?.Catalog){Ports=layout?.Ports};
    }

    public RoomHeating Resolve(double share)
    {
        if(Count is <1 or >40 || share is not (>=0 and <=1))throw new InvalidDataException("Anzahl und Bodenanteil prüfen.");
        if(new[]{Watts,Excess,Exponent,Minimum,Maximum,Resistance,WidthM,HeightM,DepthM}.Any(v=>v is double x && !Validation.Positive(x)))
            throw new InvalidDataException("Fehlende Kennwerte leer lassen. Angegebene Werte müssen positiv sein.");
        bool sized=WidthM.HasValue && HeightM.HasValue && DepthM.HasValue;
        bool needsSize=Ports!=null && Ports!=new RadiatorPorts() || ViaHeader || Count>1 || WidthM.HasValue || HeightM.HasValue || DepthM.HasValue;
        if(Catalog?.Audit!=null && (Minimum!=null || Maximum!=null) && Source==Catalog.Reference)
            throw new InvalidDataException("Für eine manuelle Kennlinie eine eigenständige Quelle angeben. Sonst Min. und Max. leer lassen.");
        var grid=Catalog is {} c && Minimum==null && Maximum==null && Source==c.Reference &&
            PanelConversion.Matches(c,Product,Watts,Excess,Exponent,WidthM,HeightM,DepthM)?PanelConversion.Grid(c):null;
        if(string.IsNullOrWhiteSpace(Product) || string.IsNullOrWhiteSpace(Source) || Watts==null || Excess==null ||
            Exponent==null || grid==null && (Minimum==null || Maximum==null) || (needsSize && !sized))
            return new(share,null){Draft=this};
        var selected=new RadiatorSelection(Product.Trim(),Source.Trim(),Watts.Value,Excess.Value,Exponent.Value,
            Minimum,Maximum,Resistance){Grid=grid};
        var heating=new RoomHeating(share,selected){Catalog=Catalog,Layout=sized?
            new(Count,ViaHeader,WidthM!.Value,HeightM!.Value,DepthM!.Value){Ports=Ports}:null};
        RoomHeatingDesign.Validate(heating);
        return heating;
    }
}
