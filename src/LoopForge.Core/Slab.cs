namespace LoopForge.Core;

public record SlabInput(FloorInput Panel, string Origin, double WaterK, double RoomK, double BelowK,
    double PipeConductanceWMK, double SheetConductanceWK, double CoverM2KW, double FilmM2KW,
    double BelowM2KW, double MaximumSurfaceK, int Cells);
public record SurfaceResult(int Columns, int Rows, double UpW, double DownW, double FromPipeW, double[] TemperaturesK)
{
    public double PeakK => TemperaturesK.Max();
    public double LowK => TemperaturesK.Min();
}
public record SlabStudy(Status Status, SurfaceResult Coarse, SurfaceResult Fine, double DeltaW, double DeficitW);

public static class Slab
{
    // Thin sheet, insulated edges, uniform water temperature, fixed upper and lower boundaries.
    // Cell-centred finite volumes. Deposit line conductance in proportion to arc length.
    public static SlabStudy Evaluate(SlabInput s)
    {
        if (s.Panel == null || s.Cells is < 4 or > 48 || string.IsNullOrWhiteSpace(s.Origin) ||
            !new[]{s.WaterK,s.RoomK,s.BelowK,s.PipeConductanceWMK,s.SheetConductanceWK,s.FilmM2KW,
                s.BelowM2KW,s.MaximumSurfaceK}.All(Validation.Positive) || !double.IsFinite(s.CoverM2KW) || s.CoverM2KW < 0)
            throw new EngineeringException(Status.INVALID_INPUT, "slab.data", "Specify finite assembly and boundary data and 4–48 cells.");
        var p = s.Panel;
        var loop = Floor.Route(p).Preview ?? throw new EngineeringException(Status.NO_SOLUTION_FOUND, "slab.layout", "No layout.");
        SurfaceResult Solve(int n)
        {
            double dx = p.WidthM / n, dy = p.HeightM / n, area = dx * dy;
            double up = area / (s.CoverM2KW + s.FilmM2KW), down = area / s.BelowM2KW;
            double gx = s.SheetConductanceWK * dy / dx, gy = s.SheetConductanceWK * dx / dy;
            var pipe = new double[n * n];
            foreach (var segment in loop.Segments)
            {
                var a = segment.Start; var b = segment.End;
                double length = segment.RadiusM > 0 ? Math.PI * segment.RadiusM : Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
                double samples = Math.Ceiling(length / Math.Min(dx, dy) * 8);
                if (samples > 100000) throw new EngineeringException(Status.INVALID_INPUT, "slab.aspect", "Check panel aspect ratio.");
                for (int j = 0; j < samples; j++)
                {
                    double t = (j + .5) / samples;
                    double x = a.X + (b.X - a.X) * t, y = a.Y + (b.Y - a.Y) * t;
                    if (segment.RadiusM > 0)
                    {
                        double angle = Math.Atan2(a.Y - b.Y, a.X - b.X) + (segment.Clockwise ? 1 : -1) * t * Math.PI;
                        x = (a.X + b.X) / 2 + segment.RadiusM * Math.Cos(angle);
                        y = (a.Y + b.Y) / 2 + segment.RadiusM * Math.Sin(angle);
                    }
                    pipe[(int)(y / dy) * n + (int)(x / dx)] += s.PipeConductanceWMK * length / samples;
                }
            }
            var temp = Enumerable.Repeat(s.RoomK, n * n).ToArray();
            for (int pass = 0; pass < 15000; pass++)
            {
                double diff = 0;
                for (int k = 0; k < temp.Length; k++)
                {
                    double sum = up * s.RoomK + down * s.BelowK + pipe[k] * s.WaterK;
                    double weight = up + down + pipe[k];
                    void Neighbor(int i, double g) { weight += g; sum += g * temp[i]; }
                    if (k % n > 0) Neighbor(k - 1, gx);
                    if (k % n < n - 1) Neighbor(k + 1, gx);
                    if (k >= n) Neighbor(k - n, gy);
                    if (k < n * (n - 1)) Neighbor(k + n, gy);
                    double next = sum / weight;
                    diff = Math.Max(diff, Math.Abs(next - temp[k])); temp[k] = next;
                }
                if (diff > 1e-9) continue;
                double outW = temp.Sum(t => up * (t - s.RoomK)), lower = temp.Sum(t => down * (t - s.BelowK));
                double heat = temp.Select((t, k) => pipe[k] * (s.WaterK - t)).Sum();
                if (!double.IsFinite(heat + outW + lower) || Math.Abs(heat - outW - lower) > 1e-5) continue;
                return new(n, n, outW, lower, heat, [.. temp.Select(t => s.RoomK + (t - s.RoomK) * s.FilmM2KW / (s.CoverM2KW + s.FilmM2KW))]);
            }
            throw new EngineeringException(Status.NON_CONVERGED, "slab.convergence", "Check mesh, sheet conductivity and boundaries.");
        }
        var a = Solve(s.Cells); var b = Solve(2 * s.Cells);
        bool fail = b.UpW < p.LoadW || b.PeakK > s.MaximumSurfaceK;
        return new(fail ? Status.INFEASIBLE : Status.REVIEW_REQUIRED, a, b, b.UpW - a.UpW, Math.Max(0, p.LoadW - b.UpW));
    }
}
