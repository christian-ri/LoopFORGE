namespace LoopForge.Core;

public record ProductEvidence(string Category, string Units, string SourceSha256, DateOnly From, DateOnly Until,
    bool UseAuthorized, bool Revoked, string Reviewer, string Reference, string[] Modes);
public static class Products
{
    public static void Check(Radiator item, DateOnly? date)
    {
        if (item.ResistancePaS2M6 is double r && !Validation.Positive(r))
            throw new EngineeringException(Status.INVALID_INPUT, "product.resistance", "Expected positive resistance.", item.Id);
        if (item.Evidence == null && item.Verification == "synthetic") return;
        var e = item.Evidence;
        if (e == null || date == null || e.Revoked || !e.UseAuthorized || date < e.From || date > e.Until ||
            e.Units != "SI" || e.SourceSha256 is not { Length: 64 } || !e.SourceSha256.All(Uri.IsHexDigit) ||
            e.Category is not ("radiator" or "towel" or "assisted" or "dual-fuel") ||
            string.IsNullOrWhiteSpace(e.Reference) || e.Modes == null || !e.Modes.Contains("hydronic") ||
            item.Verification == "verified" && (string.IsNullOrWhiteSpace(e.Reviewer) || string.IsNullOrWhiteSpace(item.Manufacturer)))
            throw new EngineeringException(Status.INSUFFICIENT_DATA, "product.evidence",
                "Check scenario date, declared SI units, digest, hydronic mode, approval and use rights.", item.Id);
    }
}

public record Coverage(string Emitter, string? Room, double? RequestedW, double? AvailableW,
    double? UnmetW, string? Product, Status Status);
public record OperatingCase(Network Effective, Study Study, HeatBalance Heat, Coverage[] Coverage, int Passes);

public static class Coupling
{
    // RAD-001/002. Share the bracketed manual curve solve with the building operating-point check.
    internal static double? PowerAtFlow(double excess,double rate,double watts,double referenceK,
        double exponent,double minK,double maxK)
    {
        if(!Validation.Positive(excess) || !Validation.Positive(rate))return null;
        double lo = Math.Max(0, 2 * rate * (excess - maxK));
        double hi = Math.Min(rate * excess, 2 * rate * (excess - minK));
        double Output(double p) => watts * Math.Pow((excess - p / (2 * rate)) / referenceK, exponent);
        if (lo > hi || Output(lo) < lo || Output(hi) > hi) return null;
        for (int i = 0; i < 55; i++)
        {
            double mid = (lo + hi) / 2;
            if (Output(mid) > mid) lo = mid;
            else hi = mid;
        }
        return (lo+hi)/2;
    }

    // At fixed inlet and mass flow solve P = Pr * ((Tin - P/(2 m cp) - Ta) / dTr)^n.
    // The outlet cannot be cooler than the room. Never extend the product curve beyond its range.
    internal static Coverage Screen(Emitter emitter, Location? room, Radiator[] products, double? inletK, double rate)
    {
        double? request = emitter.Design?.LoadW;
        var unknown = new Coverage(emitter.Id, room?.Room, request, null, null, null, Status.NOT_VERIFIED);
        if (room == null || inletK == null || rate <= 0 || !request.HasValue || products.Length == 0) return unknown;
        double excess = inletK.Value - room.RoomK;
        if (excess <= 0) return unknown with { AvailableW = 0, UnmetW = request, Status = Status.INFEASIBLE };
        var choices = new List<(Radiator Model, double Power)>();
        bool fits = false;
        foreach (var r in products)
        {
            if (r.WidthM > room.ClearWidthM || r.HeightM > room.ClearHeightM ||
                room.Connection != null && r.Connection != room.Connection) continue;
            fits = true;
            if(PowerAtFlow(excess,rate,r.RatedW,r.RatedExcessK,r.Exponent,r.MinExcessK,r.MaxExcessK) is {} power)
                choices.Add((r,power));
        }
        if (!fits) return unknown with { AvailableW = 0, UnmetW = request, Status = Status.INFEASIBLE };
        if (choices.Count == 0) return unknown;
        var selected = choices.OrderBy(x => Math.Max(0, request.Value - x.Power))
            .ThenByDescending(x => x.Model.Id == room.Preferred).ThenBy(x => x.Power)
            .ThenBy(x => x.Model.Id, StringComparer.Ordinal).First();
        double miss = Math.Max(0, request.Value - selected.Power);
        return new(emitter.Id, room.Room, request, selected.Power, miss, selected.Model.Id,
            miss <= 1e-5 ? Status.FEASIBLE : Status.INFEASIBLE);
    }

