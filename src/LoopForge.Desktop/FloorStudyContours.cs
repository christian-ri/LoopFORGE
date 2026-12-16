using LoopForge.Core;

namespace LoopForge.Desktop;

internal sealed partial class Workspace
{
    internal sealed partial class FloorStudyWindow
    {
        readonly List<Point> contourPoints=[];
        string? openingWall;
        bool snap=true;
        int geometryMode;

        bool IsPolygonTool => draw is "room" or "reshape" or "panel" or "perimeter" or "corridor" or "exclusion";

        async Task FinishSketch()
        {
            if(draw is "room" or "reshape"){CloseContour();return;}
            if(draw is not ("panel" or "perimeter" or "corridor" or "exclusion"))return;
            await CreateZone(draw,RoomContour.Create(contourPoints));
        }

        void CancelDrawing()
        {
            first=null;draw=null;openingWall=null;contourPoints.Clear();
        }

        void CloseContour()
        {
            if(draw is not ("room" or "reshape"))return;
            var loop=RoomContour.Create(contourPoints);
            var panels=RoomContour.Panels(loop);
            FloorRoom? old=draw=="reshape"?Room:null;
            int number=1;
            while(model.Rooms.Any(r=>r.Name==$"Raum {number}"))number++;
            var next=old==null
                ?new FloorRoom(NewId("R",model.Rooms.Select(r=>r.Id)),$"Raum {number}",panels,panels,[],
                    20,ActiveLevel.HeightM,.5,"Fliese",.015,29,loop[0]){InheritStoreyHeight=true,Contour=loop}
                :old with {Contour=loop,Outline=panels,
                    HeatingAreas=old.HeatingAreas.SequenceEqual(old.Outline)?panels:old.HeatingAreas};
            if(model.Rooms.Any(r=>r.Id!=next.Id && RoomContour.Overlaps(r,next)))
                throw new InvalidDataException("Die Kontur überlappt einen vorhandenen Raum.");
            var changed=model with {Rooms=[..model.Rooms.Where(r=>r.Id!=next.Id),next]};
            changed=changed with {Plan=RoomWalls.Rebuild(changed)};
            BuildingFloor.Preview(changed);
            CancelDrawing();
            roomId=next.Id;activeWall=null;
            Change(changed);
        }

        async Task DrawAt(Point point,string? wallId)
        {
            if(draw is not ("window" or "door" or "passage"))
            {
                await PlanClick(point);return;
            }
            if(wallId==null || openingWall!=null && openingWall!=wallId)
            {
                SetNote("Öffnung auf eine Wand setzen. Für beide Kanten dieselbe Wand verwenden.",true);return;
            }
            if(first is not {} start)
            {
                first=point;openingWall=wallId;note="Zweite Kante auf der markierten Wand wählen.";Rebuild();return;
            }
            var kind=draw switch {"door"=>OpeningKind.Door,"passage"=>OpeningKind.Passage,_=>OpeningKind.Window};
            var host=PlanData.Walls.Single(w=>w.Id==wallId);
            await CreateOpening(host,start,point,kind);
            CancelDrawing();Rebuild();
        }
    }
}
