using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;
using System.Xml.Linq;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void ExchangeChecks(Action<string,Action> Test,
        Network two, Network loop, Func<Project> Full)
    {
        Test("UFH-02 ideal manifold, equal zones and port identity", () =>
        {
            var n = Headers.Compile(Read<Manifold>("manifold"));
            var solved = Balancing.Run(n, true);
            Check(solved.Candidates == 9);
            double Q(string id) => solved.Result.Links.Single(x => x.Id == id).FlowM3S;
            Near(Q("West-coil"), Q("East-coil"), 1e-12); Near(Q("pump"), 2 * Q("West-in"), 1e-12);
        });
        Test("UFH-03 slab isothermal limit and energy on both grids", () =>
        {
            var data = Read<SlabInput>("slab");
            var equal = Slab.Evaluate(data with { WaterK = data.RoomK, BelowK = data.RoomK });
            Near(equal.Fine.UpW, 0, 1e-8);
            var result = Slab.Evaluate(data);
            foreach (var grid in new[] { result.Coarse, result.Fine })
            {
                Check(grid.UpW > 0 && grid.PeakK < data.WaterK && grid.LowK > data.BelowK);
                Near(grid.FromPipeW, grid.UpW + grid.DownW, 1e-5);
            }
        });
        Test("CON-02 assembly holds gate downstream work", () =>
        {
            var scope = Read<SiteScope>("scope");
            var work = Planning.Schedule(AssemblyPlanning.Derive(two, scope), NetworkSolver.Solve(two));
            Check(work.Blocked && work.Unassigned.Length == 0 && work.Items.Last().Stage == 5);
            Reject("scope.mapping", () => AssemblyPlanning.Derive(two, scope with { Assemblies = scope.Assemblies.Skip(1).ToArray() }));
        });
        Test("REP-02 source shortfall propagates into print and proposed work", () =>
        {
            var n = two with { Links = two.Links.Select(l => l is Source h ? h with { CapacityW = 1000 } : l).ToArray() };
            var r = EntryPoint.Calculate(Full() with { Network = n });
            Check(r.Status == Status.INFEASIBLE && r.Work!.Blocked && r.Work.Reasons!.Any(x => x.Contains("1100 W")));
            Check(Report.Render(r, false).Contains("1100 W") && Report.Render(r, true).Contains("Keine Montagefreigabe"));
        });
        Test("HYD-05 dense and sparse agree at 1 to 64 cycles with reversed and near-zero branches", () =>
        {
            foreach (int rank in new[] { 1, 4, 16, 32, 64 })
            {
                Link Branch(int index) => new Emitter("e" + index, index % 2 == 0 ? "b" : "a", index % 2 == 0 ? "a" : "b",
                    index == rank - 1 && rank > 1 ? 1e17 : 8e11 * (1 + index));
                var trial = loop with { Links = [loop.Links[0], .. Enumerable.Range(0, rank).Select(Branch)] };
                Solution Measure(bool sparse)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var sol = NetworkSolver.Solve(trial, sparse: sparse);
                    watch.Stop();
                    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                    Console.WriteLine($"HYD-05 rank {rank}, sparse {sparse}, {watch.Elapsed.TotalMilliseconds:F3} ms, {bytes} B");
                    Check(sol.MaxLoopResidualPa <= 1e-5 && sol.MaxMassResidualKgS <= 1e-9);
                    return sol;
                }
                var dense = Measure(false);
                var sparse = Measure(true);
                foreach (var (a, b) in dense.Links.Zip(sparse.Links)) Near(a.FlowM3S, b.FlowM3S, 1e-12);
            }
        });
        Test("PRD-03 stage source digest, quarantine bad record and parse equivalent XML", () =>
        {
            var evidence = Read<ProductEvidence>("evidence");
            var path = Path.Combine(AppContext.BaseDirectory, "radiators.csv");
            var batch = CatalogImport.Stage(path, evidence, new(2026, 1, 1));
            Check(batch.Products.Single().Id == "TEST1" && batch.Rejected.Single().Record == 2);
            var dir = Directory.CreateTempSubdirectory("products-");
            try
            {
                var xml = Path.Combine(dir.FullName, "test.xml");
                var rows = File.ReadAllLines(path);
                var fields = rows[0].Split(',').Zip(rows[1].Split(','), (k, v) => new XAttribute(k, v));
                new XDocument(new XElement("radiators", new XAttribute("schemaVersion", 1), new XElement("radiator", fields))).Save(xml);
                string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(xml)));
                var second = CatalogImport.Stage(xml, evidence with { SourceSha256 = sha }, new(2026, 1, 1));
                Check(second.Products.Single() with { Evidence = evidence } == batch.Products.Single());
                try { CatalogImport.Stage(xml, evidence, new(2026, 1, 1)); throw new Exception("Stale digest accepted"); }
                catch (InvalidDataException) { }
            }
            finally { dir.Delete(true); }
        });
        Test("HYD-06 counterflow boundary and isolated secondary fluid", () =>
        {
            var pair = Read<TransferCase>("transfer");
            var result = Transfer.Solve(pair);
            Near(result.TransferW, 2100, 1e-6);
            Check(result.Status == Status.REVIEW_REQUIRED && result.RequiredConductanceWK > 0);
            Near(result.PrimaryHeat.Links.Single(t => t.Id == pair.PrimarySink).HeatAddedW, -2100, 1e-6);
            Check(Transfer.Solve(pair with { ConductanceWK = 1 }).Status == Status.INFEASIBLE);
            Check(Transfer.Solve(pair with { Primary = two }).Status == Status.INFEASIBLE);
        });
        Test("GEO-02 REP-03 adopt one drawn pipe and verify saved geometry against hydraulic length", () =>
        {
            var drawing = Drawing.Open(Path.Combine(AppContext.BaseDirectory, "room.dxf"));
            var route = Routing.Find(drawing, Read<RouteSpec>("route"));
            var project = EntryPoint.AdoptLength(Full(),route.Drawing,3,"S-11");
            var run = EntryPoint.Calculate(project);
            var pipe = run.Input.Links.OfType<Pipe>().Single(p=>p.Id=="S-11");
            Near(pipe.LengthM,7.2,1e-9);
            Check(pipe.Geometry?.SourceId=="Proposed" && run.DesignSha256!=EntryPoint.Calculate(Full()).DesignSha256);
            Check(System.Net.WebUtility.HtmlDecode(Report.Render(run,true)).Contains("Übernommene Rohrlängen"));
            var altered=project.Network with { Links=project.Network.Links.Select(l=>l.Id==pipe.Id ? pipe with {LengthM=4}:l).ToArray() };
            Reject("edge.characteristic",()=>NetworkSolver.Solve(altered));
            try { EntryPoint.AdoptLength(Full(),route.Drawing,1,"S-11");throw new Exception("Closed outline was accepted."); }
            catch(InvalidDataException){}
        });
    }
}
