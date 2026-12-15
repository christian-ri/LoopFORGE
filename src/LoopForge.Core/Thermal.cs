namespace LoopForge.Core;

public sealed record Temperature(string Id, double InletK, double OutletK, double HeatAddedW);
public sealed record HeatBalance(Status Status, Temperature[] Links, double? EnergyResidualW, Diagnostic[] Diagnostics);

public static class Thermal
{
    // Use computed flow direction. At each junction the outgoing temperature is the
    // mass-weighted sum of incident outlet temperatures. Sources prescribe an outlet.
    public static HeatBalance Evaluate(Network n, Solution solved, IReadOnlyDictionary<string,double>? delivered = null)
    {
        static HeatBalance Missing(string reason) => new(Status.INSUFFICIENT_DATA, [], null,
            [new(Status.INSUFFICIENT_DATA, "thermal.boundary", reason)]);
        var sources = n.Links.OfType<Source>().ToArray();
        if (sources.Length == 0 || sources.Any(s => s.SupplyK == null) ||
            n.Links.OfType<Emitter>().Any(e => e.Design == null))
            return Missing("Supply temperature and emitter loads are required for thermal transport.");

        var node = n.Nodes.Select((v, i) => (v.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var flows = solved.Links.ToDictionary(f => f.Id);
        var matrix = new double[node.Count, node.Count];
        var rhs = new double[node.Count];
        var paths = new List<(Link Edge, int Start, int End, double Rate, double Factor, double Offset)>();
        foreach (var e in n.Links)
        {
            double q = flows[e.Id].FlowM3S;
            if (Math.Abs(q) < 1e-12) return Missing($"No resolved advective flow at {e.Id}.");
            int start = node[q > 0 ? e.From : e.To], end = node[q > 0 ? e.To : e.From];
            double rate = Math.Abs(q) * n.Fluid.DensityKgM3 * n.Fluid.HeatCapacityJKgK;
            double load = (e as Emitter)?.Design?.LoadW ?? 0;
            if (e is Emitter && delivered != null) load = delivered[e.Id];
            var loss = (e as Pipe)?.HeatLoss;
            double factor = loss == null ? 1 : Math.Exp(-loss.UaWK / rate);
            double offset = loss == null ? -load / rate : (1 - factor) * loss.AdjacentK;
            paths.Add((e, start, end, rate, factor, offset));
            matrix[end, end] += rate;
            if (e is Source source) rhs[end] += rate * source.SupplyK!.Value;
            else
            {
                matrix[end, start] -= rate * factor;
                rhs[end] += rate * offset;
            }
        }

        double[] temperatures;
        try { temperatures = LinearSystem.Solve(matrix, rhs); }
        catch (EngineeringException) { return Missing("The thermal matrix needs an independent supply in each recirculating domain."); }
        var issues = new List<Diagnostic>();
        var values = new List<Temperature>();
        foreach (var p in paths)
        {
            double inlet = temperatures[p.Start];
            double outlet = (p.Edge as Source)?.SupplyK ?? (inlet * p.Factor + p.Offset);
            double power = (outlet - inlet) * p.Rate;
            if (!double.IsFinite(power) || !Validation.Positive(outlet) || !Validation.Positive(inlet))
                return new(Status.INFEASIBLE, [], null, [new(Status.INFEASIBLE, "thermal.range",
                    "Imposed heat withdrawal exceeds the available energy. Check temperatures and flows.", p.Edge.Id)]);
            if (p.Edge is Source source)
            {
                if (power < -1e-6 || power > source.CapacityW + 1e-6)
                    issues.Add(new(Status.INFEASIBLE, "source.capacity", power < 0 ?
                        FormattableString.Invariant($"Source would have to absorb {-power:G6} W.") :
                        FormattableString.Invariant($"Demand {power:G6} W exceeds {source.CapacityW:G6} W by {power-source.CapacityW:G6} W. Review capacity or loads."), source.Id));
                if (source.CapacityW == null)
                    issues.Add(new(Status.REVIEW_REQUIRED, "source.missing", "Source capacity was not checked.", source.Id));
            }
            values.Add(new(p.Edge.Id, inlet, outlet, power));
        }
        double residual = values.Sum(t => t.HeatAddedW);
        if (!double.IsFinite(residual) || Math.Abs(residual) > 1e-5)
            return new(Status.NON_CONVERGED, [], null, [new(Status.NON_CONVERGED, "thermal.energy", "Energy residual exceeds 1e-5 W.")]);
        return new(issues.Any(i => i.Status == Status.INFEASIBLE) ? Status.INFEASIBLE :
            issues.Count > 0 ? Status.REVIEW_REQUIRED : Status.FEASIBLE, [.. values], residual, [.. issues]);
    }
}
