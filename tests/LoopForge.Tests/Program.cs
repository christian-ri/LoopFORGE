using LoopForge.Exchange;
using LoopForge.Application;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using LoopForge.Core;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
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

        EvidenceCases(Test);
        TemperatureCases(Test);
        GuideCases(Test);
        IfcCases(Test);
        var two = Read<Network>("two-pipe");
        var one = Read<Network>("one-pipe");
        // Existing UFH-10 synthetic characteristic. Ideal black enclosure for UFH-006.
        static FloorRoom PanelRoom(FloorRoom room,bool fixedReturn=true,double pitch=.15)=>room with {
            Exchange=new("Synthetic black enclosure",0,1,room.SetpointC+273.15,fixedReturn),
            SurfaceCharacteristics=[new("Synthetic UFH-10","Fixture",pitch,.012,.016,room.FinishM2KW,10,40,1,1,40)]};
        static CircuitDownwardBoundary PathBelow(double temperature=8,double resistance=1)=>
            new(temperature,resistance,"Synthetic water path"){WaterReferencedWithInsulatedLeads=true};
        static FloorBuilding PanelStudy(FloorBuilding building,bool fixedReturn=true,double pitch=.15)
        {
            var layout=BuildingLayout.Default();
            return building with { Rooms=building.Rooms.Select(r=>PanelRoom(r,fixedReturn,pitch)).ToArray(),
                Layout=layout with {Levels=[layout.Levels[0] with {CircuitBoundary=PathBelow()}]}};
        }
        var water = new Fluid(1000, .001, 4000);
        var pipe = new Pipe("tube", "a", "b", 10, .02, 0, 0);
        var loop = new Network(1, "Analytic", "Synthetic", water, "a", [new("a", 0), new("b", 0)],
            [new Pump("pump", "a", "b", 10000, 2e11), new Emitter("load", "b", "a", 8e11)]);
        var plan = Read<WorkPlan>("work");
        var panel = Read<FloorInput>("floor");
        var catalog = Read<DesignInput>("products");

        Test("BIM-09 Host capture splits shared walls and preserves unresolved boundaries and source revisions", () =>
        {
            FloorRoom Room(string id,double x,double width,double depth)
            {
                var box=new PlanBox(x,0,width,depth);
                return new(id,id,[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                    { ModelElement=id,ModelRevision="1" };
            }
            var input=BuildingFloor.Empty("Capture") with { SourceDocument="model",
                Rooms=[Room("A",0,4,4),Room("B",4,2,3)],Site=new("Test","","Deutschland","Synthetic",true) };
            var edges=new List<ModelEdge>();
            foreach(var room in input.Rooms)
            foreach(var (a,b) in RoomContour.Edges(RoomContour.Rectangle(room.Outline[0])))
            {
                bool inner=a.X==4 && b.X==4;
                var part=new ModelPart(inner?"shared":room.Id+edges.Count,"1","Wall",inner?"I":"E","1","Synthetic");
                edges.Add(new(room.Id,a,b,part,!inner,.2));
            }
            var slab=new ModelPart("slab","1","Floor","T","1","Slab");
            var source=new ModelEnvelope("Level",[..edges],[new("A","Bottom",16,slab),new("A","Top",16,null)],
                [new("window","1","Window","W","1","Synthetic")]);
            var building=ModelEnvelopeAnalysis.Attach(input,source);
            var areas=ModelEnvelopeAnalysis.Analyze(building);
            Near(areas["A"].SharedM2,9,1e-8);
            Near(areas["B"].SharedM2,9,1e-8);
            Near(areas["A"].ExteriorM2,36,1e-8);
            Near(areas["A"].BottomM2,16,1e-8);
            Near(areas["A"].TopM2,0,1e-8);
            Near(areas["A"].UnassignedM2,16,1e-8);
            var exterior=building.Plan!.Walls.First(w=>w.RoomId=="A" && w.AdjacentId==null);
            var glazed=building with { Plan=building.Plan with {
                Openings=[new("opening",exterior.Id,OpeningKind.Window,0,2,1,1.3)] } };
            var summary=ModelEnvelopeAnalysis.Analyze(glazed)["A"];
            Near(summary.ExteriorM2,34,1e-8);
            Near(summary.ExteriorConductanceWK,34/(.17+.20/.60+.12/.036)+2.6,1e-8);
            Check(areas["A"].UnresolvedSegments==1 && areas["B"].UnresolvedSegments==0);
            Check(building.Plan!.Walls.Count(w=>w.ModelHostId=="shared")==1);
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(building,EntryPoint.Json));
            BuildingReview.MatchSnapshot(building,saved);
            try
            {
                BuildingReview.MatchSnapshot(building,saved with { EnvelopeSource=source with {
                    Inserts=[source.Inserts[0] with { Revision="2" }] } });
                throw new Exception("Stale insert accepted.");
            }
            catch(InvalidDataException) { }
            var single=input with { Rooms=[input.Rooms[0]] };
            var complete=ModelEnvelopeAnalysis.Attach(single,source with {
                Edges=edges.Where(e=>e.RoomId=="A").Select(e=>e with {Exterior=true}).ToArray() });
            try { BuildingCalculation.Calculate(complete); throw new Exception("Unreviewed source accepted."); }
            catch(InvalidDataException) { }
            Check(BuildingCalculation.Calculate(complete with {ReviewedModelAssumptions=true}).RoomTargetsW>0);
        });

        Test("LOAD-06 Reject missing, duplicated and incorrectly assigned room boundaries", () =>
        {
            FloorRoom Box(string id,double x,double y)
            {
                var box=new PlanBox(x,y,3,3);
                return new(id,id,[box],[],[],20,2.5,.5,"Tile",.01,29,new(x,y))
                    { Contour=RoomContour.Rectangle(box) };
            }
            var room=Box("Center",0,0);
            var project=BuildingFloor.Empty("Reference") with { Rooms=[room],
                Site=new("Test","","Deutschland","Synthetic",true) };
            var plan=RoomWalls.Rebuild(project);
            var complete=project with { Plan=plan };
            Check(BuildingCalculation.Calculate(complete).RoomTargetsW>0);
            void RejectPlan(FloorBuilding invalid,string reason)
            {
                try { BuildingCalculation.Calculate(invalid); }
                catch(InvalidDataException e) when(e.Message.Contains(reason,StringComparison.Ordinal)) { return; }
                throw new Exception("Expected envelope error: "+reason);
            }
            var incomplete=project with { Plan=plan with { Walls=[plan.Walls[0]] } };
            RejectPlan(incomplete,"Center");
            RejectPlan(complete with { Site=null },"Standort");
            RejectPlan(project with { Plan=plan with { Walls=[..plan.Walls,plan.Walls[0] with { Id="duplicate" }] } },"Überlagerte");
            var external=incomplete with { Rooms=[room with { ExternalLoad=new(750,"Documented target") }] };
            var loads=BuildingCalculation.Calculate(external);
            Check(loads.Balance==null);
            var approved=BuildingCalculation.Design(loads,null).Rooms.Single();
            Check(!approved.EstimateAvailable && approved.PublishedLoss==null && approved.DesignLoadW==750);
            var interior=project with { Rooms=[room,Box("Left",-3,0),Box("Right",3,0),Box("Top",0,-3),Box("Bottom",0,3)] };
            var joined=RoomWalls.Rebuild(interior);
            var middle=BuildingCalculation.Calculate(interior with { Plan=joined }).Storeys.Single().Study.Rooms[0];
            Near(middle.Loss.WallW,0,1e-10);
            var shared=joined.Walls.First(w=>w.AdjacentId!=null);
            var outside=joined.Walls.First(w=>w.AdjacentId==null);
            RejectPlan(interior with { Plan=joined with { Walls=joined.Walls.Select(w=>w==shared?
                w with { AdjacentId=null,TypeId=outside.TypeId }:w).ToArray() } },"Zuordnung");
            var split=room with { Contour=null,Outline=[new(0,0,1,3),new(1,0,2,3)] };
            Check(EnvelopeReview.Inspect(complete with { Rooms=[split] }).Length==0);
        });

        Test("CORE-04 Explicit storey CLI reproduces shared service and retains complete project", () =>
        {
            var reference=Read<FloorBuilding>("bungalow.floor");
            var loads=BuildingCalculation.Calculate(reference);
            Check(loads.Storeys.Single().Study.Rooms.Any(r=>r.EnvelopeWarning!=null));
            var layout=BuildingLayout.Default();
            var lower=layout.Levels[0];
            var upper=new BuildingStorey("U","Upper",StoreyKind.Upper,lower.HeightM,2.5)
            {
                CircuitBoundary=PathBelow(20),
                Draft=new(reference.Rooms,reference.Partitions,reference.Plan,reference.Manifold,null)
            };
            var building=reference with { Layout=layout with { Levels=[lower,upper] }, InterstoreyU=.5 };
            var checkedLoads=BuildingCalculation.Calculate(building);
            try { BuildingCalculation.Design(checkedLoads,null); throw new Exception("Ambiguous storey accepted"); }
            catch(InvalidDataException e) when(e.Message.Contains("Geschoss wählen",StringComparison.Ordinal)) { }
            var expected=BuildingCalculation.Design(checkedLoads,"U");
            var directory=Directory.CreateTempSubdirectory("loopforge-storey-").FullName;
            try
            {
                string input=Path.Combine(directory,"project.lpfg"), output=Path.Combine(directory,"export");
                File.WriteAllBytes(input,JsonSerializer.SerializeToUtf8Bytes(building,EntryPoint.Json));
                Check(EntryPoint.Execute(["building",input,output,"--storey","U"])==0);
                Check(File.ReadAllText(Path.Combine(output,"results.json"))==JsonSerializer.Serialize(expected,EntryPoint.Json));
                var saved=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(output,"building.lpfg")));
                Check(saved.Layout?.Levels.Length==2);
            }
            finally { Directory.Delete(directory,true); }
        });

        Test("UFH-09 Coupled modes match analytical logarithms, enthalpy and laminar pressure", () =>
        {
            var curve = new SurfaceCharacteristic("Synthetic analytical fixture", "Test assembly",
                .2, .02, .024, .01, 10, 20, 1, 2, 30);
            var tube = pipe with { LengthM = 30, LocalK = 3 };
            const double area = 2, series = 2e11;
            var input = new SurfaceCircuitInput(curve, area, 310, 290, 280, .5, "Synthetic boundary", tube, water)
                { SeriesResistancePaS2M6 = series };
            double upward = area * 20 / Math.Log(2);
            double downward = area / .5 * 10 / Math.Log(1.5);
            double mass = (upward + downward) / 40000;
            double q = mass / 1000;
            double velocity = q / (Math.PI * .01 * .01);
            double tubeDrop = 128 * .001 * 30 * q / (Math.PI * Math.Pow(.02, 4)) + 3 * 500 * velocity * velocity;
            foreach (var (mode, value) in new (SurfaceCircuitMode, double)[]
            {
                (SurfaceCircuitMode.ReturnTemperature, 300),
                (SurfaceCircuitMode.SupplyVolumeFlow, q),
                (SurfaceCircuitMode.TargetUsefulPower, upward),
                (SurfaceCircuitMode.AvailablePressure, tubeDrop + series * q * q)
            })
            {
                var result = SurfaceCircuit.Solve(input, mode, value);
                Near(result.Water.ReturnK, 300, 2e-6);
                Near(result.Water.UsefulW, upward, 1e-5);
                Near(result.Water.DownwardW, downward, 1e-5);
                Near(result.Water.MassFlowKgS, mass, 1e-9);
                Near(result.Water.EnergyResidualW, 0, 5e-6);
                Near(result.Pipe.DropPa, tubeDrop, 2e-5);
                Near(result.SeriesDropPa, series * q * q, 1e-5);
                Near(result.Pipe.Reynolds, 1000 * velocity * .02 / .001, 1e-4);
            }
            var variable = input with { Properties = new("Synthetic fluid fixture", 0,
                [new(300, 0, new(1010, .001, 3800)), new(305, 0, new(1000, .0009, 4000)),
                 new(310, 0, new(990, .0008, 4400))]) };
            var temperature = SurfaceCircuit.Solve(variable, SurfaceCircuitMode.ReturnTemperature, 300);
            double variableMass = (upward + downward) / 40500;
            Near(temperature.Water.MassFlowKgS, variableMass, 1e-12);
            Near(temperature.SupplyFlowM3S, variableMass / 990, 1e-12);
            Near(temperature.MeanFlowM3S, variableMass / 1000, 1e-12);
            var flow = SurfaceCircuit.Solve(variable, SurfaceCircuitMode.SupplyVolumeFlow, variableMass / 990);
            Near(flow.Water.ReturnK, 300, 1e-7);
            Reject("surface.head-fluid", () => SurfaceCircuit.Solve(variable, SurfaceCircuitMode.AvailablePressure, 100));
            Reject("surface.target", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.TargetUsefulPower, 500));
            Reject("surface.target", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.AvailablePressure, 1e-6));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 290));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 310));
            Reject("surface.range", () => SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 311));
            Reject("surface.boundary", () => SurfaceCircuit.Solve(input with { Pipe = tube with { DiameterM = .03 } },
                SurfaceCircuitMode.ReturnTemperature, 300));
            var nearIsothermal = SurfaceCircuit.Solve(input, SurfaceCircuitMode.ReturnTemperature, 309.99999);
            Near(nearIsothermal.Water.ExcessK, 19.999995, 1e-10);
        });

        Test("UFH-17 Target useful heat determines per-loop return, flow and radiation", () =>
        {
            // UFH-001..006, THM-001/002. 40/30/20 gives 10/ln(2) K excess.
            var box=new PlanBox(0,0,4,3);
            double upward=48*10/Math.Log(2);
            var room=new FloorRoom("R","Room",[box],[new(0,0,2,3),new(2,0,2,3)],[],20,2.5,0,"Tile",.01,33,box.Center)
                {ExternalLoad=new(upward,"Synthetic")};
            var input=PanelStudy(BuildingFloor.Empty("Synthetic") with {Rooms=[room],Fluid=water,FlowC=40,ReturnC=34},false);
            var result=BuildingFloor.Calculate(input);
            var runs=result.Rooms.Single().Runs;
            Check(runs.Length==2);
            foreach(var run in runs)
            {
                double down=6*10/Math.Log(32d/22);
                var report=run.SurfaceCalculation!;
                Check(report.Case.Mode==SurfaceCircuitMode.TargetUsefulPower);
                Near(report.Point.Water.ReturnK,303.15,1e-6);
                Near(run.UsefulW,upward/2,1e-5);
                Near(run.DownW,down,1e-5);
                Near(run.DesignFlowM3S,(upward/2+down)/40000000,1e-11);
                Near(report.Point.Water.EnergyResidualW,0,1e-9);
                Near(run.SurfaceC,Math.Pow(Math.Pow(293.15,4)+upward/12/5.670374419e-8,.25)-273.15,1e-6);
            }
            Check(TwoPipe.Branches(result).All(branch=>Math.Abs(branch.ReturnC!.Value-30)<1e-6));
            var exchange=new FloorExchange("Synthetic convection test",4,0,293.15);
            Near(exchange.MeanSurfaceK(20,293.15,300)!.Value,298.15,1e-9);
            Check(exchange.MeanSurfaceK(20,293.15,298)==null);
            var missing=BuildingFloor.Calculate(input with {Rooms=[room]}).Rooms.Single();
            Check(missing.Runs.Length==0 && missing.RoutingIssue!=null);
            var impossible=input.Rooms[0] with {ExternalLoad=new(2000,"Synthetic")};
            Check(BuildingFloor.Calculate(input with {Rooms=[impossible]}).Rooms.Single().Runs.Length==0);
        });

        Test("UFH-18 Replace only heated slab overlap and transfer downward heat exactly once", () =>
        {
            // 6 of 12 m² heated over a room 4 K colder, U=0.5. Replace 12 W on each side.
            var box=new PlanBox(0,0,4,3);
            var lower=new FloorRoom("L","Lower",[box],[],[],18,2.5,1,"Tile",.01,29,box.Center){Heating=new(0,null)};
            var upper=PanelRoom(lower with {Id="U",Name="Upper",Heating=null,SetpointC=22,
                HeatingAreas=[new(0,0,2,3)]});
            var layout=BuildingLayout.Default();
            var top=new BuildingStorey("T","Top",StoreyKind.Upper,2.5,2.5) {
                CircuitBoundary=PathBelow(18,2),Draft=new([upper],[],null,box.Center,null)};
            var project=BuildingFloor.Empty("Synthetic") with {Rooms=[lower],InterstoreyU=.5,
                Layout=layout with {Levels=[..layout.Levels,top]}};
            var loads=BuildingHeatLoad.Calculate(project);
            var upstairs=BuildingFloor.DesignStorey(loads,"T").Rooms.Single();
            var downstairs=BuildingFloor.DesignStorey(loads,BuildingLayout.GroundId).Rooms.Single();
            Near(upstairs.Loss.AdjacentW,24,1e-9);
            Near(upstairs.FloorLossCreditW,12,1e-9);
            Near(upstairs.RoomDemandW,upstairs.DesignLoadW-12,1e-9);
            var incoming=downstairs.FromAbove.Single();
            Near(incoming.AreaM2,6,1e-9);
            Near(incoming.DownwardW,15/Math.Log(17d/12),1e-8);
            Near(downstairs.RoomDemandW,downstairs.DesignLoadW+12-incoming.DownwardW,1e-8);
            Near(upstairs.RoomDemandW+downstairs.RoomDemandW+incoming.DownwardW,
                upstairs.DesignLoadW+downstairs.DesignLoadW,1e-8);
        });

        Test("UFH-10 Building persists characteristic and rejects a mismatched cover without fallback", () =>
        {
            var baseline = Read<FloorBuilding>("bungalow.floor");
            var room = baseline.Rooms.First(r => r.Name.Contains("Bad", StringComparison.Ordinal));
            var curve = new SurfaceCharacteristic("Synthetic regression", "Test assembly", .15, .012, .016,
                room.FinishM2KW, 10, 40, 1, 1, 40);
            var layout = BuildingLayout.Default();
            layout = layout with { Levels = [layout.Levels[0] with { CircuitBoundary = PathBelow() }] };
            var building = baseline with { Layout = layout, Rooms = baseline.Rooms.Select(r =>
                r.Id == room.Id ? PanelRoom(r) with { SurfaceCharacteristics = [curve] } : r).ToArray() };
            var before = EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(building, EntryPoint.Json));
            var design = BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(before), BuildingLayout.GroundId);
            var runs = design.Rooms.Single(r => r.Input.Id == room.Id).Runs;
            Check(runs.Length > 0);
            foreach (var run in runs)
            {
                var report = run.SurfaceCalculation!;
                Check(report.Case.Input.Characteristic == curve && report.Case.Input.Pipe.Id == run.Id);
                double supply = building.FlowC - room.SetpointC, outlet = building.ReturnC - room.SetpointC;
                Near(run.UsefulW, run.Panel.Area * 4 * (supply - outlet) / Math.Log(supply / outlet), 1e-7);
                var actual = design.Hydraulics!.Links.Single(l => l.Id == run.Id + "-load");
                Near(actual.TargetM3S!.Value, run.DesignFlowM3S, 1e-12);
            }
            var mismatch = before with { Rooms = before.Rooms.Select(r => r.Id == room.Id ? r with
                { FinishM2KW = curve.CoverM2KW + .01 } : r).ToArray() };
            var rejected = BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(mismatch), BuildingLayout.GroundId)
                .Rooms.Single(r => r.Input.Id == room.Id);
            Check(rejected.Runs.Length == 0 && rejected.UnroutedM2 > 0 && rejected.RoutingIssue != null);
        });

        Test("CLM-03 Exact offline climate retains derived dataset provenance", () =>
        {
            var dresden=LocalClimate.Find("01067")!;
            Check(dresden.Assumed && dresden.PostalCode=="01067" && dresden.Bwp==null);
            Near(dresden.Local!.DesignOutsideC,-12.4,1e-12);
            Near(dresden.Local.AnnualMeanC,10.4,1e-12);
            Near(dresden.Local.ReferenceAltitudeM,110,1e-12);
            Near(LocalClimate.Find("10115")!.Local!.DesignOutsideC,-11.2,1e-12);
            Check(LocalClimate.Find("00000")==null && LocalClimate.Find("1067")==null);
            var project=BuildingFloor.Empty("Climate reference") with { Site=dresden, OutsideC=-12.4 };
            var read=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json));
            Check(read.Site==project.Site && BuildingFloor.Calculate(read,false).Input.Site==dresden);
        });

        Test("LOAD-04 Shared floors conserve transfer and separate roof, soil and exposed underside", () =>
        {
            FloorRoom Room(string id,double x,double t) =>
                new(id,id,[new(x,0,4,4)],[],[],t,2.5,0,"Tile",.01,29,new(x,1));
            var ground=Room("Lower",0,20);
            var upper=Room("Upper",2,22);
            var baseline=BuildingLayout.Default();
            var layout=baseline with {Levels=[..baseline.Levels,new("U","Upper",StoreyKind.Upper,2.5,2.5)
                {Draft=new([upper],[],null,new(0,0),null)}]};
            var project=BuildingFloor.Empty("Overlap") with {Rooms=[ground],Layout=layout,InterstoreyU=.5,ExposedFloorU=.4};
            var study=BuildingHeatLoad.Calculate(project);
            var lower=study.Storeys[0].Study.Rooms.Single().Loss;
            var top=study.Storeys[1].Study.Rooms.Single().Loss;
            Near(lower.AdjacentW,-8,1e-10);
            Near(top.AdjacentW,8,1e-10);
            Near(lower.RoofW,8*30/project.Roof.Resistance,1e-8);
            Near(lower.GroundW,16*12/project.Ground.Resistance,1e-8);
            Near(top.RoofW,16*32/project.Roof.Resistance,1e-8);
            Near(top.ExposedFloorW,102.4,1e-8);
            var attic=BuildingHeatLoad.Calculate(project with {
                Rooms=[ground with {Above=new(10,"Synthetic"),Below=new(5,"Synthetic")}]});
            var buffered=attic.Storeys[0].Study.Rooms.Single().Loss;
            Near(buffered.RoofW,0,1e-9);
            Near(buffered.GroundW,0,1e-9);
            Near(buffered.AdjacentW,-8,1e-9);
            Near(buffered.UnheatedW,80/project.Roof.Resistance+240/project.Ground.Resistance,1e-8);
            Near(top.GroundW,0,1e-10);
            foreach(var incomplete in new[]{project with {InterstoreyU=null}, project with {ExposedFloorU=null}})
            {
                try {BuildingHeatLoad.Calculate(incomplete);throw new Exception("Missing thermal value accepted.");}
                catch(InvalidDataException e) {Check(e.Message.Contains("U-Wert",StringComparison.Ordinal));}
            }
            var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.WriteHeatLoad(study,directory);
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(directory,"building.lpfg")));
                Near(BuildingHeatLoad.Calculate(reopened).RoomTargetsW,study.RoomTargetsW,1e-10);
                Check(File.ReadAllText(Path.Combine(directory,"report.html")).Contains("Freier Boden"));
            }
            finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }
        });

        Test("LOAD-05 Part-buried wall uses separate air and soil temperatures and rejects buried glazing", () =>
        {
            var box=new PlanBox(0,0,6,2);
            var room=new FloorRoom("B","Basement",[box],[],[],20,2,0,"Tile",.01,29,new(0,1))
                {Contour=RoomContour.Rectangle(box)};
            var project=BuildingFloor.Empty("Slope");
            var floor=project with {Rooms=[room]};
            var plan=RoomWalls.Rebuild(floor);
            string wallId=plan.Walls.Single(w=>w.Start.Y==0 && w.End.Y==0).Id;
            plan=plan with {Walls=plan.Walls.Select(w=>w with {Terrain=w.Id==wallId?new(-3,1):new(-3,-3)}).ToArray()};
            var groundRoom=room with {Id="G",Name="Ground",HeightM=2.5};
            var layout=BuildingLayout.Default();
            layout=layout with {Levels=[..layout.Levels,new("B","Basement",StoreyKind.Basement,-2,2)
                {Draft=new([room],[],plan,new(0,0),null)}]};
            project=project with {Rooms=[groundRoom],Layout=layout};
            var loss=BuildingHeatLoad.Calculate(project).Storeys[0].Study.Rooms.Single().Loss;
            Near(loss.SoilWallW,6*12/project.Wall.Resistance,1e-8);
            Near(loss.WallW,26*30/project.Wall.Resistance,1e-8);
            var obstructed=plan with {Openings=[new("W1",wallId,OpeningKind.Window,4,1,.6,1.1){SillM=1}]};
            var levels=layout.Levels.Select(l=>l.Draft==null?l:l with {Draft=l.Draft with {Plan=obstructed}}).ToArray();
            try
            {
                BuildingHeatLoad.Calculate(project with {Layout=layout with {Levels=levels}});
                throw new Exception("A window below grade was accepted.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("schneidet das Gelände"));}
        });

        Test("UFH-08 Storey circuit design uses its heat load and documented downward boundary", () =>
        {
            var outline=new PlanBox(0,0,4,4);
            var room=new FloorRoom("R","Room",[outline],[outline],[],20,2.5,0,"Tile",.01,29,new(0,2));
            var seed=BuildingLayout.Default();
            var top=new BuildingStorey("U","Upper",StoreyKind.Upper,2.5,2.5){Draft=new([room],[],null,new(0,2),null)};
            // UFH-009: the lower room has only ground loss before ventilation.
            // Full planned coverage leaves zero useful target, so no loop can be credited.
            var project=BuildingFloor.Empty("Separate manifolds") with {Rooms=[PanelRoom(room)],Layout=seed with {
                Levels=[seed.Levels[0] with {CircuitBoundary=PathBelow()},top]}};
            seed=project.Layout! with {Levels=[project.Layout!.Levels[0]]};
            top=top with {Draft=top.Draft! with {Rooms=[PanelRoom(room)]}};
            var idle=BuildingFloor.DesignStorey(BuildingHeatLoad.Calculate(project),BuildingLayout.GroundId);
            Check(idle.Network==null && idle.Rooms.Single().Runs.Length==0);
            Near(idle.Rooms.Single().FloorLossCreditW,0,1e-8);
            // Give the lower storey a separate synthetic 40 m³ × 0.5/h × 30 K air load.
            project=project with {Rooms=[PanelRoom(room with {AirChangesPerHour=.5})]};
            var loads=BuildingHeatLoad.Calculate(project);
            var lowest=BuildingFloor.DesignStorey(loads,BuildingLayout.GroundId);
            Check(lowest.Network==null && lowest.Rooms.Single().Runs.Length>0 && lowest.StoreyId==BuildingLayout.GroundId);
            Near(lowest.Rooms.Single().RoomDemandW,204,1e-8);
            try
            {
                BuildingFloor.DesignStorey(loads,"U");
                throw new Exception("Upper circuit reused the ground boundary.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("Einbaubedingungen",StringComparison.Ordinal));}
            var boundary=PathBelow(20,2);
            project=project with {Layout=seed with {Levels=[..seed.Levels,top with {CircuitBoundary=boundary}]}};
            loads=BuildingHeatLoad.Calculate(project);
            var upper=BuildingFloor.DesignStorey(loads,"U");
            var calculated=upper.Rooms.Single();
            Check(upper.StoreyId=="U" && upper.DownwardBoundary==boundary && upper.Network==null && upper.DistributionIssue!=null);
            Near(calculated.DesignLoadW,16*30/project.Roof.Resistance,1e-8);
            Near(calculated.Runs.Sum(run=>run.DownW),16*5/Math.Log(1.5)/2,1e-8);
            Near(calculated.Runs.Sum(run=>run.DesignFlowM3S),
                calculated.Runs.Sum(run=>run.UsefulW+run.DownW)/(project.Fluid.DensityKgM3*project.Fluid.HeatCapacityJKgK*5),1e-12);
            var export=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.Write(upper,export,project);
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(export,"building.lpfg")));
                Check(reopened.Layout!.Levels.Length==2 && File.ReadAllText(Path.Combine(export,"report.html")).Contains("Auslegungsumfang"));
            }
            finally { if(Directory.Exists(export))Directory.Delete(export,true); }
        });

        Test("UFH-06 Disjoint polygon zones retain area, pitch and candidate constraints", () =>
        {
            var outline=new PlanBox(0,0,6,5);
            var room=new FloorRoom("R","Room",[outline],[outline],[],20,2.5,.5,"Tile",.01,29,new(0,2));
            FloorZone Zone(string id,FloorZoneKind kind,Point[] loop,string? roomId,double? pitch=null) =>
                new(id,kind,RoomContour.Bounds(loop),roomId,pitch){Contour=loop};
            var standard=Zone("A",FloorZoneKind.Heating,[new(0,0),new(4,0),new(4,1),new(1,1),new(1,3),new(0,3)],"R");
            var edge=Zone("B",FloorZoneKind.Perimeter,RoomContour.Rectangle(new(4,0,2,1)),"R",.12);
            var route=Zone("C",FloorZoneKind.Corridor,RoomContour.Rectangle(new(0,3,6,1)),null);
            var noPipe=Zone("D",FloorZoneKind.Exclusion,RoomContour.Rectangle(new(0,4,2,1)),"R");
            var draft=BuildingFloor.Empty("Zones") with {Rooms=[room]};
            var plan=BuildingGeometry.FromLegacy(draft) with {Zones=[standard,edge,route,noPipe]};
            var project=draft with {Plan=plan};
            var pieces=BuildingGeometry.HeatingPieces(project,room);
            Near(pieces.Sum(p=>p.Area.Area),8,1e-10);
            Near(pieces.Where(p=>p.MaxPitchM==.12).Sum(p=>p.Area.Area),2,1e-10);
            BuildingFloor.Preview(EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json)));
            try
            {
                var overlap=Zone("Bad",FloorZoneKind.Exclusion,RoomContour.Rectangle(new(0,0,2,2)),"R");
                BuildingFloor.Preview(project with {Plan=plan with {Zones=[..plan.Zones,overlap]}});
                throw new Exception("Overlapping zones were accepted.");
            }
            catch(InvalidDataException e) {Check(e.Message.Contains("überlappen"));}
            var variants=BuildingCircuitVariants.Compare(PanelStudy(draft));
            Check(variants.Length==3 && variants.Select(v=>v.Objective).Distinct().Count()==3);
            Check(variants.All(v=>v.TotalPipeM>0 && v.PeakPipeDropPa<=draft.MaxDropKPa*1000));
            Check(variants.SelectMany(v=>v.Study.Rooms.SelectMany(r=>r.Runs)).All(run=>run.LengthM<=draft.MaxLengthM));
        });

        Test("GEO-05 Concave rooms yield exact area, shared wall segments and stable openings", () =>
        {
            FloorRoom Room(string id,Point[] points)
            {
                var outline=RoomContour.Create(points);
                var panels=RoomContour.Panels(outline);
                return new(id,id,panels,panels,[],20,2.5,.5,"Tile",.01,29,outline[0]) {Contour=outline};
            }
            var a=Room("A",[new(0,0),new(6,0),new(6,2),new(3,2),new(3,4),new(0,4)]);
            var b=Room("B",[new(6,0),new(8,0),new(8,1),new(6,1)]);
            Near(a.FloorAreaM2,18,1e-10);
            Near(a.Outline.Sum(p=>p.Area),18,1e-10);
            Check(!RoomContour.Overlaps(a,b));
            Check(RoomContour.Overlaps(a,Room("C",[new(5,1),new(7,1),new(7,3),new(5,3)])));
            Check(!RoomContour.ContainsSegment(a,new(5,1.9),new(2.9,3.8)));
            try
            {
                RoomContour.Create([new(0,0),new(3,2),new(0,3),new(4,0)]);
                throw new Exception("Self-intersection accepted.");
            }
            catch(InvalidDataException) { }
            var draft=BuildingFloor.Empty("Contours") with {Rooms=[a]};
            var generated=RoomWalls.Rebuild(draft);
            var prior=generated.Walls.Single(w=>w.Start==new Point(6,0)&&w.End==new Point(6,2));
            draft=draft with {Rooms=[a,b],Plan=generated with {Openings=[new("window",prior.Id,OpeningKind.Window,1.25,.5,1,1.1){SillM=.9}]}};
            var split=RoomWalls.Rebuild(draft);
            var shared=split.Walls.Single(w=>w.AdjacentId=="B");
            Near(BuildingGeometry.Distance(shared.Start,shared.End),1,1e-10);
            var window=split.Openings.Single();
            Check(window.Id=="window" && window.WallId!=shared.Id);
            Near(window.OffsetM,.25,1e-10);
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(draft with {Plan=split},EntryPoint.Json));
            Check(RoomWalls.Rebuild(replay).Walls.Select(w=>w.Id).SequenceEqual(split.Walls.Select(w=>w.Id)));
            Check(BuildingFloor.Calculate(replay,false).Rooms.Length==2);
            var withPassage=replay with {Plan=split with {Openings=[..split.Openings,
                new("passage",shared.Id,OpeningKind.Passage,0,1,2.1,1)]}};
            Check(BuildingFloor.NeedsEnvelope(withPassage));
            Check(BuildingFloor.Preview(withPassage).Hydraulics==null);
            try
            {
                var crossed=draft.Plan! with {Openings=[new("cut",prior.Id,OpeningKind.Window,.75,.5,1,1)]};
                RoomWalls.Rebuild(draft with {Plan=crossed});
                throw new Exception("A room edit split a physical opening.");
            }
            catch(InvalidDataException) { }
            var single=Room("Square",[new(0,0),new(4,0),new(4,4),new(0,4)]);
            var square=BuildingFloor.Empty("Wall footprint") with {Rooms=[single]};
            square=square with {Plan=RoomWalls.Rebuild(square)};
            Near(BuildingGeometry.HeatingPieces(square,single).Sum(piece=>piece.Area.Area),3.68*3.68,1e-8);
            var diagonal=Room("D",[new(0,0),new(4,0),new(3,3),new(0,3)]);
            Check(diagonal.Outline.Length==0);
            var diagonalBuilding=BuildingFloor.Empty("Diagonal") with {Rooms=[diagonal]};
            diagonalBuilding=diagonalBuilding with {Plan=RoomWalls.Rebuild(diagonalBuilding)};
            Near(BuildingFloor.Calculate(diagonalBuilding,false).Rooms.Single().AreaM2,10.5,1e-10);
            try
            {
                BuildingFloor.Calculate(diagonalBuilding,true);
                throw new Exception("Rectangular router accepted a diagonal contour.");
            }
            catch(InvalidDataException) { }
        });

        Test("GEO-06 Storeys and inherited room heights cascade from the ground datum", () =>
        {
            var seed=BuildingLayout.Default();
            var outline=new PlanBox(0,0,4,4);
            var inherited=new FloorRoom("R1","Inherited",[outline],[outline],[],20,2.5,.5,"Tile",.01,29,outline.Center)
                {InheritStoreyHeight=true};
            var own=inherited with {Id="R2",HeightM=2.2,InheritStoreyHeight=false};
            var layout=seed with {Levels=[new("UG","Basement",StoreyKind.Basement,-2.5,2.8),
                seed.Levels[0] with {HeightM=4},
                new("OG","Upper",StoreyKind.Upper,2.5,3){Draft=new([own],[],null,new(0,0),null)},
                new("DG","Attic",StoreyKind.Attic,5,2.5)]};
            layout=layout.WithChainedElevations();
            layout.Validate();
            Near(layout.Levels.Single(l=>l.Id=="UG").BaseM,-2.8,1e-10);
            Near(layout.Levels.Single(l=>l.Id=="OG").BaseM,4,1e-10);
            Near(layout.Levels.Single(l=>l.Id=="DG").BaseM,7,1e-10);
            var project=layout.ApplyRoomHeights(BuildingFloor.Empty("Height cascade") with {Rooms=[inherited]});
            Near(project.Rooms.Single().HeightM,4,1e-10);
            Near(project.Layout!.Project(project,"OG").Rooms.Single().HeightM,2.2,1e-10);
        });

        Test("GEO-03 Independently split a basement elevation profile and preserve storey drafts", () =>
        {
            var exposure=EnvelopeGeometry.SplitWall(6,-2,2,new(-3,1));
            // An unburied 1.5 m strip, a 3 m ramp averaging 1 m and a 1.5 m fully buried strip.
            Near(exposure.SoilAreaM2,6,1e-9);
            Near(exposure.AirAreaM2,6,1e-9);
            Near(EnvelopeGeometry.SplitWall(4,-3,3,new(0,0)).SoilAreaM2,12,1e-9);
            Near(EnvelopeGeometry.SplitWall(4,-3,3,new(-5,-4)).AirAreaM2,12,1e-9);
            var bungalow=Read<FloorBuilding>("bungalow.floor");
            var seed=BuildingLayout.Default();
            var layout=seed with {Levels=[..seed.Levels,new("UG","Basement",StoreyKind.Basement,-2.5,2.5)],
                Roof=new(RoofKind.Gable,35,.6,1)};
            layout.Validate();
            var model=bungalow with {Layout=layout};
            var level=layout.Project(model,"UG");
            Check(level.Rooms.Length==0);
            var room=bungalow.Rooms[0];
            var edit=level with {Rooms=[room]};
            var project=layout.Merge(model,edit,"UG");
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(project,EntryPoint.Json));
            Check(replay.Rooms.Length==7 && replay.Layout!.Project(replay,"UG").Rooms.Single().Id==room.Id);
            Check(BuildingFloor.Preview(replay).Hydraulics==null);
            try { BuildingFloor.Calculate(replay,false); throw new Exception("Incomplete envelope reported a heat load."); }
            catch(InvalidDataException) { }
        });

        Test("CAD-01 Read a native millimetre DWG and round-trip a calibrated plan reference", () =>
        {
            string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".dwg");
            try
            {
                var document=new ACadSharp.CadDocument(ACadSharp.ACadVersion.AC1032);
                document.Header.InsUnits=ACadSharp.Types.Units.UnitsType.Millimeters;
                document.Entities.Add(new ACadSharp.Entities.Line {
                    StartPoint=new(1000,2000,0), EndPoint=new(5000,3500,0)
                });
                ACadSharp.IO.DwgWriter.Write(path,document);
                var line=Drawing.Open(path).Lines.Single().Points;
                Near(line[0].X,1,1e-9);
                Near(line[1].Y,3.5,1e-9);
                var underlay=new PlanUnderlay("fixture.dwg",null,new string('0',64),new(0,0),4,1.5,1,true)
                    {Curves=[[new(0,1.5),new(4,0)]]};
                var input=BuildingFloor.Empty("Reference") with {Underlay=underlay};
                var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
                Check(replay.Underlay!.Bounds==underlay.Bounds && replay.Underlay.Curves!.Single()[1].X==4);
                BuildingFloor.Calculate(replay,false);
            }
            finally { File.Delete(path); }
        });

        Test("CLM-01 BWP request, provenance, design temperature and offline replay", () =>
        {
            using var client = new HttpClient(new ClimateHandler(request =>
            {
                Check(request.Method == HttpMethod.Post);
                Check(request.RequestUri!.AbsoluteUri == "https://api.waermepumpe.de/api/1.0/climate/zip");
                Check(request.Headers.Authorization?.Scheme == "Bearer" &&
                    request.Headers.Authorization.Parameter == "test-only");
                using var posted = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                Check(posted.RootElement.GetProperty("zipCode").GetString() == "01234");
                return new(System.Net.HttpStatusCode.OK) {
                    Content = new StringContent("""
                        {"zip":"01234","title":"Synthetic place","designOutsideTemperature":-12.4,"averageAnnualTemperature":8.4,"altitude":210}
                        """)
                };
            }));
            var location = new GermanClimate(client).LookupAsync("01234", "test-only", default).GetAwaiter().GetResult();
            var observed = location.Bwp!;
            Check(location.PostalCode == "01234" && !location.Assumed && observed.RetrievedAt != default);
            Near(observed.DesignOutsideC, -12.4, 1e-12);
            Near(observed.AnnualMeanC!.Value, 8.4, 1e-12);
            Near(observed.ReferenceAltitudeM!.Value, 210, 1e-12);
            var project = Read<FloorBuilding>("bungalow.floor") with { Site=location, OutsideC=observed.DesignOutsideC };
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(project, EntryPoint.Json);
            Check(!Encoding.UTF8.GetString(data).Contains("test-only", StringComparison.Ordinal));
            var reopened = EntryPoint.Parse<FloorBuilding>(data);
            Check(reopened.Site == location);
            var room = BuildingFloor.Calculate(reopened,false).Rooms.First();
            Near(room.Loss.RoofW,room.AreaM2*(room.Input.SetpointC+12.4)/project.Roof.Resistance,1e-8);
            try
            {
                BuildingFloor.Calculate(reopened with { OutsideC=-10 },false);
                throw new Exception("Stale BWP climate evidence accepted.");
            }
            catch(InvalidDataException) { }
        });

        Test("CLM-01 No fallback temperature for wrong PLZ, malformed data or service failure", () =>
        {
            void RejectLookup(ClimateLookupError expected, Func<HttpRequestMessage,HttpResponseMessage> respond)
            {
                using var client = new HttpClient(new ClimateHandler(respond));
                try { new GermanClimate(client).LookupAsync("01234", "test-only", default).GetAwaiter().GetResult(); }
                catch(ClimateLookupException failure) when(failure.Error == expected) { return; }
                throw new Exception($"Expected climate error {expected}");
            }
            foreach(string body in new[]{
                "{",
                """{"zip":"12345","title":"Synthetic place","designOutsideTemperature":-10}""",
                """{"zip":"01234","title":"Synthetic place","averageAnnualTemperature":8}""",
                """{"zip":"01234","title":"Synthetic place","designOutsideTemperature":1e999}"""
            })
                RejectLookup(ClimateLookupError.InvalidResponse,
                    _=>new(System.Net.HttpStatusCode.OK) { Content=new StringContent(body) });
            RejectLookup(ClimateLookupError.Rejected,_=>new(System.Net.HttpStatusCode.BadRequest));
            RejectLookup(ClimateLookupError.Access,_=>new(System.Net.HttpStatusCode.Forbidden));
            RejectLookup(ClimateLookupError.Unavailable,_=>throw new HttpRequestException("Test offline"));
            Check(!GermanClimate.IsPostalCode("1234") && !GermanClimate.IsPostalCode("٠١٢٣٤"));
        });

        Test("REP-04 Mixed room capacity and deficit share one allocation", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(1000,"Reference"),
                Heating=new(.6,new("Test","Synthetic",400,20,1,1,40))
            };
            var input=BuildingFloor.Empty("Mixed") with { Rooms=[room],FlowC=45,ReturnC=35 };
            var run=new FloorRun("R-01","R",area,new("horizontal",.15,80,0,0,[]),[],[],80,0,0,600,0,25);
            var row=new RoomFloor(room,new(0,0,0,0,0,0),[run],0);
            var selected=row with { HeatingResult=RoomHeatingDesign.Evaluate(input,row) };
            Near(selected.FloorCreditedW,600,1e-8);
            Near(selected.RadiatorContributionW,400,1e-8);
            Near(selected.CombinedReserveW,0,1e-8);
            Near(selected.CoverageFraction!.Value,1,1e-8);
            var partial=row with { Runs=[run with { UsefulW=450 }] };
            partial=partial with { HeatingResult=RoomHeatingDesign.Evaluate(input,partial) };
            Near(partial.DeficitW,150,1e-8);
            Near(partial.CoverageFraction!.Value,.85,1e-8);
            Check((partial with {UnroutedM2=1}).DeficitW==partial.DeficitW);
        });

        Test("UFH-009 Loss through the heated floor is not demanded as room output", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center);
            var loss=new RoomLoss(500,0,0,100,0,0);
            var row=new RoomFloor(room,loss,[],0) {HeatedFloorFraction=.5};
            Near(row.RoomDemandW,550,1e-8);
            Near((row with {Input=room with {Heating=new(0,null)}}).RoomDemandW,600,1e-8);
            Near((row with {Input=room with {ExternalLoad=new(600,"Reference")}}).RoomDemandW,600,1e-8);
            var design=BuildingFloor.Calculate(BuildingFloor.Empty("Credit") with {Rooms=[room]},false).Rooms.Single();
            Check(design.Loss.GroundW>0);
            Near(design.RoomDemandW,design.DesignLoadW-design.Loss.GroundW,1e-8);
        });

        Test("UFH-009 Unrouted floor area retains its transmission loss", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,20,area.Center);
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room]};
            var failed=BuildingFloor.Calculate(PanelStudy(input)).Rooms.Single();
            Near(failed.UnroutedM2,12,1e-8);
            Near(failed.FloorLossCreditW,0,1e-8);
            Near(failed.RoomDemandW,failed.DesignLoadW,1e-8);
        });

        Test("UFH-009 THM-002 Zero demand disables emitters without discarding installed capacity", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(0,"Synthetic"),
                Heating=new(.5,new("Demo","Synthetic",500,50,1,5,60,1e12)){Layout=new(1,false,1,.6,.1)}
            };
            var design=BuildingFloor.Calculate(BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35});
            var row=design.Rooms.Single();
            Check(row.CoverageFraction==null && row.Runs.Length==0 && design.Network==null);
            var duty=row.HeatingResult!.Duties.Single();
            Near(duty.CapacityW!.Value,200,1e-8);
            Check(duty.LoadW==0 && duty.FlowM3S==0 && duty.DropPa==0 && duty.ReturnC==null);
        });

        Test("THM-002 Oversized radiator flow follows the room demand", () =>
        {
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center)
            {
                ExternalLoad=new(200,"Reference"),
                Heating=new(0,new("Demo","Synthetic",500,50,1,5,60,1e12)){Layout=new(1,false,1,.6,.1)}
            };
            var input=BuildingFloor.Empty("Throttle") with { Rooms=[room],FlowC=45,ReturnC=35 };
            var row=new RoomFloor(room,new(0,0,0,0,0,0),[],0);
            var duty=RoomHeatingDesign.Evaluate(input,row).Duties.Single();
            // 200 W needs 20 K arithmetic excess: (45 + 35) / 2 - 20, so return stays 35.
            Near(duty.ReturnC!.Value,35,1e-8);
            room=room with {ExternalLoad=new(150,"Reference")};
            duty=RoomHeatingDesign.Evaluate(input,row with {Input=room}).Duties.Single();
            // 150 W needs 15 K excess, return 2*(20+15)-45 = 25.
            Near(duty.ReturnC!.Value,25,1e-8);
            Near(duty.LoadW!.Value,150,1e-8);
            Near(duty.FlowM3S!.Value,150/(input.Fluid.DensityKgM3*input.Fluid.HeatCapacityJKgK*20),1e-12);
            var project=input with {Rooms=[room],Fluid=water,
                Distribution=new("Synthetic",2000,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09)],[])};
            var network=TwoPipe.Compile(BuildingFloor.Calculate(project),
                new Dictionary<string,LeadPair>{{"R-HK01",new(1,1)}});
            var demand=network.Links.OfType<Emitter>().Single().Design!;
            Near(demand.LoadW,150,1e-8);
            Near(demand.DeltaK,20,1e-8);
            Near(Hydraulics.DesignFlow(water,demand),1.875e-6,1e-12);
        });

        Test("BIM-10 LOAD-001 BIM import retains evidence and proposes one unambiguous glazed wall", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center);
            var part=new ModelPart("wall","a","Wall","t","b","Synthetic");
            var wall=new ModelEdge("R",new(0,0),new(4,0),part,true,.2);
            var inventory=new ModelEnvelope("L",[wall],[],[new ModelPart("window","c","Window","w","d","Window"){ParentWallId="wall"}])
            {
                Constructions=[new("wall","t","Synthetic",.25,[new("m","Layer","r",.2,.05)],null),
                    new("window","w","Window",1.3,[],new(OpeningKind.Window,new(2,0),2,1,1))]
            };
            var input=ModelEnvelopeAnalysis.Attach(BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="model"},inventory);
            var proposed=BuildingImport.Propose(input).Candidate;
            Check(input.Plan!.Openings.Length==0 && proposed.Plan!.Openings.Single().OffsetM==1);
            Near(ModelEnvelopeAnalysis.Analyze(proposed)["R"].ExteriorConductanceWK,10*.25+2*1.3,1e-8);
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(proposed,EntryPoint.Json));
            BuildingReview.MatchSnapshot(input,saved);
            var prior=saved with {ReviewedModelAssumptions=true,EnvelopeSource=inventory with {Constructions=null}};
            var upgraded=BuildingReview.UpgradeEvidence(input,prior);
            Check(!upgraded.ReviewedModelAssumptions && upgraded.EnvelopeSource!.Constructions!.Length==2);
            BuildingReview.MatchSnapshot(input,upgraded);
            try {BuildingReview.MatchSnapshot(input,saved with {EnvelopeSource=inventory with {Constructions=[]}});}
            catch(InvalidDataException){return;}
            throw new Exception("Stale layer evidence accepted.");
        });

        Test("HYD-09 RAD-05 symmetric two-pipe header has analytical flow, pressure and energy", () =>
        {
            // Synthetic constant fluid, 2 x 200 W, 10 K. All pipes laminar, 1 m per leg.
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(2,true,1,.6,.1)},
                ExternalLoad=new(400,"Synthetic")
            };
            const double flow=5e-6;
            double laminar=128*.001/(Math.PI*Math.Pow(.02,4));
            double head=1e12*1e-10 + 2*laminar*(2*flow+flow) + 1e12*flow*flow + 1000;
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water,
                Distribution=new("Synthetic",head,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09),new("B",.18)],[])};
            var copy=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var design=BuildingFloor.Calculate(copy);
            Near(design.Rooms.Single().HeatingResult!.RadiatorDropPa!.Value,25,1e-8);
            var pairs=TwoPipe.Branches(design).ToDictionary(b=>b.Id,b=>new LeadPair(1,1));
            try{TwoPipe.Compile(design,pairs);throw new Exception("Missing header accepted");}
            catch(InvalidDataException){}
            pairs.Add("HK",new(1,1));
            var network=TwoPipe.Compile(design,pairs);
            var solved=TwoPipe.Solve(network);
            Check(solved.Exhaustive && solved.Balance.Status==Status.FEASIBLE && solved.Heat.Status==Status.FEASIBLE);
            foreach(var valve in solved.Network.Links.OfType<Valve>())Check(valve.Selected=="B");
            Near(solved.Balance.Result.Links.Single(l=>l.Id=="HK-in").FlowM3S,2*flow,1e-12);
            Near(solved.Heat.Links.Single(l=>l.Id=="plant").HeatAddedW,400,1e-6);
            Check(solved.Balance.Result.MaxMassResidualKgS<=NetworkSolver.MassToleranceKgS);
            var large=network with {Links=network.Links.Select(l=>l is Valve v?v with {
                Settings=[..v.Settings,..Enumerable.Range(1,64).Select(i=>new Setting("C"+i,.01+i*.001))]}:l).ToArray()};
            var local=TwoPipe.Solve(large);
            Check(!local.Exhaustive && local.Balance.Status==Status.FEASIBLE);
            Check(local.Balance.Baseline!.Links.Where(x=>x.Setting!=null).All(x=>x.Setting=="A"));
            Check(local.Balance.Baseline.MaxRelativeError>local.Balance.Result.MaxRelativeError);
            var insufficient=network with {Links=network.Links.Select(l=>l is Source s?s with {CapacityW=300}:l).ToArray()};
            Check(TwoPipe.Solve(insufficient).Heat.Status==Status.INFEASIBLE);
        });

        Test("HYD-10 Saved per-storey leads, thermal checks and prescribed branch targets", () =>
        {
            // Synthetic 200 W at 10 K, rho=1000 kg/m³, cp=4000 J/(kg K). Q=5e-6 m³/s.
            // Two 1 m laminar legs, 25 Pa each for source and load, Kv=.18 costs 1000 Pa.
            const double flow=5e-6;
            double head=1050+2*128*.001*flow/(Math.PI*Math.Pow(.02,4));
            var area=new PlanBox(0,0,3,2);
            var room=new FloorRoom("R","Room",[area],[],[],20,3,0,"Tile",.01,29,area.Center)
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,1e12)){Layout=new(1,false,1,.6,.1)},
                ExternalLoad=new(200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water};
            var missing=BuildingFloor.Calculate(input);
            Check(missing.Network==null && missing.CalculationState=="HydraulicsPending");
            input=input with {Distribution=new("Synthetic",head,0,1e12,500,.001,.02,0,0,0,0,[new("A",.09),new("B",.18)],[]),
                DistributionLeads=[new("U","R-HK01",8,8)]};
            Check(BuildingFloor.Calculate(input).DistributionIssue!.Contains("R-HK01"));
            input=input with {DistributionLeads=[..input.DistributionLeads,new("EG","R-HK01",1,1)]};
            var replay=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var design=BuildingFloor.Calculate(replay);
            var study=design.DistributionStudy!;
            Near(study.Balance.Result.Links.Single(x=>x.Id=="pump").FlowM3S,flow,1e-12);
            Near(study.Heat.Links.Single(x=>x.Id=="R-HK01-load").OutletK,308.15,1e-6);
            Check(study.Balance.Status==Status.FEASIBLE && study.Balance.Result.Links.Single(x=>x.Setting!=null).Setting=="B");
            Check(replay.Distribution!.RadiatorSettings.First().Name=="A" && study.Balance.Baseline!.MaxRelativeError>.4);
            var rejected=BuildingFloor.Calculate(input with {DistributionLeads=[..input.DistributionLeads,input.DistributionLeads.Last()]});
            Check(rejected.Network==null && rejected.DistributionIssue!.Contains("Doppelte"));
            var cold=BuildingFloor.Calculate(input with {Distribution=input.Distribution! with {ShutoffPa=50}});
            Check(cold.DistributionStudy!.Heat.Diagnostics.Any(d=>d.Code=="thermal.receiver"));
            Check(cold.CalculationState=="HydraulicsReview");
        });

        Test("VIS-07 HYD-010 Critical branch, header sum, signed pressure trace, thermal inspection and replay", () =>
        {
            // Each branch requires 200 W at 10 K. Source and shared pipes see twice the branch flow.
            const double q=5e-6;
            double laminar=128*.001/(Math.PI*Math.Pow(.02,4));
            double common=100+2*laminar*(2*q);
            double high=common+2*laminar*q+1000+50;
            var area=new PlanBox(0,0,3,2);
            FloorRoom Fixture(string id,double x,double resistance)=>new(id,id,[area with {X=x}],[],[],20,3,0,"Tile",.01,29,new(x,1))
            {
                Heating=new(0,new("Demo","Synthetic",500,50,1,10,60,resistance)){Layout=new(1,true,1,.6,.1)},
                ExternalLoad=new(200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {
                Rooms=[Fixture("A",0,1e12),Fixture("B",4,2e12)],FlowC=45,ReturnC=35,Fluid=water,
                Distribution=new("Synthetic",high+1,1e10,1e12,500,.05,.02,0,0,0,0,[new("A",.09),new("B",.18)],[]),
                DistributionLeads=[new("EG","HK",1,1),new("EG","A-HK01",1,1),new("EG","B-HK01",1,1)]};
            var design=BuildingFloor.Calculate(input);
            var graph=new BuildingGraph(design);
            var budget=graph.Budget;
            Check(budget.Critical.BranchId=="B-HK01");
            Near(budget.Critical.RequiredPa,high,1e-8);
            Near(budget.Paths.Single(p=>p.RoomId=="A").RequiredPa,high-25,1e-8);
            Near(budget.Segments.Single(s=>s.Id=="HK-out").FlowM3S,2*q,1e-14);
            Near(budget.PumpGainPa,high,1e-8);
            var diagram=new BuildingDiagram(graph);
            Check(diagram.Items.Select(x=>x.Id).Distinct().Count()==graph.Network.Nodes.Length+graph.Network.Links.Length);
            var svg=XElement.Parse(diagram.Svg(graph.After));
            Check(svg.Descendants().Count(e=>e.Attribute("data-id")!=null)==diagram.Items.Count);
            foreach(var state in new[]{graph.After,graph.Before!})
            {
                var pressures=state.Solution.Nodes.ToDictionary(n=>n.Id,n=>n.PressurePa);
                foreach(var path in budget.Paths)
                {
                    Near(path.Edges.Sum(id=>state.Solution.Links.Single(x=>x.Id==id).DropPa),0,1e-5);
                    foreach(var id in path.Edges)
                    {
                        var e=graph.Network.Links.Single(x=>x.Id==id);
                        Near(pressures[e.From]-pressures[e.To],state.Solution.Links.Single(x=>x.Id==id).DropPa,1e-5);
                    }
                }
                foreach(var item in diagram.Items)
                {
                    var detail=state.Details[item.Id];
                    Check(detail.Rules.Length>0 && detail.Formula.Length>0 && detail.Value.Length>0 && detail.Inputs.Length>0);
                }
                var header=state.Heat.Links.Single(x=>x.Id=="HK-out");
                double total=state.Solution.Links.Single(x=>x.Id=="HK-out").FlowM3S;
                Near(header.InletK,318.15-400/(4000000*total),1e-6);
            }
            Check(graph.Before!.Details["A-HK01-valve"].Inputs.Any(x=>x.Contains("Stufe A ·")));
            Check(graph.After.Details["A-HK01-valve"].Inputs.Any(x=>x.Contains("Stufe B ·")));
            var reversed=new BuildingGraph(BuildingFloor.Calculate(input with {Rooms=input.Rooms.Reverse().ToArray()}));
            Check(reversed.Budget.Critical.BranchId==budget.Critical.BranchId);
        });

        Test("HYD-09 Direct radiator and FBH header retain distinct demands, branches and source limits", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
            {
                Heating=new(.5,new("Demo","Synthetic",3000,50,1,1,60,1e12)){Layout=new(1,false,1,.6,.1)},
                ExternalLoad=new(1200,"Synthetic")
            };
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],Fluid=water,
                Distribution=new("Synthetic",16000,1e10,1e10,2000,.1,.02,0,0,0,1e10,[new("A",1)],[new("B",1)])};
            var design=BuildingFloor.Calculate(PanelStudy(input,false));
            var branches=TwoPipe.Branches(design);
            Check(branches.Any(b=>b.Header=="FBH") && branches.Any(b=>b.Header==null && b.Radiator!=null));
            var lengths=branches.ToDictionary(b=>b.Id,b=>new LeadPair(1,1));
            lengths.Add("FBH",new(2,2));
            var network=TwoPipe.Compile(design,lengths);
            var solved=TwoPipe.Solve(network);
            var flows=solved.Balance.Result.Links.ToDictionary(f=>f.Id);
            Near(flows["plant"].FlowM3S,flows["FBH-in"].FlowM3S+flows["R-HK01-load"].FlowM3S,1e-12);
            Near(flows["FBH-in"].FlowM3S,flows["FBH-out"].FlowM3S,1e-12);
            foreach(var branch in branches.Where(b=>b.Circuit!=null))
                Near(flows[branch.Id+"-load"].TargetM3S!.Value,branch.Circuit!.DesignFlowM3S,1e-12);
            Check(solved.Balance.Status==Status.INFEASIBLE);
        });

        Test("PRD-04 A catalog draft survives LPFG, only a complete curve contributes", () =>
        {
            var source=new PanelSource("test-1","Synthetic","Test","22",1,.6,.1,1000,50,1,null,null,null,new string('0',64),1,"v1");
            var box=new PlanBox(0,0,4,3);
            var input=BuildingFloor.Empty("Synthetic") with {FlowC=45,ReturnC=35};
            var draft=source.Select(2,true);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(900,"Synthetic"),Heating=draft.Resolve(0)};
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input with {Rooms=[room]},EntryPoint.Json));
            var first=BuildingFloor.Calculate(saved).Rooms.Single();
            Check(first.Input.Heating!.Draft==draft && first.RadiatorContributionW==0 && first.DeficitW==900);
            Check(first.HeatingResult!.RadiatorAvailableW==null);
            var reviewed=(draft with {Minimum=15,Maximum=55}).Resolve(0);
            Check(reviewed.Catalog==source && reviewed.Layout!.ViaHeader && reviewed.Draft==null);
            var second=BuildingFloor.Calculate(saved with {Rooms=[room with {Heating=reviewed}]}).Rooms.Single();
            Near(second.RadiatorContributionW,800,1e-8);
            Check(second.HeatingResult!.RadiatorDropPa==null);
        });

        Test("PRD-05 RAD-001 Synthetic exact grid, local-only evidence and out-of-grid rejection", () =>
        {
            var example=new RadiatorSelection("Synthetic","Chart formula fixture",1000,50,1.30,null,null);
            var grid=new PanelGrid("Synthetic","test",50,new(76,64,20),[new(52,36,20),new(54,36,20)]);
            var x=example with {Grid=grid.Id};
            // 32 and 16 K terminal differences give 16 / ln(2) K independently.
            Near(RoomHeatingDesign.Capacity(x,52,36,20,grid)!.Value,
                1000*Math.Pow(16/Math.Log(2)/50,1.30),1e-10);
            Near(RoomHeatingDesign.Capacity(x,76,64,20,grid)!.Value,1000,1e-10);
            Check(RoomHeatingDesign.Capacity(x,52,36,20)==null);
            Check(RoomHeatingDesign.Capacity(x,52,36,20,grid with {Id="Other"})==null);
            Check(RoomHeatingDesign.Capacity(x,53,36,20,grid)==null);
            Check(RoomHeatingDesign.Capacity(x,52,36,21,grid)==null);
            Check(RoomHeatingDesign.Capacity(x,36,52,20,grid)==null);
            var audit=new PanelAudit("test","synthetic"){LocalGrid=grid};
            var json=JsonSerializer.SerializeToUtf8Bytes(audit,EntryPoint.Json);
            var fields=JsonDocument.Parse(json).RootElement;
            Check(fields.EnumerateObject().Count()==2 && fields.GetProperty("article").GetString()=="synthetic");
            Check(EntryPoint.Parse<PanelAudit>(json).LocalGrid==null);
            try
            {
                EntryPoint.Parse<PanelAudit>(Encoding.UTF8.GetBytes("""{"status":"test","article":"x","localGrid":{}}"""));
                throw new Exception("Embedded operating grid accepted");
            }
            catch(JsonException){}
            var manual=example with {MinimumExcessK=5,MaximumExcessK=60,Exponent=1};
            Near(RoomHeatingDesign.Capacity(manual,45,30,20)!.Value,350,1e-10);
            var suspect=new PanelSource("test","Purmo","Compact","Synthetic",1,.6,.1,1000,50,1.3,
                null,null,null,new string('0',64),1,"20260623"){Audit=new("match","synthetic")};
            Check(suspect.Select(1,false).Resolve(0).Draft!=null);
            try {RoomHeatingDesign.Validate(new(0,x));throw new Exception("Unbound manufacturer grid accepted.");}
            catch(InvalidDataException){}
        });

        Test("RAD-08 Discrete catalog duty respects exact triplets, lower bound and shortfall", () =>
        {
            // Synthetic linear exponent, 20 W/K. Terminal differences are 32 and 8, 16 or 24 K.
            var grid=new PanelGrid("Synthetic","test",50,new(76,64,20),
                [new(52,36,20),new(52,28,20),new(52,44,20),new(54,34,20),new(52,34,21)]);
            var x=new RadiatorSelection("Fixture","Synthetic",1000,50,1,null,null){Grid=grid.Id};
            (double LoadW,double ReturnC) Select(double watts)=>
                RoomHeatingDesign.CatalogPoint(x,grid,52,44,20,watts)!.Value;
            Near(Select(400).ReturnC,36,0);
            Near(Select(400).LoadW,320/Math.Log(2),1e-10);
            Near(Select(1).ReturnC,28,0);
            Near(Select(1).LoadW,480/Math.Log(4),1e-10);
            Near(Select(800).ReturnC,44,0);
            Near(Select(800).LoadW,160/Math.Log(4d/3),1e-10);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,43,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,53,44,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,44,21,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,null,52,44,20,400)==null);
            Check(RoomHeatingDesign.CatalogPoint(x,grid,52,44,20,0)==null);
        });

        Test("LOAD-10 Example room types are opt-in and preserve geometry and explicit air streams", () =>
        {
            var input=Read<FloorBuilding>("bungalow.floor");
            Check(RoomDefaults.Suggest("Unknown")==null && RoomDefaults.Presets.Count==input.Rooms.Length);
            foreach(var room in input.Rooms)
            {
                var preset=RoomDefaults.Suggest(room.Name)!;
                Check(preset.Id=="bungalow-v1/"+room.Id && room.RoomTypeId==null);
                var result=preset.Apply(room with {SetpointC=12,AirChangesPerHour=0,SurfaceLimitC=25});
                Check(result==(room with {RoomTypeId=preset.Id}));
                Check(RoomDefaults.Origin(result with {SetpointC=13}).Contains("angepasst"));
            }
            var original=input.Rooms[0] with {LoadInputs=new(null,0,"Synthetic",new(5,40,75))};
            var changed=RoomDefaults.Suggest("Bad")!.Apply(original);
            Check(changed.LoadInputs==original.LoadInputs && changed.AirChangesPerHour==original.AirChangesPerHour);
        });

        Test("LOAD-10 Omission, partial allowance and justified zero remain distinguishable", () =>
        {
            var project=Read<FloorBuilding>("bungalow.floor");
            var partial=EntryPoint.Parse<RoomLoadInputs>("""{"pickupW":0,"reference":"Synthetic"}"""u8.ToArray());
            Check(partial.BridgeWK==null && partial.PickupW==0);
            var baseline=BuildingCalculation.Calculate(project);
            var inputs=project.Rooms.Select((r,i)=>r with {LoadInputs=i==0?partial:new(0,0,"Synthetic")}).ToArray();
            var study=BuildingCalculation.Calculate(project with {Rooms=inputs});
            Near(study.RoomTargetsW,baseline.RoomTargetsW,1e-9);
            Check(study.RoomsWithOpenAllowances==1 && baseline.RoomsWithOpenAllowances==inputs.Length);
            var first=study.Storeys.Single().Study.Rooms.Single(r=>r.Input.Id==inputs[0].Id);
            Check(first.MissingBridge && !first.MissingPickup);
            var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.WriteHeatLoad(study,directory);
                Check(File.ReadAllText(Path.Combine(directory,"report.html")).Contains("<td>Offen</td><td>0 W</td>"));
                var reopened=EntryPoint.Parse<FloorBuilding>(File.ReadAllBytes(Path.Combine(directory,"building.lpfg")));
                Check(BuildingCalculation.Calculate(reopened).RoomsWithOpenAllowances==1);
            }
            finally { if(Directory.Exists(directory))Directory.Delete(directory,true); }
            try {new RoomLoadInputs(0,0).Validate("Demo");throw new Exception("Unjustified zero accepted");}
            catch(InvalidDataException){}
        });

        Test("BIM-11 Plan region replay, pitch, area allocation and conflict rejection", () =>
        {
            var box=new PlanBox(0,0,6,4);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center);
            var input=ModelEnvelopeAnalysis.Attach(BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="doc"},
                new("L",[],[],[]));
            PlanRegion Region(string id,string name,double x,double width)=>
                new(new(id,"rev",id+"-type","1"),name,RoomContour.Rectangle(new(x,0,width,4)));
            var floor=Region("a","LF-Heizfläche",0,3);
            var edge=Region("b","LF-Randzone-150",3,1);
            var corridor=Region("c","LF-Zuleitung",4,1);
            var blocked=Region("d","LF-Blindfläche",5,1);
            var view=new ZoneSnapshot("View","L",[floor,edge,corridor,blocked]);
            var planned=ZoneTransfer.Propose(input,view);
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(planned,EntryPoint.Json));
            Check(ZoneTransfer.Current(saved,view) && saved.Plan!.Zones.Length==4);
            var pieces=BuildingGeometry.HeatingPieces(saved,room);
            Near(pieces.Sum(p=>p.Area.Area),16,1e-9);
            Near(pieces.Where(p=>p.MaxPitchM==.15).Sum(p=>p.Area.Area),4,1e-9);
            Check(!ZoneTransfer.Current(saved,view with {Regions=[floor,edge,corridor]}));
            var moved=floor with {Source=floor.Source with {Revision="v2"}};
            Check(!ZoneTransfer.Current(saved,view with {Regions=[moved,edge,corridor,blocked]}));
            void RejectZone(ZoneSnapshot proposed)
            {
                try {ZoneTransfer.Propose(saved,proposed);}
                catch(InvalidDataException){return;}
                throw new Exception("Invalid region accepted.");
            }
            RejectZone(view with {ViewId="other"});
            RejectZone(view with {Regions=[floor,Region("e","LF-Blindfläche",2,1)]});
            RejectZone(view with {Regions=[Region("e","LF-Heizfläche",5,2)]});
            RejectZone(view with {Regions=[Region("e","LF-Randzone-90",2,1)]});
            Check(input.Plan!.Zones.Length==0);
        });

        Test("RAD-06 Two radiator models, retained identities, temperature and residual after limited floor output", () =>
        {
            // UFH-009 / RAD-001..003: synthetic linear characteristics at 20 K, two unequal branches.
            var box=new PlanBox(0,0,4,3);
            var first=new EmitterInput("Synthetic A","Lab",500,50,1,10,60,1e12,1,true,1,.6,.1,null);
            var second=first with {Product="Synthetic B",Watts=1000,ViaHeader=false,WidthM=2};
            var extra=new RadiatorGroup("G00000000000000000000000000000001",second);
            var heating=RoomHeating.Compose(.7,.1,[new("HK",first),extra]);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(1000,"Synthetic"),Heating=heating};
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],FlowC=45,ReturnC=35,Fluid=water};
            var copy=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(input,EntryPoint.Json));
            var run=new FloorRun("R-01","R",box,new("horizontal",.15,80,0,0,[]),[],[],80,0,0,650,0,25);
            var row=new RoomFloor(copy.Rooms.Single(),new(0,0,0,0,0,0),[run],0);
            var result=row with {HeatingResult=RoomHeatingDesign.Evaluate(copy,row)};
            Near(result.DesignLoadW,1000,1e-8);
            Near(result.EmitterTargetW,1100,1e-8);
            Near(result.FloorTargetW,770,1e-8);
            Near(result.FloorCreditedW,650,1e-8);
            Near(result.RadiatorTargetW,450,1e-8);
            Near(result.RadiatorContributionW,450,1e-8);
            Near(result.CombinedReserveW,150,1e-8);
            Near(result.HeatingResult!.RadiatorAvailableW!.Value,600,1e-8);
            // RAD-002, THM-002: 450 W split 1:2. Both linear curves need 15 K mean
            // excess, hence 25 °C return and 20 K spread at 45 °C supply.
            Near(result.HeatingResult.RadiatorFlowM3S!.Value,5.625e-6,1e-12);
            var duties=result.HeatingResult.Duties;
            Near(duties[0].LoadW!.Value,150,1e-8);
            Near(duties[1].LoadW!.Value,300,1e-8);
            Near(duties[0].FlowM3S!.Value,1.875e-6,1e-12);
            Near(duties[1].FlowM3S!.Value,3.75e-6,1e-12);
            Near(duties[1].DropPa!.Value,14.0625,1e-8);
            Near(RadiatorChoices.Required(result,extra.Id),250,1e-8);
            var options=RadiatorChoices.Options(copy,room,"Synthetic",1,250,true).ToArray();
            Check(options.Length==1 && options[0].Input.Product=="Synthetic B");
            var branches=TwoPipe.Branches(new(copy,[result],null,null){DesignAttempted=true});
            Check(branches.Single(b=>b.Id=="R-HK01").Header=="HK");
            var b=branches.Single(b=>b.Id=="R-"+extra.Id+"01");
            Check(b.Header==null && b.Layout!.WidthM==2);
            Near(b.Watts,300,1e-8);
            Near(b.ReturnC!.Value,25,1e-8);
            var lower=RoomHeatingDesign.Evaluate(copy with {FlowC=35,ReturnC=25},row);
            Near(lower.RadiatorAvailableW!.Value,300,1e-8);
            Near(lower.UnmetW,150,1e-8);
            Near(lower.Duties[0].RequestedW!.Value,150,1e-8);
            Near(lower.Duties[1].RequestedW!.Value,300,1e-8);
            Near(lower.RadiatorDutyW!.Value,300,1e-8);
            Near(lower.RadiatorExcessW!.Value,0,1e-8);
            var partial=RoomHeating.Compose(.7,.15,[extra with {Input=second with {Minimum=null}},new("HK",first)]);
            var draft=RoomHeatingDesign.Evaluate(copy,row with {Input=room with {Heating=partial}});
            Near(draft.RadiatorAvailableW!.Value,200,1e-8);
            Near(draft.UnmetW,300,1e-8);
            Check(draft.Duties.Length==2 && draft.Duties[1].CapacityW==null);
            try {RoomHeating.Compose(.7,.1,[extra,extra]);throw new Exception("Duplicate ID accepted.");}
            catch(InvalidDataException){}
        });

        Test("RAD-06 Supply and return each affect floor and radiator screening at fixed pitch", () =>
        {
            var box=new PlanBox(0,0,3,2);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ExternalLoad=new(1200,"Synthetic"),Heating=new(.7,new("Panel","Synthetic",1000,50,1,1,60))};
            var input=PanelStudy(BuildingFloor.Empty("Synthetic") with {Rooms=[room],PitchM=[.2]},true,.2);
            RoomFloor Study(double supply,double ret)=>BuildingFloor.Calculate(input with {FlowC=supply,ReturnC=ret}).Rooms.Single();
            var initial=Study(35,30);
            var lowerSupply=Study(33,30);
            var lowerReturn=Study(35,28);
            Check(initial.AvailableW>0 && lowerReturn.AvailableW>0 && lowerSupply.AvailableW>0);
            Near(initial.HeatingResult!.RadiatorAvailableW!.Value,250,1e-8);
            foreach(var item in new[]{lowerSupply,lowerReturn})
            {
                Near(item.HeatingResult!.RadiatorAvailableW!.Value,230,1e-8);
                double lm=item==lowerSupply?3/Math.Log(13d/10):7/Math.Log(15d/8);
                Near(item.AvailableW/initial.AvailableW,lm/(5/Math.Log(1.5)),1e-8);
                Check(item.RadiatorTargetW>initial.RadiatorTargetW);
            }
            Check(lowerSupply.Runs.Sum(x=>x.DesignFlowM3S)>lowerReturn.Runs.Sum(x=>x.DesignFlowM3S));
        });

        Test("RAD-04 Mixed emission credits each watt of design load once", () =>
        {
            var input=BuildingFloor.Empty("Reference");
            var area=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[area],[area],[],20,2.5,.5,"Tile",.01,29,area.Center) {
                ExternalLoad=new(800,"Reference room load"),
                Heating=new(.5,new("Test","Synthetic curve",1200,50,1,10,60))
            };
            input=input with {Rooms=[room],FlowC=45,ReturnC=35};
            var planned=BuildingFloor.Calculate(input).Rooms.Single();
            var result=planned.HeatingResult!;
            Near(result.FloorTargetW,400,1e-8);
            Near(result.RadiatorAvailableW!.Value,480,1e-8);
            Near(result.FloorCreditedW+result.RadiatorTargetW,800,1e-8);
            Check(result.FloorCreditedW<=400 && result.RadiatorDropPa==null);
            var invalid=BuildingFloor.Calculate(input with {FlowC=30,ReturnC=25},false).Rooms.Single();
            Check(invalid.HeatingResult?.RadiatorAvailableW==null);
        });

        Test("BIM-12 Revision binding, stale results and explicit one-level refresh", () =>
        {
            static void Reject(Action action)
            {
                try {action();}catch(InvalidDataException){return;}
                throw new Exception("Stale or changed geometry accepted");
            }
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,3,.5,"Tile",.01,29,box.Center)
                {ModelElement="uid",ModelRevision="r1"};
            var input=BuildingFloor.Empty("Synthetic") with {Rooms=[room],SourceDocument="document",EnvelopeSource=new("L",[],[],[])};
            var live=ModelSync.Bind(input,"v1",0);
            var edited=live with {Rooms=[room with {SetpointC=22}]};
            var saved=EntryPoint.Parse<FloorBuilding>(JsonSerializer.SerializeToUtf8Bytes(edited,EntryPoint.Json));
            BuildingReview.MatchSnapshot(live,saved);
            foreach(var change in new[]{room with {HeightM=4},room with {ModelRevision="r2"},room with {Outline=[]},
                room with {ModelElement="other"},room with {HeatingAreas=[new(2,2,3,1)]}})
                Reject(()=>ModelSync.CheckGeometry(saved with {Rooms=[change]}));
            var newer=ModelSync.Bind(input with {Rooms=[room with {ModelRevision="r2",HeightM=4}]},"v1",0);
            Reject(()=>BuildingReview.MatchSnapshot(newer,saved));
            Reject(()=>ModelSync.Propose(newer,saved with {SourceDocument="other"}));
            Reject(()=>ModelSync.Propose(newer,saved with {Rooms=[room with {ModelElement="other"}]}));
            var update=ModelSync.Propose(newer,saved);
            Check(update.AffectedRooms.SequenceEqual(["R"]) && !update.Candidate.ReviewedModelAssumptions);
            var revised=update.Candidate.Rooms.Single();
            Near(revised.SetpointC,22,0);
            Near(revised.FloorAreaM2*revised.HeightM,48,1e-10);
            Near(saved.Rooms.Single().HeightM,3,0);
            BuildingReview.MatchSnapshot(newer,update.Candidate);
            var dir=Directory.CreateTempSubdirectory();
            try
            {
                var notices=new ModelNotices(dir.FullName);
                var rev=ModelSync.Revision(live);
                notices.Mark(rev,["R"]);
                Reject(()=>notices.Check(saved));
                notices.Check(newer);
                notices.Revalidated(rev);
                notices.Check(saved);
            }
            finally{dir.Delete(true);}
        });
        Test("BIM-13 Reject changed parameters or identities before any write", () =>
        {
            var a=new WriteField("one","1","LF_Flow","100","90");
            var b=a with {Element="two"};
            ModelSync.RequireUnchanged([a,b],[b,a]);
            foreach(var observed in new WriteField[][]{[b],[a,a],[a,b with {Previous="110"}],
                [a,b with {Revision="2"}],[a,b with {Proposed="91"}],[a,b with {Element="three"}]})
            {
                try {ModelSync.RequireUnchanged([a,b],observed);}
                catch(InvalidDataException){continue;}
                throw new Exception("Write conflict escaped preflight");
            }
        });
        Test("BIM-07 Preserve desktop room edits across a one-step G10 height round trip", () =>
        {
            var sample=Read<FloorBuilding>("bungalow.floor");
            var room=sample.Rooms[0] with {ModelElement="room",ModelRevision="v1",HeightM=3.0000000000000004};
            var capture=sample with {Rooms=[room],SourceDocument="fixture"};
            var edited=room with {Name="Badezimmer 3",SetpointC=24,AirChangesPerHour=1,HeightM=3};
            BuildingReview.MatchSnapshot(capture,capture with {Rooms=[edited]});
            void Reject(FloorRoom changed)
            {
                try {BuildingReview.MatchSnapshot(capture,capture with {Rooms=[changed]});}
                catch(InvalidDataException){return;}
                throw new Exception("Invalid room change accepted.");
            }
            Reject(edited with {ModelRevision="v2"});
            Reject(edited with {ModelElement="other"});
            Reject(edited with {Outline=[]});
            Reject(edited with {HeightM=3.001});
            Reject(edited with {HeightM=Math.BitDecrement(3d)});
            Reject(edited with {HeightM=Math.BitIncrement(room.HeightM)});
        });

        Test("BIM-07 Reject changed room identity, geometry or source model", () =>
        {
            var original=Read<FloorBuilding>("bungalow.floor") with { SourceDocument="reference-model" };
            BuildingReview.MatchSnapshot(original,original with { OutsideC=-12 });
            void RejectSnapshot(FloorBuilding changed)
            {
                try {BuildingReview.MatchSnapshot(original,changed);}
                catch(InvalidDataException){return;}
                throw new Exception("Stale room snapshot accepted.");
            }
            RejectSnapshot(original with {SourceDocument="different"});
            RejectSnapshot(original with {Rooms=[original.Rooms[0] with {ModelRevision="changed"},..original.Rooms.Skip(1)]});
            RejectSnapshot(original with {Rooms=[original.Rooms[0] with {HeightM=3},..original.Rooms.Skip(1)]});
        });

        Test("UFH-04 Building loads, complete paths, loop flow, IFC and DXF", () =>
        {
            var input = Read<FloorBuilding>("bungalow.floor");
            var loadOnly = BuildingFloor.Calculate(input,false);
            var study = BuildingFloor.Calculate(input);
            Check(loadOnly.Hydraulics==null && loadOnly.Rooms.All(r=>r.Runs.Length==0));
            Check(study.Rooms.Single(r=>r.Input.Id=="BAD").Input.Name=="Bad");
            Check(study.Rooms.Sum(r=>r.Runs.Length)>0);
            Check(study.Rooms.SelectMany(r=>r.Runs).All(r=>r.CorridorRouted));
            Check(study.Rooms.All(r=>r.UnroutedM2==0 || r.RoutingIssue!=null));
            Check(study.Rooms.Select(r=>r.Loss).SequenceEqual(loadOnly.Rooms.Select(r=>r.Loss)));
            Near(study.Rooms.Sum(r=>r.Loss.AdjacentW),0,1e-8);
            var flows = study.Hydraulics!.Links.ToDictionary(f=>f.Id);
            var drawing = BuildingExport.Geometry(study);
            foreach(var run in study.Rooms.SelectMany(r=>r.Runs))
            {
                var traces = drawing.Lines.Where(l=>l.Id.StartsWith(run.Id+"-",StringComparison.Ordinal)).ToArray();
                Check(traces.Length==3 && traces[0].Points[^1]==traces[1].Points[0] && traces[1].Points[^1]==traces[2].Points[0]);
                Near(traces.Sum(t=>t.LengthM),run.LengthM,.0015*run.LengthM);
                Near(flows[run.Id+"-load"].TargetM3S!.Value,run.DesignFlowM3S,1e-12);
                var segments=study.Network!.Links.OfType<Pipe>().Where(p=>p.Id.StartsWith(run.Id+"-",StringComparison.Ordinal)).ToArray();
                Check(segments.Length==3);
                Near(segments.Sum(p=>p.LengthM),run.LengthM,1e-10);
                Near(segments.Sum(p=>Hydraulics.PipeLoss(input.Fluid,p,run.DesignFlowM3S).DropPa),run.PipeDropPa,.0001);
                Check(traces[1].Points.All(p=>p.X>=run.Panel.X && p.X<=run.Panel.X+run.Panel.Width &&
                    -p.Y>=run.Panel.Y && -p.Y<=run.Panel.Y+run.Panel.Height));
            }
            string dir=Path.Combine(Path.GetTempPath(),"loopforge-building-"+Guid.NewGuid().ToString("N"));
            try
            {
                BuildingExport.Write(study,dir);
                Check(File.Exists(Path.Combine(dir,"paths.json")));
                var schema=XElement.Load(Path.Combine(dir,"hydraulics.svg"));
                Check(schema.Descendants().Any(e=>e.Attribute("data-id")?.Value=="BAD-01-coil"));
                var savedInput = EntryPoint.Read(Path.Combine(dir,"building.lpfg"));
                using var project = ProjectFormat.ReadObject(savedInput);
                Check(ProjectFormat.ContainsBuilding(project.RootElement));
                Check(EntryPoint.Parse<FloorBuilding>(savedInput).Rooms.Length==7);
                foreach(string ext in new[]{"ifc","dxf"})
                {
                    var imported=Drawing.Open(Path.Combine(dir,"plan."+ext));
                    Check(imported.Lines.Length==drawing.Lines.Length);
                    Near(imported.Lines.Sum(t=>t.LengthM),drawing.Lines.Sum(t=>t.LengthM),1e-5);
                }
            }
            finally { if(Directory.Exists(dir)) Directory.Delete(dir,true); }
        });

        Test("LOAD-02 Stationary fixture with explicit window, roof, wall, ground and air losses", () =>
        {
            var input=BuildingFloor.Empty("Reference");
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[new(new(0,0),new(4,0),2,"Window")],20,2.5,.5,
                "Tile",.015,29,new(0,1));
            AssemblyInput Build(double r)=>new("Reference layer",0,[new("Layer",r,1)]);
            var loss=BuildingFloor.Calculate(input with {Rooms=[room],Wall=Build(2),Roof=Build(4),Ground=Build(3),
                OpeningUw=1.5,OutsideC=-10,GroundC=8},false).Rooms.Single().Loss;
            Near(loss.WallW,120,1e-9);
            Near(loss.OpeningsW,90,1e-9);
            Near(loss.RoofW,90,1e-9);
            Near(loss.GroundW,48,1e-9);
            Near(loss.AirW,153,1e-9);
            Near(loss.LoadW,501,1e-9);
        });
        Test("LOAD-07 Outdoor bridges, heating-up and separate air streams", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("R","Room",[box],[box],[],20,2.5,.5,"Tile",.015,29,new(0,1));
            var input=BuildingFloor.Empty("Reference") with {OutsideC=-10};
            RoomLoss Solve(RoomLoadInputs? values) =>
                BuildingFloor.Calculate(input with {Rooms=[room with {LoadInputs=values}]},false).Rooms.Single().Loss;
            var basis=new RoomLoadInputs(2,75,"Synthetic",new(5,40,75));
            var loss=Solve(basis);
            Near(loss.AirW,153,1e-9);
            Near(loss.BridgeW,60,1e-9);
            Near(loss.LoadW-Solve(null).LoadW,135,1e-9);
            Near(Solve(basis with {Air=new(5,40,100)}).AirW,51,1e-9);
            Near(Solve(basis with {Air=new(5,40,0)}).AirW,459,1e-9);
            Near(Solve(basis with {Air=null}).AirW,153,1e-9);
            foreach(var bad in new[]{basis with {Reference=" "},basis with {BridgeWK=-1},
                basis with {PickupW=double.NaN},basis with {Air=new(0,1,101)},basis with {Air=new(-1,0,0)}})
            {
                try { Solve(bad); }
                catch(InvalidDataException) { continue; }
                throw new Exception("Invalid load input accepted");
            }
        });
        Test("LOAD-08 Net building balance excludes internal transfer and external targets", () =>
        {
            FloorRoom Room(string id,double x,double t)
            {
                var box=new PlanBox(x,0,3,3);
                return new(id,id,[box],[],[],t,2.5,0,"Tile",.01,29,box.Center)
                    {Contour=RoomContour.Rectangle(box)};
            }
            var input=BuildingFloor.Empty("Reference") with { Site=new("Test","","Deutschland","Synthetic",true),
                Rooms=[Room("A",0,25) with { LoadInputs=new(0,75,"Synthetic") },Room("B",3,15)] };
            var plan=RoomWalls.Rebuild(input);
            var project=input with {Plan=plan};
            var study=BuildingCalculation.Calculate(project);
            var balance=study.Balance!;
            var u=1/plan.WallTypes.Single(t=>t.Id==plan.Walls.First(w=>w.AdjacentId==null).TypeId).Assembly.Resistance;
            var expected=60*(22.5*u+9/input.Roof.Resistance)+24*9/input.Ground.Resistance;
            Near(balance.SteadyW,expected,1e-8);
            Near(balance.TotalW,expected+75,1e-8);
            var overridden=BuildingCalculation.Calculate(project with {
                Rooms=[input.Rooms[0] with {ExternalLoad=new(8000,"Synthetic")},input.Rooms[1]]});
            Near(overridden.Balance!.TotalW,expected+75,1e-8);
            Check(overridden.RoomTargetsW>=8000);
        });

        Test("LOAD-09 Buffer space replaces outdoor wall and window terms", () =>
        {
            var box=new PlanBox(0,0,4,3);
            var room=new FloorRoom("A","A",[box],[],[],20,2.5,0,"Tile",.01,29,box.Center);
            var wall=new PlanWall("W","AW","A",null,new(0,0),new(4,0)){Unheated=new(10,"Synthetic")};
            var model=BuildingFloor.Empty("Reference") with {Rooms=[room],Plan=new(
                [new("AW",WallCategory.Exterior,new("Exterior",0,[new("Layer",.2,.1)]))],
                [wall],[new("Window","W",OpeningKind.Window,1,2,1,1.5)],[])};
            var loss=BuildingFloor.Calculate(model,false).Rooms.Single().Loss;
            Near(loss.UnheatedW,70,1e-9);
            Near(loss.WallW,0,1e-9);
            Near(loss.OpeningsW,0,1e-9);
            foreach(var invalid in new[]{wall with {Terrain=new(0,0)},wall with {Unheated=new(10," ")},
                wall with {Unheated=new(double.NaN,"Synthetic")}})
            {
                try {BuildingFloor.Calculate(model with {Plan=model.Plan with {Walls=[invalid]}},false);}
                catch(InvalidDataException){continue;}
                throw new Exception("Invalid boundary accepted");
            }
        });

        Test("LOAD-03 Typed walls deduct opening area and conserve interior transfer", () =>
        {
            var input=BuildingFloor.Empty("Reference");
            var a=new PlanBox(0,0,4,3);
            var b=new PlanBox(4.2,0,4,3);
            FloorRoom Room(string id,PlanBox box,double c)=>new(id,id,[box],[box],[],c,2.5,0,"Tile",.01,29,box.Center);
            var model=input with {Rooms=[Room("A",a,20),Room("B",b,15)],Partitions=[new("A","B",3)],Plan=new(
                [new("AW",WallCategory.Exterior,new("Exterior",0,[new("Layer",.2,.1)])),
                 new("IW",WallCategory.Interior,new("Interior",0,[new("Layer",.2,.2)]))],
                [new("Wall1","AW","A",null,new(0,0),new(4,0)),new("Wall2","IW","A","B",new(4.1,0),new(4.1,3))],
                [new("Window1","Wall1",OpeningKind.Window,1,2,1,1.5),
                 new("Door1","Wall2",OpeningKind.Door,0,1,2,2)],[])};
            var loss=BuildingFloor.Calculate(model,false).Rooms;
            Near(loss[0].Loss.WallW,120,1e-8);
            Near(loss[0].Loss.OpeningsW,90,1e-8);
            Near(loss[0].Loss.AdjacentW,47.5,1e-8);
            Near(loss[1].Loss.AdjacentW,-47.5,1e-8);
            var external=BuildingFloor.Calculate(model with {Rooms=[model.Rooms[0] with {ExternalLoad=new(800,"Reference file")},model.Rooms[1]]},false);
            Near(external.Rooms[0].DesignLoadW,800,1e-8);
            Near(external.Rooms[0].Loss.LoadW,loss[0].Loss.LoadW,1e-8);
        });

        Test("UFH-05 Reserve lead area, handle pressure limits and report an unconnected corridor", () =>
        {
            var empty=BuildingFloor.Empty("Corridor reference");
            var panel=new PlanBox(2,0,4,3);
            var room=new FloorRoom("R","Room",[panel],[panel],[],20,2.5,.5,"Tile",.01,29,new(2,1));
            var plan=new BuildingPlan([],[],[],[new("Z1",FloorZoneKind.Corridor,new(0,.1,2.55,.9)),
                new("Z2",FloorZoneKind.Perimeter,new(5,0,1,3),"R",.12)]);
            var model=PanelStudy(empty with {Rooms=[room],Plan=plan,Manifold=new(.24,.48),MaxLengthM=40,MaxDropKPa=5},true,.12);
            var pieces=BuildingGeometry.HeatingPieces(model,room);
            Near(pieces.Sum(p=>p.Area.Area),12-.55*.9,1e-8);
            Near(pieces.Where(p=>p.MaxPitchM!=null).Sum(p=>p.Area.Area),3,1e-8);
            var routed=BuildingFloor.Calculate(model).Rooms.Single();
            Check(routed.Runs.Length>1);
            Check(routed.Runs.All(r=>r.CorridorRouted && r.LengthM<=40 && r.PipeDropPa<=5000));
            Check(routed.Runs.SelectMany(r=>new[]{r.Supply[0],r.Return[0]}).Distinct().Count()==2*routed.Runs.Length);
            var isolated=BuildingFloor.Calculate(model with {Plan=plan with {Zones=[plan.Zones[0] with {Area=new(0,0,1,1)}]}});
            Check(isolated.Rooms.Single().Runs.Length==0 && isolated.Rooms.Single().RoutingIssue!=null);
        });
        Test("BIM-06 Orthogonal boundary decomposition preserves an interior exclusion", () =>
        {
            LoopForge.Core.Point[] shell=[new(0,0),new(6,0),new(6,4),new(0,4)];
            LoopForge.Core.Point[] hole=[new(2,1),new(4,1),new(4,3),new(2,3)];
            var boxes=RoomGeometry.OrthogonalPanels([shell,hole]);
            Near(boxes.Sum(b=>b.Area),20,1e-10);
            Check(boxes.All(b=>b.Overlap(new(2,1,2,2))==0));
        });

        Test("EDIT-01 Start empty, persist open connections and finish the loop", () =>
        {
            var start=Drafts.Empty("  My project  ");
            Check(start.Network.Name=="My project" && start.Network.Links.Length==0);
            Project Replay(Project p) => Drafts.Prepare(EntryPoint.Parse<Project>(
                JsonSerializer.SerializeToUtf8Bytes(p,EntryPoint.Json)));
            var partial=Drafts.Connect(Replay(start),PartKind.Pump,new(new(0,0)),new(new(200,0)));
            var ends=Drafts.OpenEnds(partial.Network);
            Check(ends.Length==2 && start.Layout!.Nodes.Count==0);
            Reject("graph.cycles",()=>EntryPoint.Calculate(partial));
            var complete=Drafts.Connect(Replay(partial),PartKind.Emitter,new(default,ends[1]),new(default,ends[0]));
            Check(Drafts.OpenEnds(complete.Network).Length==0);
            Check(EntryPoint.Calculate(complete).Hydraulic.Result.Links.Length==2);
            Check(complete.Network.Links.Select(l=>complete.Layout!.Center(l)).Distinct().Count()==2);
            var removed=Drafts.Remove(complete,complete.Network.Links.Last().Id);
            var empty=Drafts.Remove(removed,removed.Network.Links.Single().Id);
            Check(Replay(empty).Network.ReferenceNode=="" && empty.Layout!.Nodes.Count==0);
        });

        Test("EDIT-02 Split, insert and reconnect without mutating an existing revision", () =>
        {
            var initial=Drafts.Circuit("Heizkreis");
            Check(EntryPoint.Calculate(initial).Heat.Links.Length==6);
            var tube=initial.Network.Links.OfType<Pipe>().First();
            var branch=Drafts.Split(initial,tube.Id);
            var inserted=Drafts.Split(initial,tube.Id,PartKind.Valve);
            Check(branch.Network.Nodes.Length==7 && inserted.Network.Nodes.Length==8 && initial.Network.Nodes.Length==6);
            Check(inserted.Network.Links.OfType<Valve>().Count()==2);
            foreach(var next in new[]{branch,inserted})
            {
                Near(next.Network.Links.OfType<Pipe>().Sum(p=>p.LengthM),initial.Network.Links.OfType<Pipe>().Sum(p=>p.LengthM),1e-12);
                Near(next.Network.Links.OfType<Pipe>().Sum(p=>p.LocalK),initial.Network.Links.OfType<Pipe>().Sum(p=>p.LocalK),1e-12);
                Check(EntryPoint.Calculate(next).Hydraulic.Result.CycleCount==1);
            }
            var reverse=Drafts.Replace(initial,tube with {From=tube.To,To=tube.From});
            Check(EntryPoint.Calculate(reverse).Hydraulic.Result.Links.Single(l=>l.Id==tube.Id).FlowM3S<0);
            var tee=branch.Network.Nodes.Last().Id;
            var closed=Drafts.Connect(branch,PartKind.Pipe,new(default,tee),new(default,tube.To));
            Check(EntryPoint.Calculate(closed).Hydraulic.Result.CycleCount==2);
            var loose=Drafts.Detach(initial,tube.Id,tube.From);
            Check(Drafts.OpenEnds(loose.Network).Length==2);
            var joined=Drafts.Join(loose,loose.Network.Nodes[^1].Id,tube.From);
            Check(Drafts.OpenEnds(joined.Network).Length==0);
            Check(EntryPoint.Calculate(joined).DesignSha256==EntryPoint.Calculate(initial).DesignSha256);
            var mapped=Drafts.Prepare(new(two,true,catalog,panel,plan));
            var after=Drafts.Remove(mapped,"E-11");
            Check(after.Catalog==null && after.Plan==null && after.Panel==panel && mapped.Plan==plan);
        });

        Test("VIS-04 Supply, return and bypass follow actual signed flow", () =>
        {
            var flow=NetworkSolver.Solve(two);
            var map=Schematic.Branches(two,flow);
            Check(map["S-01"]==Branch.Supply && map["V-11"]==Branch.Supply && map["R-11"]==Branch.Return);
            Check(map["E-11"]==Branch.Boundary && map["H-01"]==Branch.Boundary);
            var reversed=two with {Links=two.Links.Select(l=>l.Id=="R-11"?l with {From=l.To,To=l.From}:l).ToArray()};
            Check(Schematic.Branches(reversed,NetworkSolver.Solve(reversed))["R-11"]==Branch.Return);
            var bypass=two with {Links=[..two.Links,new Pipe("bypass","S","R",20,.012,0,1)]};
            Check(Schematic.Branches(bypass,NetworkSolver.Solve(bypass))["bypass"]==Branch.Mixed);
            var idle=flow with { Links=flow.Links.Select(l=>l.Id=="S-11"?l with {FlowM3S=0}:l).ToArray() };
            Check(Schematic.Branches(two,idle)["S-11"]==Branch.Unknown);
        });

        Test("VIS-03 Schematic edits retain calculation identity and preserve all components", () =>
        {
            foreach(var network in new[]{one,two})
            {
                var p=Drafts.Prepare(new(network,false));
                Check(p.Layout!.Nodes.Count==network.Nodes.Length);
                Check(network.Links.Select(l=>p.Layout.Center(l)).Distinct().Count()==network.Links.Length);
                var layout=p.Layout.Move(network.Nodes[0].Id,new(900,600)).Move(network.Links[0].Id,new(700,300));
                var moved=p with {Layout=layout};
                var saved=EntryPoint.Parse<Project>(JsonSerializer.SerializeToUtf8Bytes(moved,EntryPoint.Json));
                Check(saved.Layout!.Center(network.Links[0])==new Spot(700,300));
                Check(EntryPoint.Calculate(saved).DesignSha256==EntryPoint.Calculate(p with {Layout=null}).DesignSha256);
                Check(p.Layout.Nodes[network.Nodes[0].Id]!=layout.Nodes[network.Nodes[0].Id]);
                layout.Nodes.Clear();
                try {Drafts.Prepare(moved);throw new Exception("Stale node references accepted");}
                catch(InvalidDataException) {}
            }
        });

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
        Project Full() => new(two, true, catalog, panel, plan);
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
            Check(r.Review.Paths.Count(x => x.Critical) == 1 && r.Review.Paths.All(x => x.Authority is > 0 and < 1));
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
        Console.WriteLine($"{count - failures}/{count} checks passed.");
        return failures == 0 ? 0 : 1;
    }

    private sealed class ClimateHandler(Func<HttpRequestMessage,HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
