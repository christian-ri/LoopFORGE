using LoopForge.Core;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void ProjectWorkflowChecks(Action<string,Action> Test,
        Network two, Network loop, WorkPlan plan, FloorInput panel, DesignInput catalog)
    {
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
            XDocument.Parse(LoopForge.Application.Graphics.Floor(panel, path));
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
            string hash = EntryPoint.Calculate(new(two, true, catalog, panel, plan)).DesignSha256;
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
            var diagram = XDocument.Parse(LoopForge.Application.Graphics.Network(custom, NetworkSolver.Solve(custom), false));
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
                    Check(EntryPoint.Execute([Fixture("two-pipe"), path, "--balance", "--lang", lang, "--design",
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
    }
}
