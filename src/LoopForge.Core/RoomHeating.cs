using System.Text.Json.Serialization;

namespace LoopForge.Core;

public record RadiatorGroup(string Id,EmitterInput Input);
public record RadiatorDuty(string Id,string Model,int Count,double? CapacityW,double? FlowM3S,double? DropPa,string? Issue)
{
    public double? RequestedW {get;init;}
    public double? LoadW {get;init;}
    public double? ExcessW=>LoadW is double load && RequestedW is double requested
        ?Math.Max(0,load-requested):null;
    public double? ReturnC {get;init;}
}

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
public record RadiatorLayout(int Count, bool ViaHeader, double WidthM, double HeightM, double DepthM)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public RadiatorPorts? Ports {get;init;}
}
public record RoomHeatingResult(double FloorTargetW,double FloorCreditedW,double RadiatorTargetW,double? RadiatorAvailableW,
    double? RadiatorFlowM3S,double? RadiatorDropPa,double UnmetW,string? Issue)
{
    public RadiatorDuty[] Duties {get;init;}=[];
    public double? RadiatorDutyW=>Duties.Any(d=>d.LoadW.HasValue)?Duties.Sum(d=>d.LoadW):null;
    public double? RadiatorExcessW=>RadiatorDutyW is double duty?Math.Max(0,duty-RadiatorTargetW):null;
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
    public static double? Capacity(RadiatorSelection product,double supply,double ret,double setpoint,PanelGrid? local=null)
    {
        if(!(supply>ret && ret>setpoint))return null;
        double excess,reference;
        if(product.Grid is {} grid)
        {
            if(local==null || local.Id!=grid || !Validation.Positive(local.ReferenceK))return null;
            var point=new PanelPoint(supply,ret,setpoint);
            if(point==local.Rating)return product.RatedWatts;
            if(!local.Points.Contains(point))return null;
            excess=SurfaceCircuit.LogMean(supply-setpoint,ret-setpoint);
            reference=local.ReferenceK;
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

    // RAD-002: return temperature at which one radiator emits exactly the required output.
    // Manual arithmetic curves only. Manufacturer grids list discrete temperatures and are not interpolated.
    public static double? ReturnFor(RadiatorSelection product,double supply,double setpoint,double watts)
    {
        if(product.Grid!=null || !(watts>0))return null;
        double excess=product.RatedExcessK*Math.Pow(watts/product.RatedWatts,1/product.Exponent);
        double ret=2*(setpoint+excess)-supply;
        return excess>=product.MinimumExcessK && excess<=product.MaximumExcessK && ret>setpoint && ret<supply?ret:null;
    }

    // RAD-001/002, THM-002. Discrete design selection, never an interpolation or a solved valve.
    public static (double LoadW,double ReturnC)? CatalogPoint(RadiatorSelection product,PanelGrid? local,
        double supplyC,double projectReturnC,double roomC,double requestedW)
    {
        if(product.Grid==null || local==null || !Validation.Positive(requestedW) ||
            Capacity(product,supplyC,projectReturnC,roomC,local) is not double rated)return null;
        var best=(LoadW:rated,ReturnC:projectReturnC);
        if(requestedW>=rated)return best;
        foreach(var point in local.Points.Append(local.Rating))
        {
            if(point.SupplyC!=supplyC || point.RoomC!=roomC || point.ReturnC>=projectReturnC)continue;
            if(Capacity(product,supplyC,point.ReturnC,roomC,local) is double watts &&
                watts>=requestedW && (watts<best.LoadW || watts==best.LoadW && point.ReturnC<best.ReturnC))
                best=(watts,point.ReturnC);
        }
        return best;
    }

    public static RoomHeatingResult Evaluate(FloorBuilding building,RoomFloor room)
    {
        var plan=room.Input.Heating;
        Validate(plan);
        var remaining=room.RadiatorTargetW;
        var duties=new List<RadiatorDuty>();
        double total=(plan?.Groups()??[]).Sum(g=>{
            var p=g.Id=="HK"?plan!.Radiator:g.Input.Resolve(plan!.FloorShare).Radiator;
            return p==null?0:(Capacity(p,building.FlowC,building.ReturnC,room.Input.SetpointC,g.Input.Catalog?.Audit?.LocalGrid)??0)*g.Input.Count;});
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
            if(Capacity(product,building.FlowC,building.ReturnC,room.Input.SetpointC,input.Catalog?.Audit?.LocalGrid) is not double watts)
            {
                duties.Add(new(group.Id,model,input.Count,null,null,null,product.Grid==null?"Betriebspunkt liegt außerhalb der angegebenen Kennlinie.":
                    input.Catalog?.Audit?.LocalGrid==null?"Lokales Herstellerraster fehlt oder wurde verändert.":"Temperaturkombination nicht im geprüften Herstellerraster."));
                continue;
            }
            // UFH-009, THM-002: at rest there is no water-side duty or defined outlet temperature.
            if(remaining==0)
            {
                duties.Add(new(group.Id,model,input.Count,watts*input.Count,0,
                    product.ResistancePaS2M6.HasValue?0:null,null){LoadW=0,RequestedW=0});
                continue;
            }
            // RAD-002/003, THM-002. Allocate before capping so the shortfall stays visible.
            double requested=remaining*(watts/total);
            double unit=Math.Min(watts,requested);
            var selected=CatalogPoint(product,input.Catalog?.Audit?.LocalGrid,building.FlowC,
                building.ReturnC,room.Input.SetpointC,unit);
            double? ret=selected?.ReturnC??ReturnFor(product,building.FlowC,room.Input.SetpointC,unit);
            double load=selected?.LoadW??(ret.HasValue?unit:watts), back=ret??building.ReturnC;
            double flow=Hydraulics.DesignFlow(building.Fluid,new(load,building.FlowC-back));
            double? drop=product.ResistancePaS2M6*flow*flow;
            var notes=new List<string>();
            if(selected!=null && load>requested)
                notes.Add($"Herstellerraster · {back:G} °C Rücklauf · {(load-requested)*input.Count:N1} W über Bedarf. Ventilbetrieb prüfen.");
            else if(ret==null && unit>0 && unit<watts)notes.Add("Volumenstrom nicht auf den Raumbedarf reduziert.");
            if(drop==null)notes.Add("Heizkörperwiderstand nicht angegeben.");
            duties.Add(new(group.Id,model,input.Count,watts*input.Count,flow*input.Count,drop,
                notes.Count==0?null:string.Join(" ",notes)){RequestedW=requested*input.Count,LoadW=load*input.Count,ReturnC=back});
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
