using LoopForge.Application;
using LoopForge.Core;
using LoopForge.Exchange;
using System.Xml.Linq;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void BuildingReportChecks(Action<string,Action> Test)
    {
        Test("UFH-04 Building loads, complete paths, loop flow, IFC and DXF", () =>
        {
            var input = Read<FloorBuilding>("bungalow.floor");
            var loadOnly = BuildingFloor.Calculate(input,false);
            var study = BuildingFloor.Calculate(input);
            Check(loadOnly.Hydraulics==null && loadOnly.Rooms.All(r=>r.Runs.Length==0));
            Check(study.Rooms.Single(r=>r.Input.Id=="BAD").Input.Name=="Bad");
            Check(study.Rooms.Sum(r=>r.Runs.Length)>0);
            var unused=study.Rooms.Sum(r=>r.UnroutedM2);
            // The two unqualified 120 mm perimeter regions are never counted as installed.
            double missing=(1.04637-.35084)*(9.14481-6.1)+.81563*3.37099;
            Check(unused>=missing-1e-8,"Perimeter data regression");
            // Three connected living-room regions, independently measured from the drawing.
            double living=4.87044*(4.12-.35248)+(5.09745-1.04637)*(9.14481-6.1)+3.38454*1.01827;
            Check(study.Rooms.Single(r=>r.Input.Id=="W").Runs.Sum(c=>c.Panel.Area)>=living-1e-7,"Feed access regression");
            foreach(var r in study.Rooms.Where(r=>r.FloorTargetW>0))
                Near(r.Runs.Sum(c=>c.Panel.Area)+r.UnroutedM2,
                    BuildingGeometry.HeatingPieces(input,r.Input).Sum(a=>a.Area.Area),1e-7);
            var portLocations=study.Rooms.SelectMany(r=>r.Runs)
                .SelectMany(c=>new[]{c.Supply[0],c.Return[0]}).ToArray();
            Check(portLocations.Distinct().Count()==portLocations.Length);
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
    }
}
