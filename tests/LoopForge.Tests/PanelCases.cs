using LoopForge.Core;

namespace LoopForge.Tests;

internal static partial class Program
{
    static void PanelCases(Action<string,Action> Test)
    {
        Test("GEO-003 Trapezoid loses three triangles and a round void keeps its full radius",()=>{
            Point[] trapezoid=[new(0,0),new(4,0),new(3,3),new(0,3)];
            var panels=PanelGeometry.Inscribe(trapezoid,1);
            // 10.5 m² less three triangles of area (1/3)*1/2.
            Near(panels.Sum(p=>p.Area),10,1e-9);
            Check(panels.SelectMany(RoomContour.Rectangle).All(p=>RoomContour.Contains(trapezoid,p)));
            var centre=new Point(2,2);
            var column=PanelGeometry.Circle(centre,.25,.002,true);
            foreach(var (a,b) in RoomContour.Edges(column))
            {
                Near(BuildingGeometry.Distance(centre,RoomContour.Closest(centre,a,b)),.25,1e-10);
                Check(BuildingGeometry.Distance(centre,a)<=.252);
            }
        });
        Test("GEO-003 A protected opening excludes adjacent rooms and the entire swept segment",()=>{
            var a=new PlanBox(0,0,3,3);var b=new PlanBox(3,0,3,3);
            FloorRoom Room(string id,PlanBox box)=>new(id,id,[box],[box],[],20,3,.5,"Tile",.01,29,box.Center);
            var project=BuildingFloor.Empty("Study") with {Rooms=[Room("A",a),Room("B",b)]};
            var hole=new FloorZone("S",FloorZoneKind.Exclusion,new(2,1,1,1),"A")
                {Obstacle=ObstacleKind.FloorOpening,SetbackM=.25};
            var plan=BuildingGeometry.FromLegacy(project) with {Zones=[hole]};
            var input=project with {Plan=plan};
            var bytes=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(input,LoopForge.Application.Engine.Json);
            input=LoopForge.Application.Engine.Parse<FloorBuilding>(bytes);
            Check(input.Plan!.Zones.Single()==hole);
            BuildingFloor.Preview(input);
            // The protected 1.5 m square spans 1.25 m in A and 0.25 m in B.
            Near(BuildingGeometry.HeatingPieces(input,input.Rooms[0]).Sum(p=>p.Area.Area),9-1.25*1.5,1e-10);
            Near(BuildingGeometry.HeatingPieces(input,input.Rooms[1]).Sum(p=>p.Area.Area),9-.25*1.5,1e-10);
            Check(PanelGeometry.Intersects(hole.Area,new(0,1.5),new(10,1.5),0));
            Check(PanelGeometry.Intersects(hole.Area,new(1,1.75),new(2,.75),.125));
            Check(!PanelGeometry.Intersects(hole.Area,new(1,1.75),new(2,.75),.124));
            Check(!PanelGeometry.Intersects(hole.Area,new(1,1),new(1,2),0));
            try{BuildingFloor.Preview(project with {Plan=plan with {Zones=[hole with {SetbackM=-.1}]}});throw new Exception("Invalid setback");}
            catch(InvalidDataException){}
        });
        Test("GEO-003 Partial partition splits the usable area by its measured depth",()=>{
            var room=FloorRoom.Sketch("R","Room",RoomContour.Rectangle(new(0,0,6,4)),3,false);
            var building=BuildingFloor.Empty("Fixture") with {Rooms=[room]};
            var wall=new PlanWall("P","T","R",null,new(3,1),new(3,3)){Form=WallForm.Partition};
            var type=new WallType("T",WallCategory.Interior,building.Wall){SourceDepthM=.2};
            var pieces=BuildingGeometry.HeatingPieces(building with {Plan=new([type],[wall],[],[])},room);
            Near(pieces.Sum(p=>p.Area.Area),24-.2*2.2,1e-10);
            Check(pieces.All(p=>p.Area.Overlap(new(2.9,.9,.2,2.2))<1e-10));
        });
        Test("UFH-010 Auto zones preserve exclusion and a door controls access to the second room",()=>{
            FloorRoom Room(string id,double x)=>FloorRoom.Sketch(id,id,RoomContour.Rectangle(new(x,0,4,4)),3,false);
            var input=BuildingFloor.Empty("Study") with {Rooms=[Room("A",0),Room("B",4)],Manifold=new(1,1)};
            var plan=RoomWalls.Rebuild(input);
            var wall=plan.Walls.Single(w=>w.AdjacentId!=null);
            var hole=new FloorZone("Hole",FloorZoneKind.Exclusion,new(.3,.3,.2,.3),"A");
            input=input with {Plan=plan with {Zones=[hole]}};
            var request=new ZoneRequest(.5,.15,.4,4);
            var closed=ZoneProposal.Create(input,request);
            Check(closed.Unreachable.SequenceEqual(new[]{"B"}));
            var open=ZoneProposal.Create(input with {Plan=input.Plan with {
                Openings=[new("Door",wall.Id,OpeningKind.Door,1.5,1,2,1)]}},request);
            Check(open.Unreachable.Length==0&&open.Plan.Zones.First()==hole&&open.Plan.OutletPairs==4,string.Join(",",open.Unreachable));
            Check(open.Plan.Zones.Any(z=>z.Kind==FloorZoneKind.Perimeter)&&open.Plan.Zones.Any(z=>z.Kind==FloorZoneKind.Corridor));
            foreach(var (a,i) in open.Plan.Zones.Select((z,i)=>(z,i)))
                foreach(var b in open.Plan.Zones.Skip(i+1))Near(a.Area.Overlap(b.Area),0,1e-8);
        });
        Test("GEO-005 A 150 mm pitch accepts 75 mm turns and rejects larger minimum radii",()=>{
            var limits=new InstallationLimits(1,.01,.5,[.15],"synthetic fixture"){CoilBendRadiusM=.075,PanelClearanceM=.10};
            var input=Read<FloorBuilding>("bungalow.floor") with {Installation=limits};
            var allowed=BuildingFloor.Calculate(input).Rooms.SelectMany(r=>r.Runs).Single();
            var arcs=allowed.Coil.Segments.Where(s=>s.RadiusM>0).ToArray();
            Check(arcs.Length>0);
            foreach(var arc in arcs)Near(arc.RadiusM,.075,1e-10);
            var panel=allowed.Panel;
            foreach(var s in allowed.Coil.Segments)
                foreach(var p in new[]{s.Start,s.At(.5),s.End})
                    Check(p.X>=panel.X+.108-1e-10&&p.Y>=panel.Y+.108-1e-10&&
                        p.X<=panel.X+panel.Width-.108+1e-10&&p.Y<=panel.Y+panel.Height-.108+1e-10);
            var blocked=BuildingFloor.Calculate(input with {Installation=limits with {CoilBendRadiusM=.076}});
            Check(!blocked.Rooms.Any(r=>r.Runs.Length>0));
        });
        Test("UFH-010 Outlet capacity is shared by the entire storey",()=>{
            var sample=Read<FloorBuilding>("bungalow.floor") with {
                Installation=new(1,.01,.5,[.15],"synthetic fixture")};
            var plan=BuildingFloor.Calculate(sample);
            Check(plan.Rooms.Sum(r=>r.Runs.Length)<=1 && plan.Rooms.Any(r=>r.UnroutedM2>0));
            try{BuildingFloor.Calculate(sample with {LeadDepthM=.6});throw new Exception("Invalid depth accepted");}
            catch(InvalidDataException){}
        });
    }
}
