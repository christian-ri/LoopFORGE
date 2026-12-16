namespace LoopForge.Core;

public record RadiatorSelection(string ProductId,string Evidence,double RatedWatts,double RatedExcessK,double Exponent,
    double MinimumExcessK,double MaximumExcessK,double? ResistancePaS2M6=null);
public record RoomHeating(double FloorShare,RadiatorSelection? Radiator);
public record RoomHeatingResult(double FloorTargetW,double FloorCreditedW,double RadiatorTargetW,double? RadiatorAvailableW,
    double? RadiatorFlowM3S,double? RadiatorDropPa,double UnmetW,string? Issue);

public static class RoomHeatingDesign
{
    internal static void Validate(RoomHeating? input)
    {
        if(input==null)return;
        if(input.FloorShare is not (>=0 and <=1))throw new InvalidDataException("Heizlastanteil zwischen 0 und 100 % angeben.");
        if(input.Radiator is not {} p)return;
        if(string.IsNullOrWhiteSpace(p.ProductId)||string.IsNullOrWhiteSpace(p.Evidence)||
            !new[]{p.RatedWatts,p.RatedExcessK,p.MinimumExcessK,p.MaximumExcessK,p.Exponent}.All(Validation.Positive) ||
            p.MinimumExcessK>p.RatedExcessK||p.RatedExcessK>p.MaximumExcessK||
            p.ResistancePaS2M6 is double k&&!Validation.Positive(k))
            throw new InvalidDataException("Heizkörperkennlinie, Gültigkeitsbereich, Quelle und Widerstand prüfen.");
    }

    public static RoomHeatingResult Evaluate(FloorBuilding building,RoomFloor room)
    {
        var allocation=room.Input.Heating;
        Validate(allocation);
        double floorTarget=room.DesignLoadW*(allocation?.FloorShare??1);
        double floorCredit=Math.Min(floorTarget,room.AvailableW);
        double remaining=Math.Max(0,room.DesignLoadW-floorCredit);
        if(allocation?.Radiator is not {} product)
            return new(floorTarget,floorCredit,remaining,null,null,null,remaining,
                allocation is { FloorShare:<1 }?"Heizkörperdaten fehlen.":null);
        double excess=(building.FlowC+building.ReturnC)/2-room.Input.SetpointC;
        if(building.ReturnC<=room.Input.SetpointC||excess<product.MinimumExcessK||excess>product.MaximumExcessK)
            return new(floorTarget,floorCredit,remaining,null,null,null,remaining,"Betriebspunkt liegt außerhalb der angegebenen Kennlinie.");
        double available=product.RatedWatts*Math.Pow(excess/product.RatedExcessK,product.Exponent);
        if(!double.IsFinite(available))throw new InvalidDataException("Heizkörperleistung liegt außerhalb des Zahlenbereichs.");
        double flow=Hydraulics.DesignFlow(building.Fluid,new(Math.Min(remaining,available),building.FlowC-building.ReturnC));
        double? drop=product.ResistancePaS2M6 is double k?k*flow*flow:null;
        return new(floorTarget,floorCredit,remaining,available,flow,drop,Math.Max(0,remaining-available),
            drop==null?"Heizkörperwiderstand nicht angegeben.":null);
    }
}
