namespace LoopForge.Core;

public sealed record Radiator(string Id, string Model, string? Manufacturer, string Revision, string Origin,
    string License, string Verification, string? FamilyKey, double WidthM, double HeightM, double RatedW,
    double RatedExcessK, double Exponent, double MinExcessK, double MaxExcessK,
    ProductEvidence? Evidence = null, double? ResistancePaS2M6 = null, string? Connection = null);
public sealed record Location(string Emitter, string Room, double RoomK, double ClearWidthM, double ClearHeightM, string? Connection = null, string? Preferred = null);
public sealed record PipeOption(double DiameterM, double CostPerM);
public sealed record DesignInput(int SchemaVersion, Radiator[] Products, Location[] Rooms, string[] SizePipes,
    PipeOption[] Options, double MaxVelocityMS, double MaxGradientPaM, string Currency, DateOnly? EffectiveDate = null);
public sealed record SizedEmitter(string Emitter, string Room, string? Product, double? OutputW, double LoadW);
public sealed record Alternative(double DiameterM, double PipeCost, double PumpHydraulicW, double MaxFlowError,
    double PeakVelocityMS, double PeakGradientPaM, string[] Rejections, Flow[] Settings, SizedEmitter[] Radiators);
public sealed record DesignResult(Status Status, Alternative[] Candidates, double[] ParetoDiametersM);

public static class Design
{
    public static SizedEmitter Size(Location room, Radiator[] products, Temperature state, double load)
    {
        // Only datasets explicitly using an arithmetic mean excess temperature are accepted in v1.
        double excess = (state.InletK + state.OutletK) / 2 - room.RoomK;
        var choices = products.Where(r => r.WidthM <= room.ClearWidthM && r.HeightM <= room.ClearHeightM &&
                state.OutletK > room.RoomK && excess >= r.MinExcessK && excess <= r.MaxExcessK)
            .Select(r => (r.Id, Output: r.RatedW * Math.Pow(excess / r.RatedExcessK, r.Exponent)))
            .Where(x => double.IsFinite(x.Output) && x.Output >= load)
            .OrderBy(x => x.Output).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
        return choices.Length == 0 ? new(room.Emitter, room.Room, null, null, load)
            : new(room.Emitter, room.Room, choices[0].Id, choices[0].Output, load);
    }

    public static void Validate(Network n, DesignInput input)
    {
        Validation.Check(n);
        var pipes = n.Links.OfType<Pipe>().ToDictionary(p => p.Id);
        var emitters = n.Links.OfType<Emitter>().ToDictionary(e => e.Id);
        bool Positive(params double[] values) => values.All(Validation.Positive);
        if (input.SchemaVersion != 1 || input.Products is not { Length: > 0 } ||
            input.Products.Any(r => r == null || !Validation.Key(r.Id) ||
                new[] { r.Model, r.Revision, r.Origin, r.License }.Any(string.IsNullOrWhiteSpace) ||
                r.Verification is not ("synthetic" or "user" or "unverified" or "verified") ||
                !Positive(r.WidthM, r.HeightM, r.RatedW, r.RatedExcessK, r.Exponent, r.MinExcessK, r.MaxExcessK) ||
                !(r.MinExcessK <= r.RatedExcessK && r.RatedExcessK <= r.MaxExcessK)) ||
            input.Products.DistinctBy(r => r.Id).Count() != input.Products.Length ||
            input.Rooms == null || input.Rooms.Any(r => r == null || !emitters.ContainsKey(r.Emitter) ||
                string.IsNullOrWhiteSpace(r.Room) || !Positive(r.RoomK, r.ClearWidthM, r.ClearHeightM)) ||
            input.Rooms.Length != emitters.Count || input.Rooms.DistinctBy(r => r.Emitter).Count() != emitters.Count ||
            input.Options is not { Length: > 0 and <= 24 } || input.Options.Any(o => o == null || !Positive(o.DiameterM, o.CostPerM)) ||
            input.Options.DistinctBy(o => o.DiameterM).Count() != input.Options.Length ||
            input.SizePipes is not { Length: > 0 } || input.SizePipes.Any(id => id == null || !pipes.ContainsKey(id)) ||
            input.SizePipes.Distinct().Count() != input.SizePipes.Length ||
            !Positive(input.MaxVelocityMS, input.MaxGradientPaM) || string.IsNullOrWhiteSpace(input.Currency))
            throw new EngineeringException(Status.INVALID_INPUT, "design.input", "Check products, ranges, rooms, pipe options and project limits.");

        foreach (var item in input.Products) Products.Check(item, input.EffectiveDate);
    }

