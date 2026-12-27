using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void OperatingPointChecks(Action<string,Action> Test,
        Network two, Fluid water, FloorInput panel, DesignInput catalog, Func<Project> Full)
    {
        Test("BAL-02 recover parallel pumps and report exhausted settings", () =>
        {
            var n = Read<Network>("parallel-pumps");
            var good = Balancing.Run(n, true);
            Check(good is { Baseline: null, Candidates: 2, Rejected: 1, Unresolved: 0, Status: Status.FEASIBLE });
            Check(good.Diagnostics.Single().Code == "baseline.pump.range");
            Near(good.Result.Links.Single(x => x.Id == "E1").FlowM3S, .000389628, 1e-9);
            Network Edit(Func<Valve, Valve> f) => n with { Links = n.Links.Select(l => l is Valve v ? f(v) : l).ToArray() };
            var high = Balancing.Run(Edit(v => v with { Selected = "high" }), true);
            Near(high.Result.MaxRelativeError, good.Result.MaxRelativeError, 1e-12);
            var partial = Balancing.Run(Edit(v => v with { Settings = [new Setting("low", 1e-12), v.Settings[1]] }), true);
            Check(partial.Unresolved == 1 && partial.Rejected == 0 && partial.Result.Links.Single(x => x.Id == "V1").Setting == "high");
            Reject("balance.exhausted", () => Balancing.Run(Edit(v => v with { Settings = [v.Settings[0]] }), true));
        });
        Test("THM-03 RAD-02 cold supply, insufficient product and unknown curve", () =>
        {
            var cold = two with { Links = two.Links.Select(l => l is Source s ? s with { SupplyK = 290 } : l).ToArray() };
            var op = Coupling.Solve(cold, true, catalog);
            Check(op.Coverage.All(c => c.AvailableW == 0 && c.UnmetW == c.RequestedW && c.Status == Status.INFEASIBLE));
            Near(op.Heat.Links.Sum(t => Math.Abs(t.HeatAddedW)), 0, 1e-5);
            Check(Coupling.Solve(two, true).Coverage.All(c => c.Status == Status.NOT_VERIFIED && c.AvailableW == null));
            var low = Coupling.Solve(two, true, catalog with { Products = [catalog.Products.First()] });
            Check(low.Coverage.Single(c => c.Emitter == "E-11").UnmetW > 100);
            Reject("thermal.iteration", () => Coupling.Solve(cold, true, catalog, null, 1));
        });
        Test("BIM-03 reviewed assemblies reproduce the independent network", () =>
        {
            var snap = Read<Snapshot>("building-ports");
            var mapping = Read<Enrichment>("enrichment");
            var n = Mapping.Compile(snap, mapping).Network!;
            Check(n.Links.All(e => e.Bim?.Document == snap.Document));
            var a = Balancing.Run(n, true).Result; var b = Balancing.Run(two, true).Result;
            foreach (var flow in a.Links) Near(flow.FlowM3S, b.Links.Single(l => l.Id == flow.Id).FlowM3S, 1e-12);
            Check(Mapping.Compile(snap, mapping with { Elements = mapping.Elements.Skip(1).ToArray() }).Network == null);
            Reject("bim.document", () => Mapping.Compile(snap, mapping with { Document = "other" }));
        });
        Test("CORE-03 COM-04 freeze revision and invalidate stale measurements", () =>
        {
            var project = Full(); var measurements = Read<Measurements>("readings");
            var before = EntryPoint.Calculate(project, measurements);
            var revised = project with { AcceptedDiameterM = .019 };
            var after = EntryPoint.Calculate(revised);
            Check(after.DesignSha256 != before.DesignSha256);
            Check(after.Input.Links.OfType<Pipe>().Where(p => catalog.SizePipes.Contains(p.Id)).All(p => p.DiameterM == .019));
            Reject("field.revision", () => EntryPoint.Calculate(revised, measurements));
            Reject("field.revision", () => EntryPoint.Calculate(project with { Catalog = catalog with { Currency = "USD" } }, measurements));
            Reject("design.accept", () => EntryPoint.Calculate(project with { AcceptedDiameterM = .012 }));
            var copy = EntryPoint.Parse<Project>(JsonSerializer.SerializeToUtf8Bytes(after.Original, EntryPoint.Json));
            Check(EntryPoint.Calculate(copy).DesignSha256 == after.DesignSha256);
        });
        Test("PRD-02 RAD-03 reject revoked and nonhydronic catalog records", () =>
        {
            var date = new DateOnly(2026, 1, 1);
            var evidence = new ProductEvidence("dual-fuel", "SI", new string('a', 64), date, date, true, false, "review", "test", ["hydronic"]);
            var r = catalog.Products[0] with { Evidence = evidence, Verification = "user" };
            Products.Check(r, date);
            Reject("product.evidence", () => Products.Check(r, date.AddDays(1)));
            Reject("product.evidence", () => Products.Check(r with { Evidence = evidence with { Revoked = true } }, date));
            Reject("product.evidence", () => Products.Check(r with { Evidence = evidence with { Modes = ["electric"] } }, date));
        });
        Test("FLU-01 THM-02 bilinear interpolation, range and pipe transfer", () =>
        {
            var grid = new FluidGrid("synthetic", .25, [new(300,0,water),new(340,0,new(980,.001,4000)),
                new(300,.5,new(1040,.003,3800)),new(340,.5,new(1020,.003,3800))]);
            var value = grid.At(320);
            Near(value.DensityKgM3, 1010, 1e-10); Near(value.ViscosityPaS, .002, 1e-12); Near(value.HeatCapacityJKgK, 3900, 1e-10);
            Reject("fluid.range", () => grid.At(290));
            var losses = two with { Links = two.Links.Select(e => e is Pipe { Id: "S-01" } p ? p with { HeatLoss = new(3, 293.15) } : e).ToArray() };
            var op = Coupling.Solve(losses, true, catalog);
            var pipeT = op.Heat.Links.Single(t => t.Id == "S-01");
            Near(pipeT.OutletK, 293.15 + 30 * Math.Exp(-3 / (op.Study.Result.Links.Single(f => f.Id == "S-01").FlowM3S * 4200000)), 1e-7);
        });
        Test("LOAD-01 independent envelope, bridge, ventilation and adjacent space", () =>
        {
            var load = new LoadCase("E-11", "synthetic", 294, [new(10, .5, 274), new(4, 1, 289)], [new(5, .1, 274)], .02, 1200, 274);
            var pieces = load.Evaluate();
            Near(pieces.TransmissionW, 120, 1e-12); Near(pieces.BridgesW, 10, 1e-12); Near(pieces.VentilationW, 480, 1e-12);
            Near(Review.Prepare(two, new(new(2026, 1, 1), [load])).Links.OfType<Emitter>().First().Design!.LoadW, 610, 1e-12);
        });
        Test("STD-02 GEN-01 HYD-07 BAL-03 REP-02 active limits and blocked work", () =>
        {
            var date = new DateOnly(2026, 1, 1);
            var rule = new Profile("test", "synthetic", date, date, "fixture", "test", [new("P-01", "flowM3S", .001, null, "project", "fixture")]);
            var r = EntryPoint.Calculate(Full() with { Scenario = new(date, Rules: rule) });
            Check(r.Review.Paths.Count(x => x.Critical) == 1 && r.Review.Paths.All(x => x.OperatingValveShare is > 0 and < 1));
            Near(r.Review.Violations.Single().Difference, .001 - r.Hydraulic.Result.Links.Single(f => f.Id == "P-01").FlowM3S, 1e-12);
            Check(r.Status == Status.INFEASIBLE && r.Work is { Blocked: true } && r.Work.Reasons!.Any(x => x.Contains("P-01")));
            Check(Report.Render(r, true).Contains("Gesamt · INFEASIBLE"));
            Reject("rules.profile", () => EntryPoint.Calculate(Full() with { Scenario = new(date.AddDays(1), Rules: rule) }));
        });
        Test("GEO-02 ROUTE-01 nonconvex millimetre DXF, column and blocked route", () =>
        {
            var d = Drawing.Open(Path.Combine(AppContext.BaseDirectory, "room.dxf"));
            var spec = Read<RouteSpec>("route");
            var r = Routing.Find(d, spec);
            Near(r.Route.LengthM, 7.2, 1e-8); Near(r.MinDistanceM, .2, 1e-8); Check(r.Bends == 2);
            Reject("route.anchor", () => Routing.Find(d, spec with { Anchors = [new(3, 2), new(4, 2)] }));
            var wall = new Trace("wall", "block", [new(2, 0), new(2, 4.6)]);
            Reject("route.grid", () => Routing.Find(d with { Lines = [d.Lines[0], wall] }, spec));
        });
        Test("REP-03 IFC and DXF preserve 3D metre coordinates and panel length", () =>
        {
            var dir = Directory.CreateTempSubdirectory("cad-");
            try
            {
                var drawing = Drawing.Panel(panel, Floor.Route(panel).Preview!);
                drawing = drawing with { Lines = [.. drawing.Lines, new("riser", "Pipe", [new(-1, 0, 2), new(1, 0, 7)])] };
                foreach (string ext in new[] { "dxf", "ifc" })
                {
                    string path = Path.Combine(dir.FullName, "Prüfung." + ext);
                    EntryPoint.ExportDrawing(drawing, path);
                    var check = Drawing.Open(path);
                    Check(check.Lines.Length == 3);
                    foreach (var (a, b) in drawing.Lines.Zip(check.Lines))
                    {
                        Check(a.Points.Length == b.Points.Length);
                        foreach (var (p, q) in a.Points.Zip(b.Points)) Near((p - q).Length, 0, 1e-8);
                    }
                }
            }
            finally { dir.Delete(true); }
        });
    }
}
