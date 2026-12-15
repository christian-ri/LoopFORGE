using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LoopForge.Core;
using EntryPoint = LoopForge.Cli.Program;

namespace LoopForge.Tests;

internal static class Program
{
    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, $"{name}.json");
    private static T Read<T>(string name) where T : class => EntryPoint.Parse<T>(File.ReadAllBytes(Fixture(name)));
    private static void Check(bool value, string failure = "Assertion failed")
    {
        if (!value) throw new Exception(failure);
    }
    private static void Near(double a, double b, double epsilon)
        => Check(Math.Abs(a - b) <= epsilon, $"Expected {b:G16} ± {epsilon:G4}, got {a:G16}");
    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (EngineeringException e) when (e.Issue.Code == code) { return; }
        throw new Exception($"Expected rejection {code}");
    }

    private static int Main()
    {
        int count = 0, failures = 0;
        void Test(string name, Action test)
        {
            count++;
            try { test(); Console.WriteLine($"PASS {name}"); }
            catch (Exception e) { failures++; Console.Error.WriteLine($"FAIL {name}: {e}"); }
        }

        var two = Read<Network>("two-pipe");
        var one = Read<Network>("one-pipe");
        var water = new Fluid(1000, .001, 4000);
        var pipe = new Pipe("tube", "a", "b", 10, .02, 0, 0);
        var loop = new Network(1, "Analytic", "Synthetic", water, "a", [new("a", 0), new("b", 0)],
            [new Pump("pump", "a", "b", 10000, 2e11), new Emitter("load", "b", "a", 8e11)]);
        var plan = Read<WorkPlan>("work");
        var panel = Read<FloorInput>("floor");
        var catalog = Read<DesignInput>("products");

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
            Reject("graph.bridge", () => NetworkSolver.Solve(loop with { Nodes = [.. loop.Nodes, new("x", 0)],
                Links = [.. loop.Links, pipe with { To = "x" }] }));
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
            Check(study.Baseline.MaxRelativeError > .32 && study.Result.MaxRelativeError < 1e-5);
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
        Test("PRD-01 RAD-01 product envelope and correction", () =>
        {
            var state = new Temperature("E-11", 323.15, 313.15, -1260);
            var selected = Design.Size(catalog.Rooms[0], catalog.Products, state, 1260);
            Near(selected.OutputW!.Value, 3300 * Math.Pow(.5, 1.3), 1e-7);
            Check(Design.Size(catalog.Rooms[1], catalog.Products, state, 1260).Product == null);
            Check(Design.Size(catalog.Rooms[0], catalog.Products, state with { OutletK = 275 }, 100).Product == null);
            Reject("design.input", () => Design.Explore(two, catalog with { Products = [catalog.Products[0] with { License = "" }] }));
        });
        Test("OPT-01 diameter study rebalances and rejects constraint violations", () =>
        {
            var result = Design.Explore(two, catalog);
            Check(result.Candidates[0].Rejections.Contains("gradient"));
            Check(result.ParetoDiametersM is [.019]);
            Near(result.Candidates[2].PumpHydraulicW, .7, .00001);
        });
        Test("UFH-01 arc continuity, length and wall bounds", () =>
        {
            var result = Floor.Route(panel);
            Check(result.Status == Status.REVIEW_REQUIRED && result.Eligible == 6);
            var path = result.Preview!;
            double length = 0, margin = panel.WallClearanceM + panel.OuterDiameterM / 2;
            Point last = path.Segments[0].Start;
            foreach (var s in path.Segments)
            {
                Check(last == s.Start);
                double chord = Math.Sqrt(Math.Pow(s.Start.X - s.End.X, 2) + Math.Pow(s.Start.Y - s.End.Y, 2));
                if (s.RadiusM > 0)
                {
                    Near(chord, s.RadiusM * 2, 1e-10);
                    Check(s.RadiusM >= panel.MinBendRadiusM);
                }
                length += s.RadiusM == 0 ? chord : Math.PI * s.RadiusM;
                Check(s.End.X >= margin && s.End.Y >= margin &&
                      s.End.X <= panel.WidthM - margin && s.End.Y <= panel.HeightM - margin);
                last = s.End;
            }
            Near(length, path.LengthM, 1e-10);
            XDocument.Parse(LoopForge.Cli.Graphics.Floor(panel, path));
            Check(Floor.Route(panel with { MaxDropPa = 1 }).Status == Status.NO_SOLUTION_FOUND);
            Check(Floor.Route(panel with { MinBendRadiusM = .3 }).Preview == null);
        });
        Test("CON-01 COM-01 work dependencies and unverified records", () =>
        {
            var s = NetworkSolver.Solve(two);
            var work = Planning.Schedule(plan, s);
            Check(work.Items.Select(t => t.Stage).SequenceEqual([1, 1, 2, 2, 3, 4]));
            Check(work.Items.All(t => t.Inspection == Status.NOT_VERIFIED) && work.Unassigned.Length == 0);
            Reject("tasks.cycle", () => Planning.Schedule(plan with { Tasks = [plan.Tasks[0] with { Requires = ["plant"] }] }, s));
        });
        Test("COM-02 immutable design comparison and revision mismatch", () =>
        {
            var data = Read<Measurements>("readings");
            var study = Balancing.Run(two, true);
            string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(Fixture("two-pipe"))));
            var field = Commissioning.Compare(data, hash, study);
            Check(field.Status == Status.REVIEW_REQUIRED && field.Comparisons[0].WithinTolerance);
            Check(!field.Comparisons[1].WithinTolerance && field.Comparisons[1].SettingMatches == false);
            Reject("field.revision", () => Commissioning.Compare(data, "changed", study));
            Reject("field.revision", () => Commissioning.Compare(data, hash, Balancing.Run(two, false)));
        });
        Test("BIM-01 physical connections, open and external ports", () =>
        {
            var graph = Physical.Compile(Read<Snapshot>("ports"));
            Check(graph.Connections.Length == 1 && graph.Diagnostics.Any(d => d.Code == "bim.reference"));
            Check(graph.Diagnostics.Any(d => d.Code == "bim.open"));
        });
        Test("CORE-02 JSON round-trip and strict properties", () =>
        {
            var copy = EntryPoint.Parse<Network>(JsonSerializer.SerializeToUtf8Bytes(two, EntryPoint.Json));
            Near(NetworkSolver.Solve(copy).Links[0].FlowM3S, NetworkSolver.Solve(two).Links[0].FlowM3S, 0);
            string input = File.ReadAllText(Fixture("two-pipe"));
            foreach (string key in new[] { "unknown", "name" })
            {
                try { EntryPoint.Parse<Network>(Encoding.UTF8.GetBytes(input.Insert(1, $"\"{key}\":\"x\","))); }
                catch (JsonException) { continue; }
                throw new Exception($"Accepted {key}");
            }
        });
        Test("COM-02 reject timestamps without a time zone", () =>
        {
            string local = File.ReadAllText(Fixture("readings")).Replace("00Z", "00");
            try { EntryPoint.Parse<Measurements>(Encoding.UTF8.GetBytes(local)); }
            catch (JsonException) { return; }
            throw new Exception("Accepted a machine-dependent time zone.");
        });
        Test("HYD-04 reverse pump outside characteristic", () =>
        {
            var opposing = loop with
            {
                Links = [new Pump("strong", "a", "b", 20000, 1e11), new Pump("weak", "a", "b", 10000, 1e11)]
            };
            Reject("pump.range", () => NetworkSolver.Solve(opposing));
        });
        Test("VIS-01 arbitrary graph diagram fallback and XML escaping", () =>
        {
            var custom = loop with { Name = "Water & <steam>" };
            var diagram = XDocument.Parse(LoopForge.Cli.Graphics.Network(custom, NetworkSolver.Solve(custom), false));
            Check(diagram.Root?.Attribute("aria-label")?.Value == custom.Name);
            Check(diagram.Descendants().Attributes("data-link").Count() == 2);
        });
        Test("VIS-01 REP-01 real CLI, deterministic results and SVG coverage", () =>
        {
            var temp = Directory.CreateTempSubdirectory("loopforge-");
            try
            {
                byte[]? first = null;
                foreach (var lang in new[] { "de", "en" })
                {
                    var path = Path.Combine(temp.FullName, lang);
                    Check(EntryPoint.Main([Fixture("two-pipe"), path, "--balance", "--lang", lang, "--design",
                        Fixture("products"), "--floor", Fixture("floor"), "--work", Fixture("work"), "--readings", Fixture("readings")]) == 0);
                    var bytes = File.ReadAllBytes(Path.Combine(path, "results.json"));
                    Check(first == null || first.SequenceEqual(bytes));
                    first = bytes;
                    var svg = XDocument.Load(Path.Combine(path, "network.svg"));
                    var ids = svg.Descendants().Attributes("data-link").Select(x => x.Value).Order();
                    Check(ids.SequenceEqual(two.Links.Select(e => e.Id).Order()));
                    string html = File.ReadAllText(Path.Combine(path, "report.html"));
                    Check(html.Contains(lang == "de" ? "Ausgangszustand" : "Initial settings"));
                    Check(html.Contains("LoopFORGE") && html.Contains("NOT_VERIFIED"));
                }
            }
            finally { temp.Delete(true); }
        });
        Console.WriteLine($"{count - failures}/{count} checks passed.");
        return failures == 0 ? 0 : 1;
    }
}
