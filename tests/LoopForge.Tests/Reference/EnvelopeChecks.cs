using LoopForge.Application;
using LoopForge.Core;
using System.Text.Json;
using EntryPoint = LoopForge.Application.Engine;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void EnvelopeChecks(Action<string,Action> Test)
    {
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
    }
}
