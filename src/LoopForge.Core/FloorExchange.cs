namespace LoopForge.Core;

// UFH-006: uniform mean surface, prescribed effective radiant enclosure, SI units.
public record FloorExchange(string Source,double ConvectionWM2K,double Emissivity,double RadiantK,
    bool FixedReturn=false)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool MeanFloorCurve {get;init;}

    public static FloorExchange Screening(double roomC,bool fixedReturn=false)=>
        new("UFH-019 · Uponor, Klett-Auslegung · mittlere Fußbodentemperatur, Vorplanung",0,0,roomC+273.15,fixedReturn)
        {MeanFloorCurve=true};

    const double Sigma=5.670374419e-8; // W/(m² K⁴), rulebook S18

    internal void Validate()
    {
        if(string.IsNullOrWhiteSpace(Source) || !double.IsFinite(ConvectionWM2K) ||
            ConvectionWM2K<0 || Emissivity is not (>=0 and <=1) ||
            (MeanFloorCurve?ConvectionWM2K!=0||Emissivity!=0:ConvectionWM2K==0&&Emissivity==0) || RadiantK is not (>=233.15 and <=333.15))
            throw new InvalidDataException("Wärmeübergang, Emissionsgrad, Strahlungstemperatur und Quelle prüfen.");
    }

    public double? MeanSurfaceK(double fluxWM2,double airK,double limitK)
    {
        Validate();
        if(!Validation.Positive(fluxWM2) || airK is not (>=233.15 and <=333.15) ||
           !double.IsFinite(limitK) || limitK<airK)return null;
        if(MeanFloorCurve)
        {
            // UFH-019. Total upward flux, no second convection or radiation path.
            // https://www.uponor.com/de-de/unternehmen/presse/fachbeitraege/fa-uponor-klett-auslegung
            double mean=airK+Math.Pow(fluxWM2/8.92,1/1.1);
            return mean<=limitK?mean:null;
        }
        double Flux(double t)=>ConvectionWM2K*(t-airK)+
            Emissivity*Sigma*(t-RadiantK)*(t+RadiantK)*(t*t+RadiantK*RadiantK);
        double lo=Math.Min(airK,RadiantK),hi=limitK;
        if(Flux(hi)<fluxWM2)return null;
        for(int i=0;i<64 && Math.BitIncrement(lo)<hi;i++)
        {
            double mid=(lo+hi)/2;
            if(Flux(mid)<fluxWM2)lo=mid;
            else hi=mid;
        }
        return hi;
    }
}

// LOAD-005/008, UFH-003/009. Contacts are already disjoint in the room model.
public record LowerContact(string RoomId,PlanBox[] Outline,double RoomC,double TransferWM2)
{
    public double Area(PlanBox panel)=>Outline.Sum(panel.Overlap);
}

public record FloorTransfer(string FromStorey,string FromRoom,string Circuit,string ToRoom,
    double AreaM2,double ReplacedW,double DownwardW);

internal static class FloorAccounting
{
    internal static double Credit(RoomLoss loss,IEnumerable<PlanBox> panels)
    {
        double watts=0;
        foreach(var panel in panels)
        {
            double free=panel.Area;
            foreach(var contact in loss.LowerContacts)
            {
                double area=contact.Area(panel);
                free-=area;
                watts+=area*Math.Max(0,contact.TransferWM2);
            }
            watts+=Math.Max(0,free)*Math.Max(0,loss.FreeFloorWM2);
        }
        return watts;
    }

    internal static IEnumerable<FloorTransfer> Transfers(BuildingFloorResult upper)
    {
        foreach(var room in upper.Rooms)
        foreach(var circuit in room.Runs)
        foreach(var contact in room.Loss.LowerContacts)
        {
            double area=contact.Area(circuit.Panel);
            if(area<=0)continue;
            yield return new(upper.StoreyId!,room.Input.Id,circuit.Id,contact.RoomId,area,
                area*contact.TransferWM2,circuit.DownW*area/circuit.Panel.Area);
        }
    }
}
