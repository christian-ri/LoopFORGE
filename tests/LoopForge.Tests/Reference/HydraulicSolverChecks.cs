using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void HydraulicSolverChecks(Action<string,Action> Test,
        Network two, Network one, Fluid water, Pipe pipe, Network loop)
    {
        Test("HYD-01 Poiseuille, stagnation and local loss", () =>
        {
            var loss = Hydraulics.PipeLoss(water, pipe, 1e-5);
            Near(loss.DropPa, 128 * .001 * 10 * 1e-5 / (Math.PI * Math.Pow(.02, 4)), 1e-12);
            Near(Hydraulics.Drop(water, pipe with { LocalK = 3 }, 1e-5) - loss.DropPa,
                1500 * Math.Pow(loss.VelocityMS, 2), 1e-10);
            Check(Hydraulics.PipeLoss(water, pipe, 0) is { DropPa: 0, DarcyFactor: null });
        });
        Test("HYD-01 Colebrook residual and transition continuity", () =>
        {
            foreach (var rough in new[] { 0, .001, .05 })
            {
                foreach (var re in new[] { 4000, 10000, 1e5, 1e7 })
                {
                    double x = 1 / Math.Sqrt(Hydraulics.Friction(re, rough));
                    Near(x + 2 * Math.Log10(rough / 3.7 + 2.51 * x / re), 0, 1e-11);
                }
                foreach (double boundary in new[] { 2000, 4000 })
                    Near(Hydraulics.Friction(boundary - 1e-5, rough), Hydraulics.Friction(boundary + 1e-5, rough), 1e-8);
            }
        });
        Test("HYD-01 signed monotone tube loss over 300 flows", () =>
        {
            double previous = 0;
            for (int i = 1; i <= 300; i++)
            {
                double q = i * 1e-6;
                double loss = Hydraulics.Drop(water, pipe, q);
                Check(loss > previous);
                Near(loss, -Hydraulics.Drop(water, pipe, -q), 1e-12);
                previous = loss;
            }
        });
        Test("HYD-02 analytic pump operating point", () =>
        {
            var s = NetworkSolver.Solve(loop);
            Near(s.Links[0].FlowM3S, 1e-4, 1e-13);
            Near(s.Links[1].DropPa, 8000, 1e-5);
            Near(s.Nodes[1].PressurePa, 8000, 1e-5);
        });
        Test("HYD-02 valve definition at reference density", () =>
        {
            var v = new Valve("v", "a", "b", "one", [new("one", 1.0)]);
            Near(Hydraulics.Drop(water, v, 1.0 / 3600), 1e5, 1e-9);
            Near(Hydraulics.Drop(water with { DensityKgM3 = 900 }, v, -1.0 / 3600), -90000, 1e-9);
        });
        Test("HYD-03 elevation invariance and hydrostatic gauge", () =>
        {
            var tall = loop with { Nodes = [new("a", 0), new("b", 20)] };
            var s = NetworkSolver.Solve(tall);
            Near(s.Links[0].FlowM3S, 1e-4, 1e-13);
            Near(s.Nodes[1].PressurePa, 8000 - 20 * 9.80665 * 1000, 1e-5);
        });
        Test("HYD-03 40 permutations and passive edge reversal", () =>
        {
            var reference = NetworkSolver.Solve(two).Links.ToDictionary(x => x.Id);
            var rng = new Random(73);
            for (int i = 0; i < 40; i++)
            {
                var links = two.Links.OrderBy(_ => rng.Next()).Select(e =>
                    e is Pump || rng.Next(2) == 1 ? e : e with { From = e.To, To = e.From }).ToArray();
                var s = NetworkSolver.Solve(two with { Links = links, ReferenceNode = two.Nodes[i % two.Nodes.Length].Id });
                Check(s.MaxMassResidualKgS < 1e-9 && s.MaxLoopResidualPa < 1e-5);
                foreach (var f in s.Links) Near(Math.Abs(f.FlowM3S), reference[f.Id].FlowM3S, 1e-12);
            }
        });
        Test("HYD-03 multiple pumps in series", () =>
        {
            var dual = loop with
            {
                Nodes = [.. loop.Nodes, new("c", 1)],
                Links = [loop.Links[0], new Pump("pump2", "b", "c", 10000, 0), new Emitter("load", "c", "a", 8e11)]
            };
            Near(NetworkSolver.Solve(dual).Links[0].FlowM3S, Math.Sqrt(20000 / 1e12), 1e-13);
        });
        Test("CORE-01 invalid and disconnected graphs", () =>
        {
            Reject("graph.disconnected", () => NetworkSolver.Solve(two with { Nodes = [.. two.Nodes, new("extra", 1)] }));
            Reject("edge.id", () => NetworkSolver.Solve(loop with { Links = [.. loop.Links, loop.Links[0]] }));
            Reject("edge.endpoint", () => NetworkSolver.Solve(loop with { Links = [pipe with { To = "x" }] }));
            Reject("node.reference", () => NetworkSolver.Solve(loop with { ReferenceNode = "x" }));
            Reject("edge.characteristic", () => NetworkSolver.Solve(loop with { Links = [pipe with { DiameterM = 0 }] }));
            Reject("graph.bridge", () => NetworkSolver.Solve(loop with
            {
                Nodes = [.. loop.Nodes, new("x", 0)],
                Links = [.. loop.Links, pipe with { To = "x" }]
            }));
        });
        Test("HYD-04 non-convergence and dependent ideal sources", () =>
        {
            Reject("solver.convergence", () => NetworkSolver.Solve(two, 0));
            Reject("solver.singular", () => NetworkSolver.Solve(loop with
            {
                Links = [new Pump("x", "a", "b", 5000, 0), new Pump("y", "a", "b", 5000, 0)]
            }));
        });
        Test("BAL-01 full-network search and independent target check", () =>
        {
            var study = Balancing.Run(two, true);
            Check(study is { Candidates: 9, Status: Status.FEASIBLE });
            Check(study.Baseline!.MaxRelativeError > .32 && study.Result.MaxRelativeError < 1e-5);
            Check(study.Result.Links.Where(f => f.Setting != null).All(f => f.Setting == "II"));
            Check(((Valve)two.Links[4]).Selected == "III");
            Near(study.Result.Links.Single(f => f.Id == "E-11").FlowM3S, 3e-5, 2e-10);
            Near(study.Result.Links.Single(f => f.Id == "E-12").FlowM3S, 2e-5, 2e-10);
            Near(study.Result.Links.Single(f => f.Id == "P-01").DropPa, -14000, .02);
        });
        Test("BAL-01 infeasible or missing tolerance", () =>
        {
            var result = Balancing.Run(two with { TargetTolerance = 1e-10 }, true);
            Check(result.Status == Status.INFEASIBLE && result.Diagnostics.Length == 2);
            Reject("balance.targets", () => Balancing.Run(two with { TargetTolerance = null }, true));
        });
        Test("THM-01 analytical one-pipe mixing and energy", () =>
        {
            var solution = NetworkSolver.Solve(one);
            var heat = Thermal.Evaluate(one, solution);
            Check(heat.Status == Status.FEASIBLE && solution.CycleCount == 2);
            Near(solution.Links.Single(e => e.Id == "B1").FlowM3S, 5e-5, 1e-13);
            Near(heat.Links.Single(e => e.Id == "E1").OutletK, 323.15, 1e-7);
            Near(heat.Links.Single(e => e.Id == "E2").InletK, 328.15, 1e-7);
            Near(heat.Links.Single(e => e.Id == "H1").HeatAddedW, 3600, 1e-6);
            Near(heat.EnergyResidualW!.Value, 0, 1e-6);
        });
        Test("THM-01 missing supply and insufficient capacity", () =>
        {
            Check(Thermal.Evaluate(loop, NetworkSolver.Solve(loop)).Status == Status.INSUFFICIENT_DATA);
            var small = one with { Links = one.Links.Select(e => e is Source h ? h with { CapacityW = 1500 } : e).ToArray() };
            Check(Thermal.Evaluate(small, NetworkSolver.Solve(small)).Status == Status.INFEASIBLE);
        });
    }
}
