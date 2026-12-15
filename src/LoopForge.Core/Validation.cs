namespace LoopForge.Core;

internal static class Validation
{
    public static bool Positive(double x) => double.IsFinite(x) && x > 0;
    internal static bool Key(string? s) => s is { Length: > 0 and <= 64 }
        && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    private static bool ReviewedLength(Pipe p)
    {
        if (p.Geometry is not { } line) return true;
        if (string.IsNullOrWhiteSpace(line.Drawing) || string.IsNullOrWhiteSpace(line.SourceId) ||
            line.Index < 1 || line.Points is not { Length: >=2 and <=10000 } ||
            line.Points.Any(v => v == null || !double.IsFinite(v.X + v.Y + v.Z))) return false;
        static double Length(Position a, Position b) => Math.Sqrt(Math.Pow(b.X-a.X,2) +
            Math.Pow(b.Y-a.Y,2) + Math.Pow(b.Z-a.Z,2));
        if (Length(line.Points[0],line.Points[^1]) < 1e-8) return false;
        return Math.Abs(line.Points.Zip(line.Points.Skip(1),Length).Sum() - p.LengthM) < 1e-8;
    }

    public static void Check(Network n)
    {
        if (n is null || n.Fluid is null || n.Nodes is null || n.Links is null ||
            string.IsNullOrWhiteSpace(n.Name) || string.IsNullOrWhiteSpace(n.Origin))
            throw new EngineeringException(Status.INSUFFICIENT_DATA, "case.missing", "Specify case, origin, fluid, nodes and links.");
        if (n.SchemaVersion != 1 || n.Name.Length > 120 || n.Origin.Length > 300)
            Fail("case.version", "Expected schema 1 with a short name and origin.");
        if (!Positive(n.Fluid.DensityKgM3) || !Positive(n.Fluid.ViscosityPaS) || !Positive(n.Fluid.HeatCapacityJKgK))
            Fail("fluid.properties", "Specify finite positive density, dynamic viscosity and heat capacity.");
        if (n.TargetTolerance is double t && (!double.IsFinite(t) || t < 0 || t >= 1))
            Fail("design.tolerance", "Tolerance must be a fraction in [0,1).");
        if (n.Nodes.Length is < 2 or > 256 || n.Links.Length is < 1 or > 384)
            Fail("case.size", "Use 2–256 nodes and 1–384 links in this prototype.");

        var ids = new HashSet<string>();
        foreach (var v in n.Nodes)
        {
            if (v is null || !Key(v.Id) || !ids.Add(v.Id) || !double.IsFinite(v.ElevationM))
                Fail("node.invalid", "Check node ID, uniqueness and elevation.", v?.Id);
        }
        if (!ids.Contains(n.ReferenceNode))
            throw new EngineeringException(Status.INSUFFICIENT_DATA, "node.reference", "Specify a pressure reference in this network.");

        var keys = new HashSet<string>();
        foreach (var e in n.Links)
        {
            if (e is null || !Key(e.Id) || !keys.Add(e.Id) || ids.Contains(e.Id))
                Fail("edge.id", "Use a unique identifier for each component.", e?.Id);
            if (!ids.Contains(e.From) || !ids.Contains(e.To) || e.From == e.To)
                Fail("edge.endpoint", "Check the two distinct endpoint IDs.", e.Id);
            if (e.Bim is { } b && (string.IsNullOrWhiteSpace(b.Document) || string.IsNullOrWhiteSpace(b.Element)))
                Fail("edge.bim", "Specify document and element keys.", e.Id);
            bool valid = e switch
            {
                Pipe p => ReviewedLength(p) && Positive(p.DiameterM) && Positive(p.LengthM) && double.IsFinite(p.LocalK) &&
                    (p.HeatLoss is null || (Positive(p.HeatLoss.UaWK) && Positive(p.HeatLoss.AdjacentK))) &&
                    p.LocalK >= 0 && p.RoughnessM >= 0 && p.RoughnessM / p.DiameterM <= 0.05 &&
                    p.LengthM >= Math.Abs(n.Nodes.First(v => v.Id == p.From).ElevationM -
                                          n.Nodes.First(v => v.Id == p.To).ElevationM),
                Pump p => Positive(p.ShutoffPa) && Positive(p.Speed) && (p.Efficiency == null || p.Efficiency is > 0 and <= 1) && double.IsFinite(p.CurvePaS2M6) && p.CurvePaS2M6 >= 0,
                Valve v => v.Settings is { Length: > 0 and <= 100 } &&
                    v.Settings.All(s => s != null && Key(s.Name) && Positive(s.KvM3H)) &&
                    v.Settings.Select(s => s.Name).Distinct().Count() == v.Settings.Length &&
                    v.Settings.Any(s => s.Name == v.Selected),
                Emitter r => Positive(r.ResistancePaS2M6) && (r.Design is null ||
                    (Positive(r.Design.DeltaK) && Positive(r.Design.LoadW))),
                Source h => Positive(h.ResistancePaS2M6) && (h.SupplyK is null || Positive(h.SupplyK.Value))
                    && (h.CapacityW is null || Positive(h.CapacityW.Value)),
                _ => false
            };
            if (!valid)
                Fail("edge.characteristic", $"Check dimensions, validity range and characteristic for {e.GetType().Name}.", e.Id);
        }
    }

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static void Fail(string code, string message, string? component = null) =>
        throw new EngineeringException(Status.INVALID_INPUT, code, message, component);
}
