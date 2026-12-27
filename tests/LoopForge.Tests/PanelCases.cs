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
        Test("GEO-003 Partial partition splits the usable area by its measured depth",()=>{
            var room=FloorRoom.Sketch("R","Room",RoomContour.Rectangle(new(0,0,6,4)),3,false);
            var building=BuildingFloor.Empty("Fixture") with {Rooms=[room]};
            var wall=new PlanWall("P","T","R",null,new(3,1),new(3,3)){Form=WallForm.Partition};
            var type=new WallType("T",WallCategory.Interior,building.Wall){SourceDepthM=.2};
            var pieces=BuildingGeometry.HeatingPieces(building with {Plan=new([type],[wall],[],[])},room);
            Near(pieces.Sum(p=>p.Area.Area),24-.2*2.2,1e-10);
            Check(pieces.All(p=>p.Area.Overlap(new(2.9,.9,.2,2.2))<1e-10));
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
