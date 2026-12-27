namespace LoopForge.Core;

public record Surface(double AreaM2, double Uwm2K, double AdjacentK);
public record Bridge(double LengthM, double PsiWmK, double AdjacentK);
public record LoadCase(string Emitter, string Origin, double RoomK, Surface[] Surfaces, Bridge[] Bridges,
    double AirFlowM3S, double AirCapacityJM3K, double AirInletK)
{
    public LoadBreakdown Evaluate()
    {
        if (Surfaces == null || Bridges == null || !Validation.Positive(RoomK) ||
            !Validation.Positive(AirCapacityJM3K) || AirFlowM3S < 0 || !Validation.Positive(AirInletK) ||
            string.IsNullOrWhiteSpace(Origin) ||
            Surfaces.Any(s => s == null || !Validation.Positive(s.Uwm2K) || !Validation.Positive(s.AreaM2) || !Validation.Positive(s.AdjacentK)) ||
            Bridges.Any(b => b == null || !Validation.Positive(b.LengthM) || !Validation.Positive(b.AdjacentK)))
            throw new EngineeringException(Status.INVALID_INPUT, "load.data", "Check envelope and ventilation data.", Emitter);
        return new(Emitter, Surfaces.Sum(s => s.AreaM2 * s.Uwm2K * (RoomK - s.AdjacentK)),
            Bridges.Sum(b => b.LengthM * b.PsiWmK * (RoomK - b.AdjacentK)), AirFlowM3S * AirCapacityJM3K * (RoomK - AirInletK));
    }
}
public record LoadBreakdown(string Emitter, double TransmissionW, double BridgesW, double VentilationW)
{
    public double TotalW => TransmissionW + BridgesW + VentilationW;
}
public record Bound(string Component, string Quantity, double? Minimum, double? Maximum, string Basis, string Reference);
public record Profile(string Id, string Jurisdiction, DateOnly From, DateOnly Until, string License, string Reviewer, Bound[] Limits);
public record Scenario(DateOnly Date, LoadCase[]? Loads = null, FluidGrid? Properties = null, Profile? Rules = null,
    double LoadFactor = 1);
public record Violation(string Component, string Quantity, double Actual, double Limit, double Difference, string Remedy);
public record PathCheck(string Pump, string Emitter, string[] Links, double PassivePa, double ValvePa,
    double RequiredPa, double AvailablePa, double? OperatingValveShare, bool Critical);
public record PlantReview(Status RulesStatus, Violation[] Violations, PathCheck[] Paths, LoadBreakdown[] Loads);

public static class Review
{
    public static Network Prepare(Network n, Scenario? scenario)
    {
        Validation.Check(n);
        if (scenario == null) return n;
        var loads = scenario.Loads ?? [];
        if (loads.Any(l => l == null || !n.Links.OfType<Emitter>().Any(e => e.Id == l.Emitter && e.Design != null)) ||
            loads.DistinctBy(l => l.Emitter).Count() != loads.Length || !Validation.Positive(scenario.LoadFactor))
            throw new EngineeringException(Status.INVALID_INPUT, "load.room", "Specify known unique emitters, design spread and positive load factor.");
        var calculated = loads.Select(l => l.Evaluate()).ToDictionary(l => l.Emitter);
        return n with
        {
            Links = n.Links.Select(e => e is Emitter { Design: { } d } r
            ? r with { Design = d with { LoadW = scenario.LoadFactor * (calculated.GetValueOrDefault(r.Id)?.TotalW ?? d.LoadW) } }
            : e).ToArray()
        };
    }

