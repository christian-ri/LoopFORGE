using System.Text.Json.Serialization;

namespace LoopForge.Core;

public record RadiatorGroup(string Id,EmitterInput Input);
public record RadiatorDuty(string Id,string Model,int Count,double? CapacityW,double? FlowM3S,double? DropPa,string? Issue);

public record RadiatorSelection(string ProductId,string Evidence,double RatedWatts,double RatedExcessK,double Exponent,
    double? MinimumExcessK,double? MaximumExcessK,double? ResistancePaS2M6=null)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Grid {get;init;}
}
public record RoomHeating(double FloorShare,RadiatorSelection? Radiator)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RadiatorLayout? Layout { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EmitterInput? Draft { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PanelSource? Catalog { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public double ReserveFraction { get; init; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public RadiatorGroup[]? Additional { get; init; }

    // Preserve the original HK01 branch identifiers and legacy single-group LPFG representation.
    public RadiatorGroup[] Groups() => Radiator==null && Draft==null ? Additional??[] :
        [new("HK",EmitterInput.From(this)),..Additional??[]];

    public static RoomHeating Compose(double share,double reserve,IEnumerable<RadiatorGroup> groups)
    {
        var items=groups.ToArray();
        var primary=items.SingleOrDefault(g=>g.Id=="HK");
        var extra=items.Where(g=>g.Id!="HK").ToArray();
        var plan=(primary?.Input.Resolve(share)??new RoomHeating(share,null)) with {
            ReserveFraction=reserve,Additional=extra.Length==0?null:extra};
        RoomHeatingDesign.Validate(plan);
        return plan;
    }

    public static string NextId(IReadOnlyCollection<RadiatorGroup> groups) =>
        groups.Count==0?"HK":"G"+Guid.NewGuid().ToString("N");
}
public record RadiatorLayout(int Count, bool ViaHeader, double WidthM, double HeightM, double DepthM);
public record RoomHeatingResult(double FloorTargetW,double FloorCreditedW,double RadiatorTargetW,double? RadiatorAvailableW,
    double? RadiatorFlowM3S,double? RadiatorDropPa,double UnmetW,string? Issue)
{
    public RadiatorDuty[] Duties {get;init;}=[];
}

public static class RoomHeatingDesign
{
    public static void Validate(RoomHeating? input)
    {
        if(input==null)return;
        if(input.FloorShare is not (>=0 and <=1))throw new InvalidDataException("Heizlastanteil zwischen 0 und 100 % angeben.");
        if(!double.IsFinite(input.ReserveFraction)||input.ReserveFraction<0)
            throw new InvalidDataException("Leistungszuschlag muss mindestens 0 % betragen.");
        if(input.Additional is {} extra)
        {
            if(extra.Length>40 || extra.Any(g=>g?.Input==null || string.IsNullOrEmpty(g.Id) || g.Id[0]!='G' ||
                !Guid.TryParseExact(g.Id[1..],"N",out _)) || extra.DistinctBy(g=>g.Id).Count()!=extra.Length)
                throw new InvalidDataException("Ungültige oder doppelte Heizkörperposition.");
            foreach(var group in extra)group.Input.Resolve(input.FloorShare);
            if(input.Groups().Sum(g=>g.Input.Count)>40)throw new InvalidDataException("Maximal 40 Heizkörper je Raum.");
        }
        if(input.Layout is {} layout && (layout.Count is <1 or >40 ||
            !new[]{layout.WidthM,layout.HeightM,layout.DepthM}.All(Validation.Positive)))
            throw new InvalidDataException("Anzahl (1–40) und Abmessungen der Heizkörper prüfen.");
        if(input.Draft!=null && (input.Radiator!=null || input.Layout!=null || input.Catalog!=null))
            throw new InvalidDataException("Heizkörperentwurf und aktive Auslegung überschneiden sich.");
        if(input.Radiator is not {} p)return;
        if(string.IsNullOrWhiteSpace(p.ProductId)||string.IsNullOrWhiteSpace(p.Evidence)||
            !new[]{p.RatedWatts,p.RatedExcessK,p.Exponent}.All(Validation.Positive) ||
            (p.Grid==null && (p.MinimumExcessK is not double min || !Validation.Positive(min) ||
                p.MaximumExcessK is not double max || !Validation.Positive(max))) ||
            (p.Grid!=null && (input.Catalog is not {} c || p.Grid!=PanelConversion.Grid(c) ||
                p.MinimumExcessK!=null || p.MaximumExcessK!=null || p.Evidence!=c.Reference || input.Layout is not {} size ||
                !PanelConversion.Matches(c,p.ProductId,p.RatedWatts,p.RatedExcessK,p.Exponent,size.WidthM,size.HeightM,size.DepthM))) ||
            p.MinimumExcessK>p.RatedExcessK||p.RatedExcessK>p.MaximumExcessK||
            p.ResistancePaS2M6 is double k&&!Validation.Positive(k))
            throw new InvalidDataException("Heizkörperkennlinie, Gültigkeitsbereich, Quelle und Widerstand prüfen.");
    }

