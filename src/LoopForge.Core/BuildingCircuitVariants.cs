namespace LoopForge.Core;

public record BuildingCircuitVariant(CircuitObjective Objective, BuildingFloorResult Study)
{
    public double UnroutedM2 => Study.Rooms.Sum(r => r.UnroutedM2);
    public double UnmetW => Study.Rooms.Sum(r => Math.Max(0,-r.CombinedReserveW));
    public double TotalPipeM => Study.Rooms.SelectMany(r => r.Runs).Sum(run => run.LengthM);
    public double PeakPipeDropPa => Study.Rooms.SelectMany(r => r.Runs).Select(run => run.PipeDropPa).DefaultIfEmpty().Max();
}

public static class BuildingCircuitVariants
{
    public static BuildingCircuitVariant[] Compare(FloorBuilding snapshot) =>
        Compare(objective=>BuildingFloor.Calculate(snapshot with {CircuitObjective=objective}));

    public static BuildingCircuitVariant[] Compare(BuildingHeatLoadResult loads,string storeyId) =>
        Compare(objective=>BuildingFloor.DesignStorey(loads,storeyId,objective));

    static BuildingCircuitVariant[] Compare(Func<CircuitObjective,BuildingFloorResult> design) =>
        Enum.GetValues<CircuitObjective>()
            .Select(objective=>new BuildingCircuitVariant(objective,design(objective)))
            .OrderBy(v=>v.UnroutedM2).ThenBy(v=>v.UnmetW).ThenBy(v=>v.TotalPipeM).ThenBy(v=>v.PeakPipeDropPa)
            .ToArray();
}