    public static PlantReview Inspect(OperatingCase op, Scenario? scenario, DesignInput? catalog)
    {
        var n = op.Effective;
        var flows = op.Study.Result.Links.ToDictionary(f => f.Id);
        var temps = op.Heat.Links.ToDictionary(t => t.Id);
        var limits = new List<Bound>();
        var profile = scenario?.Rules;
        if (profile != null)
        {
            if (scenario!.Date < profile.From || scenario.Date > profile.Until ||
                new[] { profile.Id, profile.Jurisdiction, profile.License, profile.Reviewer }.Any(string.IsNullOrWhiteSpace) ||
                profile.Limits is not { Length: > 0 })
                throw new EngineeringException(Status.INSUFFICIENT_DATA, "rules.profile", "Missing review, licence, active dates or limits.");
            limits.AddRange(profile.Limits);
        }
        if (catalog != null)
            foreach (var p in n.Links.OfType<Pipe>())
            {
                limits.Add(new(p.Id, "velocityMS", null, catalog.MaxVelocityMS, "project", "design"));
                limits.Add(new(p.Id, "gradientPaM", null, catalog.MaxGradientPaM, "project", "design"));
            }
        var violations = new List<Violation>();
        foreach (var bound in limits)
        {
            if (bound == null || !flows.TryGetValue(bound.Component, out var f) ||
                string.IsNullOrWhiteSpace(bound.Reference) || bound.Basis is not ("legal" or "contract" or "product" or "advice" or "project") ||
                bound.Minimum == null && bound.Maximum == null || bound.Minimum > bound.Maximum ||
                bound.Minimum is double min&&!double.IsFinite(min) || bound.Maximum is double max&&!double.IsFinite(max))
                throw new EngineeringException(Status.INVALID_INPUT, "rules.bound", "Unknown component or incomplete rule.");
            var edge = n.Links.Single(e => e.Id == f.Id);
            (double actual, string remedy) = bound.Quantity switch
            {
                "inletK" when temps.ContainsKey(f.Id) => (temps[f.Id].InletK, "Check return and mixing temperatures."),
                "speedRatio" when edge is Pump motor => (motor.Speed, "Select a documented pump setting."),
                "valveKvM3H" when edge is Valve v => (v.Settings.Single(s=>s.Name==v.Selected).KvM3H,"Review the selected preset and controller range."),
                "densityKgM3" => (n.Fluid.DensityKgM3, "Check fluid compatibility."),
                "viscosityPaS" => (n.Fluid.ViscosityPaS, "Check fluid formulation and operating temperature."),
                "bypassM3S" when edge is Pump pump => (BypassReview.ReturningM3S(n,pump,flows),
                    "Check unintentional bypasses and the specified minimum circulation path."),
                "flowM3S" => (Math.Abs(f.FlowM3S), "Review balancing, bypass and source flow."),
                "dropPa" => (Math.Abs(f.DropPa), "Review differential pressure and available pump head."),
                "velocityMS" when edge is Pipe => (Math.Abs(f.VelocityMS!.Value), "Review bore and design flow."),
                "gradientPaM" when edge is Pipe p => (Math.Abs(f.DropPa) / p.LengthM, "Review losses and bore."),
                "outletK" when temps.ContainsKey(f.Id) => (temps[f.Id].OutletK, "Review supply and heat transfer."),
                "inputW" when edge is Pump { Efficiency: double efficiency } => (-f.DropPa * f.FlowM3S / efficiency, "Review pump speed and efficiency."),
                _ => throw new EngineeringException(Status.INSUFFICIENT_DATA, "rules.quantity", "Unsupported quantity or missing operating data.", f.Id)
            };
            var limit = actual < bound.Minimum ? bound.Minimum : actual > bound.Maximum ? bound.Maximum : null;
            if (limit != null) violations.Add(new(f.Id, bound.Quantity, actual, limit.Value, Math.Abs(actual - limit.Value), remedy));
        }
        return new(violations.Count > 0 ? Status.INFEASIBLE : profile == null ? Status.NOT_VERIFIED : Status.FEASIBLE,
            [.. violations], Paths(n, flows), scenario?.Loads?.Select(l => l.Evaluate()).ToArray() ?? []);
    }

    // Only classify single-pump, one-emitter return paths. Do not assign arbitrary critical paths in a mesh.
    private static PathCheck[] Paths(Network n, Dictionary<string, Flow> flows)
    {
        if (n.Links.OfType<Pump>().Count() != 1) return [];
        var pump = n.Links.OfType<Pump>().Single();
        var paths = new List<PathCheck>();
        var route = new List<Link>();
        var visited = new HashSet<string>();
        int budget = 10000;
        void Walk(string node)
        {
            if (--budget < 0 || !visited.Add(node)) return;
            if (node == pump.From)
            {
                var emitters = route.OfType<Emitter>().ToArray();
                if (emitters.Length == 1)
                {
                    double Loss(Link e) => Math.Abs(flows[e.Id].DropPa);
                    double valve = route.OfType<Valve>().Sum(Loss);
                    double total = route.Sum(Loss);
                    paths.Add(new(pump.Id, emitters[0].Id, [.. route.Select(e => e.Id)], total - valve, valve, total,
                        -flows[pump.Id].DropPa, total > 0 ? valve / total : null, false));
                }
            }
            else foreach (var e in n.Links.Where(e => e is not Pump))
            {
                double q = flows[e.Id].FlowM3S;
                if (Math.Abs(q) <= 1e-12 || (q > 0 ? e.From : e.To) != node) continue;
                route.Add(e);
                Walk(q > 0 ? e.To : e.From);
                route.RemoveAt(route.Count - 1);
                if (budget < 0) break;
            }
            visited.Remove(node);
        }
        Walk(pump.To);
        if (budget < 0 || paths.Count != n.Links.OfType<Emitter>().Count() ||
            paths.DistinctBy(p => p.Emitter).Count() != paths.Count) return [];
        return [.. paths.Select(p => p with { Critical = p.PassivePa == paths.Max(x => x.PassivePa) })];
    }
}
