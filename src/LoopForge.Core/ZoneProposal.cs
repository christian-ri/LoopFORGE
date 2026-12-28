namespace LoopForge.Core;

public record ZoneRequest(double PerimeterWidthM,double PitchM,double CorridorWidthM,int Pairs);
public record ProposedZones(BuildingPlan Plan,string[] Unreachable,int Added);

// GEO-003, UFH-010. The proposal reserves transit space. Installation still requires
// a successful route for every actual loop in this and every other room.
public static class ZoneProposal
{
    static IEnumerable<PlanBox> Subtract(PlanBox a,PlanBox b)
    {
        if(a.Overlap(b)<1e-10){yield return a;yield break;}
        double l=Math.Max(a.X,b.X),t=Math.Max(a.Y,b.Y);
        double r=Math.Min(a.X+a.Width,b.X+b.Width),bottom=Math.Min(a.Y+a.Height,b.Y+b.Height);
        if(t>a.Y)yield return new(a.X,a.Y,a.Width,t-a.Y);
        if(bottom<a.Y+a.Height)yield return new(a.X,bottom,a.Width,a.Y+a.Height-bottom);
        if(l>a.X)yield return new(a.X,t,l-a.X,bottom-t);
        if(r<a.X+a.Width)yield return new(r,t,a.X+a.Width-r,bottom-t);
    }

