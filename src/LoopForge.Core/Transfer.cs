namespace LoopForge.Core;

public record TransferCase(Network Primary, Network Secondary, string PrimarySink, string SecondarySource,
    double ConductanceWK, double MinimumApproachK);
public record TransferStudy(Status Status, Network PrimaryOperating, Study Primary, Study Secondary, HeatBalance PrimaryHeat,
    HeatBalance SecondaryHeat, double TransferW, double HotEndK, double ColdEndK, double? RequiredConductanceWK, string[] Issues);

public static class Transfer
{
    // One ideal counterflow exchanger under secondary supply control. No fluid crosses the interface.
    public static TransferStudy Solve(TransferCase pair)
    {
        Validation.Check(pair.Primary);
        Validation.Check(pair.Secondary);
        if (!Validation.Positive(pair.ConductanceWK) || !Validation.Positive(pair.MinimumApproachK) ||
            pair.Primary.Links.OfType<Emitter>().SingleOrDefault(e => e.Id == pair.PrimarySink) is not { Design: { } design } sink ||
            pair.Secondary.Links.OfType<Source>().Count() != 1 ||
            pair.Secondary.Links.OfType<Source>().Single().Id != pair.SecondarySource)
            throw new EngineeringException(Status.INVALID_INPUT, "transfer.interface", "Specify a primary load, secondary source, approach and conductance.");
        var secondary = Balancing.Run(pair.Secondary, false);
        var cold = Thermal.Evaluate(pair.Secondary, secondary.Result);
        var generator = cold.Links.SingleOrDefault(x => x.Id == pair.SecondarySource);
        if (generator == null || !Validation.Positive(generator.HeatAddedW))
            throw new EngineeringException(Status.INSUFFICIENT_DATA, "transfer.secondary", "Positive secondary heat demand required.");
        double power = generator.HeatAddedW;
        var primaryNetwork = pair.Primary with
        {
            Links = pair.Primary.Links.Select(l => l == sink ?
            sink with { Design = design with { LoadW = power } } : l).ToArray()
        };
        var primary = Balancing.Run(primaryNetwork, false);
        var hot = Thermal.Evaluate(primaryNetwork, primary.Result);
        var load = hot.Links.SingleOrDefault(x => x.Id == pair.PrimarySink);
        if (load == null) throw new EngineeringException(Status.INSUFFICIENT_DATA, "transfer.primary", "Check primary flow and thermal boundaries.");
        double a = load.InletK - generator.OutletK, b = load.OutletK - generator.InletK;
        var issues = new List<string>();
        double? ua = null;
        if (Math.Min(a, b) < pair.MinimumApproachK) issues.Add("Temperature approach below the specified limit.");
        if (a > 0 && b > 0)
        {
            double lmtd = Math.Abs(a - b) < 1e-8 ? (a + b) / 2 : (a - b) / Math.Log(a / b);
            ua = power / lmtd;
            if (ua > pair.ConductanceWK) issues.Add("Insufficient exchanger conductance at the two imposed supply temperatures.");
        }
        if (Math.Abs(load.HeatAddedW + power) > 1e-5) issues.Add("Transfer power imbalance.");
        if (cold.Status == Status.INFEASIBLE || hot.Status == Status.INFEASIBLE) issues.Add("A source limit was exceeded.");
        return new(issues.Count == 0 ? Status.REVIEW_REQUIRED : Status.INFEASIBLE, primaryNetwork, primary, secondary, hot, cold, power, a, b, ua, [.. issues]);
    }
}
