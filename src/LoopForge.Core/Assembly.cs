namespace LoopForge.Core;

public record AssemblyScope(string Id, string Trade, string Access, string Method, string[] Components, string[] Requires);
public record SiteScope(string Origin, AssemblyScope[] Assemblies);

public static class AssemblyPlanning
{
    // A hold is an explicit dependency. Scheduling a hold never certifies it.
    public static WorkPlan Derive(Network network, SiteScope scope)
    {
        Validation.Check(network);
        if (string.IsNullOrWhiteSpace(scope.Origin) || scope.Assemblies is not { Length: > 0 and <= 300 } ||
            scope.Assemblies.Any(a => a == null || !Validation.Key(a.Id) || a.Id.Length > 50 || a.Components is not { Length: > 0 } ||
                a.Requires == null || new[] { a.Method, a.Trade, a.Access }.Any(string.IsNullOrWhiteSpace)) ||
            scope.Assemblies.DistinctBy(a => a.Id).Count() != scope.Assemblies.Length ||
            scope.Assemblies.Any(a => a.Requires.Any(p => !scope.Assemblies.Any(b => b.Id == p))) ||
            !scope.Assemblies.SelectMany(a => a.Components).Order().SequenceEqual(network.Links.Select(l => l.Id).Order()))
            throw new EngineeringException(Status.INVALID_INPUT, "scope.mapping", "Assign every component once and review method, access, trade and prerequisites.");
        var tasks = new List<TaskSpec>();
        foreach (var a in scope.Assemblies)
        {
            tasks.Add(new("place-" + a.Id, "construction", $"{a.Trade} · {a.Access} · {a.Method}", a.Components,
                [.. a.Requires.Select(p => "hold-" + p)]));
            tasks.Add(new("hold-" + a.Id, "inspection", "Await documented inspection · " + a.Id, a.Components, ["place-" + a.Id]));
        }
        tasks.Add(new("field", "commissioning", "Compare with approved revision and signed site evidence",
            [.. network.Links.Select(l => l.Id)], [.. scope.Assemblies.Select(a => "hold-" + a.Id)]));
        return new(1, scope.Origin, [.. tasks]);
    }
}

public record Zone(string Id, FloorInput Panel, double SupplyLeadM, double ReturnLeadM, double LeadLossK,
    double PortResistancePaS2M6, Setting[] Presets);
public record Manifold(string Name, string Origin, double ShutoffPa, double CurvePaS2M6, double SourceLossPaS2M6,
    double SupplyK, double CapacityW, double TargetTolerance, Zone[] Zones);

public static class Headers
{
    // Ideal common headers. The emitter carries the imposed heat load and the separate port resistance.
    public static Network Compile(Manifold input)
    {
        if (input.Zones is not { Length: >= 1 and <= 40 } ||
            input.Zones.Any(z => z == null || z.Panel == null || !Validation.Key(z.Id) || z.Presets is not { Length: > 0 } ||
                z.Presets.Any(s => s == null) || z.SupplyLeadM <= 0 || z.ReturnLeadM <= 0 || z.LeadLossK < 0 ||
                !double.IsFinite(z.SupplyLeadM + z.ReturnLeadM + z.LeadLossK)) ||
            input.Zones.DistinctBy(z => z.Id).Count() != input.Zones.Length ||
            input.Zones.DistinctBy(z => z.Panel.Fluid).Count() != 1)
            throw new EngineeringException(Status.INVALID_INPUT, "manifold.zones", "Use unique zones, one fluid, specified leads and preset curves.");
        var nodes = new List<Node> { new("return", 0), new("feed", 0), new("supply", 0) };
        var links = new List<Link>{new Source("plant","return","feed",input.SourceLossPaS2M6,input.SupplyK,input.CapacityW),
            new Pump("pump","feed","supply",input.ShutoffPa,input.CurvePaS2M6)};
        foreach (var zone in input.Zones)
        {
            var id = zone.Id;
            var panel = zone.Panel;
            var circuit = Floor.Route(panel).Preview ?? throw new EngineeringException(Status.NO_SOLUTION_FOUND, "manifold.panel", "No panel layout.", id);
            string a = id + "-a", b = id + "-b", c = id + "-c", d = id + "-d";
            nodes.AddRange([new(a, 0), new(b, 0), new(c, 0), new(d, 0)]);
            Pipe Pipe(string tag, string from, string to, double length, double k) =>
                new(id + tag, from, to, length, panel.BoreM, panel.RoughnessM, k);
            links.Add(new Valve(id + "-valve", "supply", a, zone.Presets[0].Name, zone.Presets));
            links.Add(Pipe("-in", a, b, zone.SupplyLeadM, zone.LeadLossK / 2));
            links.Add(Pipe("-coil", b, c, circuit.LengthM, panel.BendK * circuit.Segments.Count(s => s.RadiusM > 0)));
            links.Add(new Emitter(id + "-load", c, d, zone.PortResistancePaS2M6, new(panel.LoadW, panel.DeltaK)));
            links.Add(Pipe("-out", d, "return", zone.ReturnLeadM, zone.LeadLossK / 2));
        }
        var result = new Network(1, input.Name, input.Origin, input.Zones[0].Panel.Fluid, "return", [.. nodes], [.. links], input.TargetTolerance);
        Validation.Check(result);
        return result;
    }
}
