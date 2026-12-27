using LoopForge.Core;

namespace LoopForge.Application;

public sealed record DeliveryReview(TemperatureDuty? Point,string? Problem)
{
    public RoomDelivery? Find(string roomId)=>Point?.Rooms.Single(x=>x.Id==roomId);
}

public enum PlanningStage { Building, Rooms, Emitters, Results, Documents }
public sealed record GuideState(FloorBuilding Input,string Level,BuildingHeatLoadResult? Loads,
    BuildingFloorResult? Design,PlanningStage Attention,string? Reason)
{
    public bool Matches(FloorBuilding snapshot,string level)=>ReferenceEquals(Input,snapshot) && Level==level;
    public BuildingFloorResult? Active=>Design??Loads?.Storeys.Single(x=>x.Id==Level).Study;
}

// UX-07. A presentation workflow over the existing use cases. Never adjust an engineering input here.
public static class PlanningGuide
{
    public static string Label(PlanningStage step)=>step switch
    {
        PlanningStage.Building=>"Gebäude",PlanningStage.Rooms=>"Räume",PlanningStage.Emitters=>"Heizflächen",
        PlanningStage.Results=>"Ergebnisse",PlanningStage.Documents=>"Dokumente",_=>throw new ArgumentOutOfRangeException(nameof(step))
    };

    public static FloorRoom WithFloorShare(FloorRoom room,double share)
    {
        var heating=room.Heating is {} previous?previous with {FloorShare=share}:new RoomHeating(share,null);
        RoomHeatingDesign.Validate(heating);
        return room with {Heating=heating};
    }

    public static GuideState Evaluate(FloorBuilding input,string level,CancellationToken cancel=default)
    {
        cancel.ThrowIfCancellationRequested();
        ModelSync.CheckGeometry(input);
        ModelNotices.Local.Check(input);
        var layout=input.Layout??BuildingLayout.Default();
        layout.Validate();
        if(!layout.Levels.Any(l=>l.Id==level))throw new InvalidDataException("Geschoss nicht gefunden.");
        if(input.Site==null)return new(input,level,null,null,PlanningStage.Building,"Standort und Auslegungstemperatur ergänzen.");
        var empty=layout.Levels.FirstOrDefault(l=>layout.Project(input,l.Id).Rooms.Length==0);
        if(empty!=null)return new(input,level,null,null,PlanningStage.Rooms,empty.Name+" · Räume im Grundriss erfassen.");
        if(!IfcReview.Current(input))return new(input,level,null,null,PlanningStage.Building,IfcReview.Message);
        if(input.EnvelopeSource!=null && !input.ReviewedModelAssumptions && input.Rooms.Any(r=>r.ExternalLoad==null))
            return new(input,level,null,null,PlanningStage.Building,"Revit-Hülle und Randbedingungen unter Standort & Klima prüfen.");
        BuildingHeatLoadResult loads;
        try {loads=BuildingCalculation.Calculate(input);}
        catch(Exception ex) when(ex is InvalidDataException or EngineeringException)
        {
            return new(input,level,null,null,PlanningStage.Rooms,ex.Message);
        }
        cancel.ThrowIfCancellationRequested();
        BuildingFloorResult design;
        try {design=BuildingCalculation.Design(loads,level);}
        catch(Exception ex) when(ex is InvalidDataException or EngineeringException)
        {
            ModelNotices.Local.Check(input);
            return new(input,level,loads,null,PlanningStage.Emitters,ex.Message);
        }
        cancel.ThrowIfCancellationRequested();
        ModelNotices.Local.Check(input);
        var attention=Describe(design);
        return new(input,level,loads,design,attention.Step,attention.Reason);
    }

    // A guide render must not rerun the energy balance for every row or stage.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BuildingFloorResult,DeliveryReview> Reviews=new();
    public static DeliveryReview Delivery(BuildingFloorResult design)=>Reviews.GetValue(design,snapshot=>{
        if(snapshot.DistributionStudy is not {} study)return new(null,snapshot.DistributionIssue);
        try
        {
            var point=TemperatureOperatingPoint.Resolve(snapshot,study.Balance.Result).Duty;
            var missing=point.Rooms.Where(r=>r.UnderTarget).OrderByDescending(r=>r.DeficitW).FirstOrDefault();
            if(missing==null)return new(point,null);
            var name=snapshot.Rooms.Single(r=>r.Input.Id==missing.Id).Input.Name;
            return new(point,$"{name} · Am Betriebspunkt fehlen {missing.DeficitW:G5} W. Durchfluss und Heizfläche prüfen.");
        }
        catch(Exception e) when(e is InvalidDataException or EngineeringException or ArgumentOutOfRangeException)
        {return new(null,"Wärmeabgabe offen · "+e.Message);}
    });

    static bool RoutingOpen(RoomFloor room)=>room.UnroutedM2>0 || room.Runs.Any(c=>!c.CorridorRouted);
    public static RoomFloor? FirstEmitterIssue(BuildingFloorResult design)=>
        design.Rooms.FirstOrDefault(RoutingOpen)??design.Rooms.FirstOrDefault(r=>r.DeficitW>0);

    public static (PlanningStage Step,string? Reason) Describe(BuildingFloorResult design)
    {
        if(FirstEmitterIssue(design) is {} issue)
            return (PlanningStage.Emitters,RoutingOpen(issue)?
                issue.Input.Name+" · Heizflächen, Systemdaten und Zuleitungen prüfen.":
                $"{issue.Input.Name} · {issue.DeficitW:N1} W fehlen. Heizflächen prüfen.");
        if(design.DistributionStudy==null)return (PlanningStage.Emitters,design.DistributionIssue??"Anlage und Anbindungen ergänzen.");
        if(design.CalculationState!="Calculated")return (PlanningStage.Results,BuildingCalculation.DistributionLabel(design.DistributionStudy));
        if(Delivery(design).Problem is {} problem)return (PlanningStage.Results,problem);
        return (PlanningStage.Documents,null);
    }
}