    // UFH-009: an optional sizing target, independent of the calculated heat loss.
    public static double Target(double loadW,RoomHeating? plan)
    {
        double watts=loadW*(1+(plan?.ReserveFraction??0));
        return double.IsFinite(watts)?watts:throw new InvalidDataException("Auslegungsziel zu groß.");
    }

    // RAD-001: legacy manual arithmetic curves and audited manufacturer conversions are distinct.
    public static double? Capacity(RadiatorSelection product,double supply,double ret,double setpoint)
    {
        if(!(supply>ret && ret>setpoint))return null;
        double excess,reference;
        if(product.Grid is {} grid)
        {
            if(!PanelConversion.Covers(grid,supply,ret,setpoint))return null;
            if(supply==75 && ret==65 && setpoint==20)return product.RatedWatts;
            excess=SurfaceCircuit.LogMean(supply-setpoint,ret-setpoint);
            reference=49.83;
        }
        else
        {
            excess=(supply+ret)/2-setpoint;
            if(product.MinimumExcessK is not double min || product.MaximumExcessK is not double max ||
                excess<min || excess>max)return null;
            reference=product.RatedExcessK;
        }
        double watts=product.RatedWatts*Math.Pow(excess/reference,product.Exponent);
        return double.IsFinite(watts)?watts:throw new InvalidDataException("Heizkörperleistung liegt außerhalb des Zahlenbereichs.");
    }

    public static RoomHeatingResult Evaluate(FloorBuilding building,RoomFloor room)
    {
        var plan=room.Input.Heating;
        Validate(plan);
        var remaining=room.RadiatorTargetW;
        var duties=new List<RadiatorDuty>();
        foreach(var group in plan?.Groups()??[])
        {
            var input=group.Input;
            var model=input.Product??"Heizkörper";
            var product=group.Id=="HK"?plan!.Radiator:input.Resolve(plan!.FloorShare).Radiator;
            if(product==null)
            {
                duties.Add(new(group.Id,model,input.Count,null,null,null,"Entwurf · Kennlinie oder Maße ergänzen."));
                continue;
            }
            if(Capacity(product,building.FlowC,building.ReturnC,room.Input.SetpointC) is not double watts)
            {
                duties.Add(new(group.Id,model,input.Count,null,null,null,product.Grid==null?"Betriebspunkt liegt außerhalb der angegebenen Kennlinie.":"Temperaturkombination nicht im geprüften Herstellerraster."));
                continue;
            }
            // RAD-002, HYD-009: fixed inlet/outlet implies full nominal operating-point flow.
            double flow=Hydraulics.DesignFlow(building.Fluid,new(watts,building.FlowC-building.ReturnC));
            double? drop=product.ResistancePaS2M6*flow*flow;
            duties.Add(new(group.Id,model,input.Count,watts*input.Count,flow*input.Count,drop,
                drop==null?"Heizkörperwiderstand nicht angegeben.":null));
        }
        var active=duties.Where(x=>x.CapacityW.HasValue).ToArray();
        double? capacity=active.Length==0?null:active.Sum(x=>x.CapacityW);
        var issues=duties.Where(x=>x.Issue!=null).Select(x=>x.Model+" · "+x.Issue).ToList();
        if(duties.Count==0 && plan is {FloorShare:<1})issues.Add("Heizkörperdaten fehlen.");
        return new(room.FloorTargetW,room.FloorCreditedW,remaining,capacity,active.Length==0?null:active.Sum(x=>x.FlowM3S),
            duties.Count==1?duties[0].DropPa:null,Math.Max(0,remaining-(capacity??0)),
            issues.Count==0?null:string.Join(" · ",issues)){Duties=[..duties]};
    }
}