    public static ProposedZones Create(FloorBuilding project,ZoneRequest request)
    {
        var plan=project.Plan??throw new InvalidDataException("Wände und Türen erfassen.");
        BuildingFloor.Check(project);
        if(EnvelopeReview.Inspect(project).Length!=0)
            throw new InvalidDataException("Offene oder mehrdeutige Raumgrenzen vor dem Zonenvorschlag prüfen.");
        if(request.PerimeterWidthM is not (>=.1 and <=100) ||request.CorridorWidthM is not (>=.1 and <=100)||
            request.PitchM is not (>=.12 and <=.35)||request.Pairs is <1 or >60||
            request.Pairs>project.Installation?.OutletPairs || request.Pairs>project.Equipment?.FloorHeader.Outlets)throw new InvalidDataException("Zonenbreiten, Raster und Verteilerplätze prüfen.");
        var zones=plan.Zones.ToList();
        var occupied=zones.SelectMany(z=>z.ProtectedRegions).ToList();
        var skipped=new List<string>();

        void Add(PlanBox box,FloorZoneKind kind,string? id=null)
        {
            var pieces=new List<PlanBox>{box};
            foreach(var prior in occupied)
            {
                if(pieces.Count==0)return;
                pieces=pieces.SelectMany(p=>Subtract(p,prior)).Where(p=>p.Width>=.1&&p.Height>=.1).ToList();
            }
            foreach(var piece in pieces)
            {
                if(zones.Count==150)throw new InvalidDataException("Zu viele Zonen. Kleineren Bereich wählen.");
                string key;
                do key="AUTO-"+Guid.NewGuid().ToString("N")[..12];
                while(zones.Any(z=>z.Id==key));
                zones.Add(new(key,kind,piece,id,kind==FloorZoneKind.Perimeter?request.PitchM:null));
                occupied.Add(piece);
            }
        }
        var rooms=project.Rooms.Where(r=>r.Heating is not {FloorShare:0}).OrderByDescending(r=>r.FloorAreaM2).ToArray();
        if(rooms.Length==0)throw new InvalidDataException("Keine Räume mit Fußbodenheizung.");
        if(!zones.Any(z=>z.Kind==FloorZoneKind.Corridor))
        {
            double grid=LeadRouting.GridM,half=request.CorridorWidthM/2;
            var origin=new Point(Math.Round(project.Manifold.X/grid)*grid,Math.Round(project.Manifold.Y/grid)*grid);
            var seed=new PlanBox(origin.X-grid,origin.Y-half,(2*request.Pairs+1)*grid,2*half);
            if(occupied.Any(b=>b.Overlap(seed)>1e-9))throw new InvalidDataException("Verteilerbereich überschneidet eine vorhandene Zone.");
            Add(seed,FloorZoneKind.Corridor);
            var probe=new LeadRouting(project with {Plan=plan with {Zones=[..zones]}},true);
            foreach(var room in rooms)
            {
                var panels=BuildingGeometry.HeatingPieces(project,room).OrderByDescending(p=>p.Area.Area).Take(4);
                LeadRouting.Pair? path=null;
                foreach(var panel in panels)
                {
                    var mid=panel.Area.Center;
                    var q=new Point(Math.Round(mid.X/grid)*grid,Math.Round(mid.Y/grid)*grid);
                    if(panel.Area.Width<3*grid||panel.Area.Height<3*grid)continue;
                    path=probe.TryPair(room,q,q with {X=q.X+grid*2});
                    if(path!=null)break;
                }
                if(path==null){skipped.Add(room.Name);continue;}
                bool Inside(Point p)=>room.Contour!=null?RoomContour.Contains(room.Contour,p):
                    room.Outline.Any(b=>p.X>=b.X&&p.Y>=b.Y&&p.X<=b.X+b.Width&&p.Y<=b.Y+b.Height);
                // Keep the room's own interior free. The final placement will route each individual tail.
                foreach(var line in new[]{path.Supply,path.Return})
                foreach(var (a,b) in line.Zip(line.Skip(1)))
                {
                    if(Inside(a))break;
                    var end=b;
                    if(Inside(b))
                    {
                        double lo=0,hi=1;
                        Point At(double k)=>new(a.X+(b.X-a.X)*k,a.Y+(b.Y-a.Y)*k);
                        for(int i=0;i<32;i++)
                        {
                            double k=(lo+hi)/2;
                            if(Inside(At(k)))hi=k;else lo=k;
                        }
                        end=At(hi);
                    }
                    Add(new(Math.Min(a.X,end.X)-half,Math.Min(a.Y,end.Y)-half,
                        Math.Abs(a.X-end.X)+2*half,Math.Abs(a.Y-end.Y)+2*half),FloorZoneKind.Corridor);
                    if(end!=b)break;
                }
                if(!Inside(origin))path.Reserve();
            }
            if(skipped.Count==rooms.Length)throw new InvalidDataException("Kein erreichbarer Raum. Verteiler im Gebäude platzieren, Türen und Sperrzonen prüfen.");
        }
        foreach(var room in rooms)
        {
            var pieces=BuildingGeometry.HeatingPieces(project,room);
            foreach(var wall in plan.Walls.Where(w=>w.RoomId==room.Id&&w.AdjacentId==null&&w.Unheated==null&&
                plan.WallTypes.Single(t=>t.Id==w.TypeId).Category==WallCategory.Exterior))
            {
                double d=request.PerimeterWidthM+(wall.FromContour?plan.WallDepth(wall)/2:0);
                if(wall.Start.X!=wall.End.X&&wall.Start.Y!=wall.End.Y)continue;
                double x=Math.Min(wall.Start.X,wall.End.X)-d,y=Math.Min(wall.Start.Y,wall.End.Y)-d;
                double x1=Math.Max(wall.Start.X,wall.End.X)+d,y1=Math.Max(wall.Start.Y,wall.End.Y)+d;
                foreach(var area in pieces.Select(p=>p.Area))
                {
                    double l=Math.Max(x,area.X),t=Math.Max(y,area.Y);
                    double w=Math.Min(x1,area.X+area.Width)-l,h=Math.Min(y1,area.Y+area.Height)-t;
                    if(w>=.1&&h>=.1)Add(new(l,t,w,h),FloorZoneKind.Perimeter,room.Id);
                }
            }
        }
        var result=plan with {Zones=[..zones],OutletPairs=request.Pairs};
        BuildingFloor.Check(project with {Plan=result});
        return new(result,[..skipped],zones.Count-plan.Zones.Length);
    }
}
