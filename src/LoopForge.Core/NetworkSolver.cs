namespace LoopForge.Core;

public static class NetworkSolver
{
    public const double PressureTolerancePa = 1e-5;
    public const double MassToleranceKgS = 1e-9;

    public static Solution Solve(Network n, int iterationLimit = 80, bool sparse = false)
    {
        Validation.Check(n);
        var graph = new Topology(n);
        var cycles = graph.Cycles;
        int m = n.Links.Length;
        double[] q = new double[m];

        double[] Drops(double[] flows) =>
            n.Links.Select((e, i) => Hydraulics.Drop(n.Fluid, e, flows[i])).ToArray();

        double[] Residual(double[] drops) =>
            cycles.Select(c => c.Select((s, i) => s * drops[i]).Sum()).ToArray();

        double[] Project(double[] dx) =>
            Enumerable.Range(0, m).Select(i => cycles.Select((c, j) => c[i] * dx[j]).Sum()).ToArray();

        // A nonzero probe gives quadratic paths a finite trial slope at rest.
        double[] Correction(double[] residual)
        {
            var slope = new double[m];
            for (int i = 0; i < m; i++)
            {
                double h = Math.Max(1e-10, Math.Abs(q[i]) * 1e-5);
                if (q[i] == 0) h = 1e-6;
                double At(double x) => Hydraulics.Drop(n.Fluid, n.Links[i], x);
                slope[i] = (At(q[i] + h) - At(q[i] - h)) / (2 * h);
            }
            if (sparse) return LinearSystem.Sparse(cycles,slope,residual);
            var matrix = new double[cycles.Count, cycles.Count];
            for (int a = 0; a < cycles.Count; a++)
                for (int b = 0; b <= a; b++)
                {
                    double entry = 0;
                    for (int i = 0; i < m; i++) entry += cycles[a][i] * cycles[b][i] * slope[i];
                    matrix[a, b] = matrix[b, a] = entry;
                }
            return LinearSystem.Solve(matrix,residual);
        }

        for (int iteration = 0; iteration <= iterationLimit; iteration++)
        {
            double[] drops = Drops(q);
            double[] residual = Residual(drops);
            double error = residual.Max(Math.Abs);
            if (!double.IsFinite(error)) break;
            if (error <= PressureTolerancePa)
            {
                // Check rank even for an apparently balanced system of ideal pressure sources.
                if (iteration == 0) Correction(residual);
                return Recover(n, graph, q, drops, error, iteration);
            }
            if (iteration == iterationLimit) break;
            var delta = Project(Correction(residual));
            bool improved = false;
            for (double alpha = 1; alpha >= 1.0 / (1 << 24); alpha /= 2)
            {
                var trial = q.Select((value, i) => value - alpha * delta[i]).ToArray();
                if (trial.Any(x => !double.IsFinite(x))) continue;
                if (Residual(Drops(trial)).Max(Math.Abs) < error)
                {
                    q = trial;
                    improved = true;
                    break;
                }
            }
            if (!improved) break;
        }
        throw new EngineeringException(Status.NON_CONVERGED, "solver.convergence",
            "The pressure residual did not reach tolerance. Check units, pump curves and resistance scales.");
    }

    private static Solution Recover(Network n, Topology graph, double[] q, double[] drops,
        double error, int iterations)
    {
        var mass = new double[n.Nodes.Length];
        var pressure = new double[n.Nodes.Length];
        var flows = new Flow[q.Length];
        double rho = n.Fluid.DensityKgM3;
        foreach (var s in graph.Tree)
            pressure[s.Node] = pressure[s.Parent] - s.Sign * drops[s.Edge] +
                rho * 9.80665 * (n.Nodes[s.Parent].ElevationM - n.Nodes[s.Node].ElevationM);
        for (int i = 0; i < q.Length; i++)
        {
            var edge = n.Links[i];
            mass[graph.From[i]] -= rho * q[i];
            mass[graph.To[i]] += rho * q[i];
            if (edge is Pump && (q[i] < 0 || drops[i] > PressureTolerancePa))
                throw new EngineeringException(Status.INFEASIBLE, "pump.range",
                    "Required flow or head is outside the forward pump curve.", edge.Id);
            PipeState? pipe = edge is Pipe p ? Hydraulics.PipeLoss(n.Fluid, p, q[i]) : null;
            double? target = edge is Emitter { Design: { } d } ? Hydraulics.DesignFlow(n.Fluid, d) : null;
            flows[i] = new(edge.Id, q[i], drops[i], pipe?.VelocityMS, pipe?.Reynolds, pipe?.DarcyFactor,
                (edge as Valve)?.Selected, target, Math.Abs(q[i]) / target - 1);
            if (target is double t && (!Validation.Positive(t) || !double.IsFinite(flows[i].RelativeError!.Value)))
                throw new EngineeringException(Status.INVALID_INPUT, "design.range", "Check design input scales.", edge.Id);
        }
        double imbalance = mass.Max(Math.Abs);
        if (!double.IsFinite(imbalance) || imbalance > MassToleranceKgS || pressure.Any(p => !double.IsFinite(p)))
            throw new EngineeringException(Status.NON_CONVERGED, "solver.recovery", "Mass or pressure recovery failed.");
        return new(iterations, graph.Cycles.Count, error, imbalance,
            n.Nodes.Select((v, i) => new NodeState(v.Id, pressure[i], mass[i])).ToArray(), flows);
    }
}
