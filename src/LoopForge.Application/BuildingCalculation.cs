using LoopForge.Core;

namespace LoopForge.Application;

public static class BuildingCalculation
{
    public static string StatusLabel(BuildingFloorResult result) => result.CalculationState switch
    {
        "LoadOnly"=>"Heizlast berechnet",
        "PartialRouting"=>"Verlegung prüfen",
        "HydraulicsPending"=>"Hydraulik offen",
        "HydraulicsReview"=>"Hydraulik prüfen",
        "UnderCapacity"=>"Unterdeckung",
        "Calculated"=>"Auslegung berechnet",
        _=>"Berechnung prüfen"
    };

    public static string HeatWarning(Diagnostic issue,DistributionResult study)
    {
        if(issue.Code=="thermal.receiver")return $"{issue.Component} · Rücklauf erreicht oder unterschreitet die Temperatur des Wärmeempfängers.";
        if(issue.Code=="source.capacity" && study.Network.Links.OfType<Source>().Single() is {} source &&
            study.Heat.Links.SingleOrDefault(x=>x.Id==source.Id) is {} supply)
            return $"Erzeuger · {supply.HeatAddedW:N0} W benötigt, {source.CapacityW:N0} W verfügbar. Vorlauf nicht gesichert.";
        return $"Wärmebilanz prüfen · {issue.Component} · {issue.Code}";
    }

    public static string DistributionLabel(DistributionResult study)
    {
        string mode=study.Exhaustive?"Vollständige Suche":"Lokale Suche · kein Optimalitätsnachweis";
        string balance=study.Balance.Status==Status.FEASIBLE?"Flussziele erreicht":"Flussziele verfehlt";
        string heat=study.Heat.Status==Status.FEASIBLE?"Energiebilanz geschlossen":
            study.Heat.Diagnostics.Any(i=>i.Code=="source.capacity")?"Erzeugerleistung prüfen":
            study.Heat.Diagnostics.Any(i=>i.Code=="thermal.receiver")?"Rücklauf zu kalt":"Wärmebilanz prüfen";
        return $"{balance} · {heat} · {mode}";
    }

    public static BuildingHeatLoadResult Calculate(FloorBuilding project)
    {
        ModelSync.CheckGeometry(project);
        ModelNotices.Local.Check(project);
        return BuildingHeatLoad.CalculateChecked(project);
    }

    public static StoreyHeatLoad Select(BuildingHeatLoadResult loads,string? id)
    {
        if (id==null && loads.Storeys.Length==1) return loads.Storeys[0];
        return loads.Storeys.SingleOrDefault(l=>l.Id==id) ??
            throw new InvalidDataException("Geschoss wählen · "+string.Join(", ",loads.Storeys.Select(l=>l.Id)));
    }

    public static BuildingFloorResult Design(BuildingHeatLoadResult loads,string? id,CircuitObjective? objective=null)
    {
        ModelNotices.Local.Check(loads.Input);
        var level=Select(loads,id);
        return BuildingFloor.DesignStorey(loads,level.Id,objective);
    }
}
