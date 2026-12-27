namespace LoopForge.Core;

public sealed record FloorInput(int SchemaVersion, string Room, string Origin, double WidthM, double HeightM,
    double WallClearanceM, double MinBendRadiusM, double MinSpacingM, double MaxSpacingM,
    double[] SpacingOptionsM, double BoreM, double OuterDiameterM, double RoughnessM,
    double BendK, double LoadW, double DeltaK, double MaxDropPa, Fluid Fluid);
public sealed record Point(double X, double Y);
public sealed record Segment(Point Start, Point End, double RadiusM, bool Clockwise)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Point? Centre {get;init;}
    public double Sweep()=>Centre==null?Math.PI:Math.PI/2;
    public double ArcLength()=>RadiusM==0?BuildingGeometry.Distance(Start,End):RadiusM*Sweep();
    public Point At(double fraction)
    {
        if(RadiusM==0)return new(Start.X+(End.X-Start.X)*fraction,Start.Y+(End.Y-Start.Y)*fraction);
        var c=Centre??new((Start.X+End.X)/2,(Start.Y+End.Y)/2);
        double angle=Math.Atan2(Start.Y-c.Y,Start.X-c.X)+(Clockwise?1:-1)*fraction*Sweep();
        return new(c.X+RadiusM*Math.Cos(angle),c.Y+RadiusM*Math.Sin(angle));
    }
}
public sealed record Circuit(string Direction, double SpacingM, double LengthM, double DropPa,
    double FlowM3S, Segment[] Segments)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? LocalLossK {get;init;}
}
public sealed record FloorResult(Status Status, Circuit? Preview, string[] Rejections, int Eligible);

public static class Floor
{
    // One rectangular obstacle-free panel. Semicircles join adjacent lanes tangentially.
    public static FloorResult Route(FloorInput f, string? directionFilter = null)
    {
        if (f.SchemaVersion != 1 || string.IsNullOrWhiteSpace(f.Room) || string.IsNullOrWhiteSpace(f.Origin) ||
            f.Fluid is null || f.SpacingOptionsM is not { Length: > 0 and <= 100 } ||
            !new[] { f.WidthM, f.HeightM, f.WallClearanceM, f.MinBendRadiusM, f.MinSpacingM, f.MaxSpacingM,
                f.BoreM, f.OuterDiameterM, f.LoadW, f.DeltaK, f.MaxDropPa, f.Fluid.DensityKgM3,
                f.Fluid.HeatCapacityJKgK, f.Fluid.ViscosityPaS }.Concat(f.SpacingOptionsM).All(Validation.Positive) ||
            f.BoreM >= f.OuterDiameterM || f.BendK < 0 || f.RoughnessM < 0 || f.RoughnessM / f.BoreM > .05 ||
            f.MinSpacingM > f.MaxSpacingM)
            throw new EngineeringException(Status.INVALID_INPUT, "floor.input", "Check dimensions, constraints, fluid and design load.");
        var rejected = new List<string>();
        var candidates = new List<Circuit>();
        double margin = f.WallClearanceM + f.OuterDiameterM / 2;
        double q = Hydraulics.DesignFlow(f.Fluid, new(f.LoadW, f.DeltaK));
        foreach (bool rotated in new[] { false, true })
        foreach (double pitch in f.SpacingOptionsM.Distinct().Order())
        {
            string direction = rotated ? "vertical" : "horizontal";
            if (directionFilter != null && direction != directionFilter) continue;
            string option = FormattableString.Invariant($"{direction} {pitch:G5} m");
            double radius = pitch / 2;
            if (pitch < Math.Max(f.MinSpacingM, f.OuterDiameterM) || pitch > f.MaxSpacingM || radius < f.MinBendRadiusM)
            {
                rejected.Add($"{option} — spacing or bend radius");
                continue;
            }
            double span = (rotated ? f.HeightM : f.WidthM) - 2 * margin;
            double cross = (rotated ? f.WidthM : f.HeightM) - 2 * margin;
            double count = Math.Floor(cross / pitch) + 1;
            if (span <= pitch || count is < 2 or > 1000)
            {
                rejected.Add($"{option} — panel size or lane count outside prototype range");
                continue;
            }
            int lanes = (int)count;
            double start = margin + (cross - (lanes - 1) * pitch) / 2;
            double left = margin + radius, right = margin + span - radius;
            double length = lanes * (right - left) + (lanes - 1) * Math.PI * radius;
            var pipe = new Pipe("panel", "start", "end", length, f.BoreM, f.RoughnessM, f.BendK * (lanes - 1));
            double drop = Hydraulics.PipeLoss(f.Fluid, pipe, q).DropPa;
            if (!Validation.Positive(drop) || drop > f.MaxDropPa)
            {
                rejected.Add(FormattableString.Invariant($"{option} — panel drop {drop:F1} Pa outside budget"));
                continue;
            }
            Point At(double x, int row) => rotated ? new(start + row * pitch, x) : new(x, start + row * pitch);
            var segments = new List<Segment>();
            for (int i = 0; i < lanes; i++)
            {
                bool forward = i % 2 == 0;
                double x = forward ? right : left;
                segments.Add(new(At(forward ? left : right, i), At(x, i), 0, false));
                if (i + 1 < lanes) segments.Add(new(At(x, i), At(x, i + 1), radius, forward != rotated));
            }
            candidates.Add(new(direction, pitch, length, drop, q, [.. segments]));
        }
        // Installation review remains mandatory even when the geometric checks pass.
        return new(candidates.Count == 0 ? Status.NO_SOLUTION_FOUND : Status.REVIEW_REQUIRED,
            candidates.OrderBy(c => c.LengthM).FirstOrDefault(), [.. rejected], candidates.Count);
    }
}