    public static Network Resize(Network n, DesignInput input, double diameterM)
    {
        if (!input.Options.Any(o => o.DiameterM == diameterM))
            throw new EngineeringException(Status.INVALID_INPUT, "design.choice", "Choose a diameter from this study.");
        return n with { Links = n.Links.Select(e => e is Pipe p && input.SizePipes.Contains(p.Id)
            ? p with { DiameterM = diameterM } : e).ToArray() };
    }

    public static DesignResult Explore(Network n, DesignInput input, FluidGrid? grid = null)
    {
        Validate(n,input);
        var pipes = n.Links.OfType<Pipe>().ToDictionary(p => p.Id);
        var emitters = n.Links.OfType<Emitter>().ToDictionary(e => e.Id);
        var candidates = new List<Alternative>();
        foreach (var option in input.Options.OrderBy(o => o.DiameterM))
        {
            var evaluation = Coupling.Solve(Resize(n,input,option.DiameterM),true,input,grid);
            var study = evaluation.Study;
            var heat = evaluation.Heat;
            var reject = new List<string>();
            if (study.Status != Status.FEASIBLE) reject.Add("balance");
            if (heat.Status != Status.FEASIBLE) reject.Add("thermal");
            var flows = study.Result.Links.ToDictionary(f => f.Id);
            double speed = pipes.Values.Max(p => Math.Abs(flows[p.Id].VelocityMS!.Value));
            double gradient = pipes.Values.Max(p => Math.Abs(flows[p.Id].DropPa) / p.LengthM);
            if (speed > input.MaxVelocityMS) reject.Add("velocity");
            if (gradient > input.MaxGradientPaM) reject.Add("gradient");
            var sizes = new List<SizedEmitter>();
            foreach (var room in input.Rooms)
            {
                var c = evaluation.Coverage.Single(x => x.Emitter == room.Emitter);
                sizes.Add(new(room.Emitter,room.Room,c.Product,c.AvailableW,emitters[room.Emitter].Design!.LoadW));
                if (c.Status != Status.FEASIBLE) reject.Add($"radiator:{room.Emitter}");
            }
            double cost = pipes.Values.Where(p => input.SizePipes.Contains(p.Id)).Sum(p => p.LengthM) * option.CostPerM;
            double power = n.Links.OfType<Pump>().Sum(p => -flows[p.Id].DropPa * flows[p.Id].FlowM3S);
            if (!double.IsFinite(cost) || !double.IsFinite(power) || !double.IsFinite(gradient))
                throw new EngineeringException(Status.INVALID_INPUT, "design.scale", "Check cost, power and pipe dimensions.");
            candidates.Add(new(option.DiameterM, cost, power, study.Result.MaxRelativeError, speed, gradient,
                [.. reject], [.. flows.Values.Where(f => f.Setting != null)], [.. sizes]));
        }
        var feasible = candidates.Where(a => a.Rejections.Length == 0).ToArray();
        var front = feasible.Where(a => !feasible.Any(b => b.PipeCost <= a.PipeCost &&
            b.PumpHydraulicW <= a.PumpHydraulicW && (b.PipeCost < a.PipeCost || b.PumpHydraulicW < a.PumpHydraulicW)));
        return new(feasible.Length > 0 ? Status.FEASIBLE : Status.NO_SOLUTION_FOUND, [.. candidates],
            [.. front.Select(a => a.DiameterM)]);
    }
}