    public static OperatingCase Solve(Network network, bool balance, DesignInput? catalog = null,
        FluidGrid? properties = null, int limit = 60)
    {
        if (catalog != null) Design.Validate(network, catalog);
        var emitters = network.Links.OfType<Emitter>().ToArray();
        var loads = emitters.ToDictionary(e => e.Id, e => e.Design?.LoadW ?? 0);
        Network current = network;
        var study = Balancing.Run(current, balance);
        for (int pass = 1; pass <= limit; pass++)
        {
            var heat = Thermal.Evaluate(current, study.Result, loads);
            var temp = heat.Links.ToDictionary(t => t.Id);
            var flows = study.Result.Links.ToDictionary(f => f.Id);
            var coverage = emitters.Select(e => Screen(e, catalog?.Rooms.Single(r => r.Emitter == e.Id),
                catalog?.Products ?? [], temp.GetValueOrDefault(e.Id)?.InletK,
                Math.Abs(flows[e.Id].FlowM3S) * current.Fluid.HeatCapacityJKgK * current.Fluid.DensityKgM3)).ToArray();
            if (heat.Links.Length == 0) return new(current, study, heat, coverage, pass);
            double diff = 0;
            foreach (var c in coverage)
            {
                double target = Math.Min(c.RequestedW ?? 0, c.AvailableW ?? double.PositiveInfinity);
                diff = Math.Max(diff, Math.Abs(target - loads[c.Emitter]));
                loads[c.Emitter] += .65 * (target - loads[c.Emitter]);
            }
            var next = current.Links.Select(e =>
            {
                if (e is not Emitter emitter || catalog == null) return e;
                var id = coverage.Single(c => c.Emitter == e.Id).Product;
                double? r = catalog.Products.SingleOrDefault(x => x.Id == id)?.ResistancePaS2M6;
                return r == null ? network.Links.Single(x => x.Id == e.Id) : emitter with { ResistancePaS2M6 = r.Value };
            }).ToArray();
            var fluid = properties?.At(heat.Links.Average(t => (t.InletK + t.OutletK) / 2)) ?? current.Fluid;
            bool update = !next.SequenceEqual(current.Links) || FluidGrid.Change(current.Fluid, fluid) > 1e-8;
            if (!update && diff < 1e-6) return new(current, study, heat, coverage, pass);
            if (update)
            {
                current = current with { Links = next, Fluid = fluid };
                study = Balancing.Run(current, balance);
            }
        }
        throw new EngineeringException(Status.NON_CONVERGED, "thermal.iteration", "Product, fluid and thermal states did not stabilize.");
    }
}

public record FluidSample(double TemperatureK, double Fraction, Fluid Value);
public record FluidGrid(string Origin, double Fraction, FluidSample[] Samples)
{
    internal static double Change(Fluid a, Fluid b) => new[] {Math.Abs(a.DensityKgM3/b.DensityKgM3-1),
        Math.Abs(a.ViscosityPaS/b.ViscosityPaS-1), Math.Abs(a.HeatCapacityJKgK/b.HeatCapacityJKgK-1)}.Max();
    public Fluid At(double temperatureK)
    {
        if (!double.IsFinite(Fraction + temperatureK) || string.IsNullOrWhiteSpace(Origin) || Samples is not { Length: > 0 } ||
            Samples.Any(p => p == null || p.Value == null || !double.IsFinite(p.Fraction) || p.Fraction is < 0 or > 1 ||
                !Validation.Positive(p.TemperatureK) || !Validation.Positive(p.Value.ViscosityPaS) ||
                !Validation.Positive(p.Value.DensityKgM3) || !Validation.Positive(p.Value.HeatCapacityJKgK)) ||
            Samples.DistinctBy(p => (p.Fraction, p.TemperatureK)).Count() != Samples.Length)
            throw new EngineeringException(Status.INVALID_INPUT, "fluid.grid", "Invalid fluid grid or missing source.");
        static Fluid Interpolate(IEnumerable<(double Axis, Fluid Value)> data, double axis)
        {
            var rows = data.OrderBy(x => x.Axis).ToArray();
            if (axis < rows.First().Axis || axis > rows.Last().Axis)
                throw new EngineeringException(Status.INVALID_INPUT, "fluid.range", "Fluid table does not cover this temperature or concentration.");
            var a = rows.Last(x => x.Axis <= axis);
            var b = rows.First(x => x.Axis >= axis);
            if (a.Axis == b.Axis) return a.Value;
            double Mix(double x, double y) => x + (y - x) * (axis - a.Axis) / (b.Axis - a.Axis);
            return new(Mix(a.Value.DensityKgM3, b.Value.DensityKgM3), Mix(a.Value.ViscosityPaS, b.Value.ViscosityPaS),
                Mix(a.Value.HeatCapacityJKgK, b.Value.HeatCapacityJKgK));
        }
        return Interpolate(Samples.GroupBy(p => p.Fraction).Select(g =>
            (g.Key, Interpolate(g.Select(p => (p.TemperatureK, p.Value)), temperatureK))), Fraction);
    }
}
