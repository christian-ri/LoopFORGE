using LoopForge.Core;

namespace LoopForge.Application;

public static class BuildingCalculation
{
    public static string StatusLabel(BuildingFloorResult result) => result.CalculationState switch
    {
        "LoadOnly"=>"Heizlast berechnet",
        "PartialRouting"=>"Verlegung prüfen",
        "HydraulicsPending"=>"Hydraulik offen",
        "UnderCapacity"=>"Unterdeckung",
        "Calculated"=>"Auslegung berechnet",
        _=>"Berechnung prüfen"
    };

    public static BuildingHeatLoadResult Calculate(FloorBuilding project) =>
        BuildingHeatLoad.CalculateChecked(project);

    public static StoreyHeatLoad Select(BuildingHeatLoadResult loads,string? id)
    {
        if (id==null && loads.Storeys.Length==1) return loads.Storeys[0];
        return loads.Storeys.SingleOrDefault(l=>l.Id==id) ??
            throw new InvalidDataException("Geschoss wählen · "+string.Join(", ",loads.Storeys.Select(l=>l.Id)));
    }

    public static BuildingFloorResult Design(BuildingHeatLoadResult loads,string? id,CircuitObjective? objective=null)
    {
        var level=Select(loads,id);
        return BuildingFloor.DesignStorey(loads,level.Id,objective);
    }
}
