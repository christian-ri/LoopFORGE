namespace LoopForge.Core;

// Reservation is shared by the distributor: a loop is admitted only after both leads find free lanes.
internal sealed class LeadRouting
{
    internal const double GridM=.04;
    readonly double Buffer;
    const int SearchLimit=60000;
    readonly FloorBuilding building;
    readonly PlanBox[] corridors;
    readonly bool exploring;
    readonly BuildingPlan plan;
    readonly HashSet<Cell> reserved=[];
    readonly Dictionary<string,Dictionary<Cell,bool>> masks=[];
    readonly Dictionary<string,Dictionary<Cell,int>> components=[];
    readonly List<Point[]> installed=[];
    PlanBox[] protectedFields=[];
    double Separation=>.026+Math.Max(0,building.CoilSize.OuterM-.016);

    // GEO-005. A far strip must not take its shortcut across a neighbouring coil.
    // Keep the coil envelope plus the same centreline separation used between leads.
    public void ProtectOtherFields(FloorRoom room,PlanPiece[] fields,PlanBox target,double clearance)
    {
        if(fields.Length<2||!fields.Any(f=>f.MaxPitchM.HasValue))
        {
            protectedFields=[];
            return;
        }
        masks.Remove(room.Id);
        components.Remove(room.Id);
        double inset=clearance+building.CoilSize.OuterM/2-Separation;
        protectedFields=fields.Select(f=>f.Area).Where(b=>b.Overlap(target)<=1e-9 &&
            b.Width>2*inset&&b.Height>2*inset).Select(b=>new PlanBox(
                b.X+inset,b.Y+inset,b.Width-2*inset,b.Height-2*inset)).ToArray();
    }
    int Capacity=>Math.Min(building.Equipment?.FloorHeader.Outlets??60,Math.Min(building.Installation?.OutletPairs??60,plan.OutletPairs??60));
    public bool Full=>installed.Count>=2*Capacity;

    readonly record struct Cell(int X,int Y);
    readonly record struct Step(Cell At,int Direction);
    internal sealed record Pair(Point[] Supply,Point[] Return,Action Reserve);
    static readonly (int X,int Y)[] directions=[(1,0),(0,1),(-1,0),(0,-1)];

    public LeadRouting(FloorBuilding building,bool explore=false)
    {
        this.building=building;
        Buffer=.018+Math.Max(0,building.CoilSize.OuterM-.016)/2;
        exploring=explore;
        plan=building.Plan!;
        corridors=plan.Zones.Where(z=>z.Kind==FloorZoneKind.Corridor).SelectMany(z=>z.Regions).ToArray();
    }
    static Point At(Cell a)=>new(a.X*GridM,a.Y*GridM);
    static Cell Near(Point a)=>new((int)Math.Round(a.X/GridM),(int)Math.Round(a.Y/GridM));
    static int Manhattan(Cell a,Cell b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y);
    static bool In(PlanBox b,Point p,double margin)=>
        p.X>=b.X+margin && p.X<=b.X+b.Width-margin && p.Y>=b.Y+margin && p.Y<=b.Y+b.Height-margin;

    bool Separated(Point[] lhs,Point[] rhs)
    {
        static double Cross(Point a,Point b,Point p)=>(b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
        static double DistanceTo(Point a,Point b,Point p)
        {
            double dx=b.X-a.X,dy=b.Y-a.Y;
            double t=Math.Clamp(((p.X-a.X)*dx+(p.Y-a.Y)*dy)/(dx*dx+dy*dy),0,1);
            return BuildingGeometry.Distance(p,new(a.X+t*dx,a.Y+t*dy));
        }
        double separation=Separation;
        foreach(var (a,b) in lhs.Zip(lhs.Skip(1)))
        foreach(var (c,d) in rhs.Zip(rhs.Skip(1)))
        {
            if(Math.Max(a.X,b.X)+separation<Math.Min(c.X,d.X) || Math.Max(c.X,d.X)+separation<Math.Min(a.X,b.X) ||
               Math.Max(a.Y,b.Y)+separation<Math.Min(c.Y,d.Y) || Math.Max(c.Y,d.Y)+separation<Math.Min(a.Y,b.Y))continue;
            if(Cross(a,b,c)*Cross(a,b,d)<0 && Cross(c,d,a)*Cross(c,d,b)<0)return false;
            if(DistanceTo(a,b,c)<separation || DistanceTo(a,b,d)<separation ||
               DistanceTo(c,d,a)<separation || DistanceTo(c,d,b)<separation)return false;
        }
        return true;
    }

    public Pair? TryPair(FloorRoom room,Point supply,Point ret)
    {
        var usable=exploring
            ?building.Rooms.SelectMany(r=>r.Outline.Length==0&&r.Contour!=null?
                PanelGeometry.Inscribe(r.Contour,building.PitchM.Min()*4):r.Outline).ToArray()
            :corridors.Concat(room.Contour!=null?[]:room.Outline).ToArray();
        var blocked=plan.Zones.Where(z=>exploring?z.Kind!=FloorZoneKind.Corridor:
            z.Kind==FloorZoneKind.Exclusion).SelectMany(z=>z.ProtectedRegions).ToArray();
        var walls=plan.Walls.Where(w=>w.Form!=WallForm.OpenBoundary).Select(w=>(Wall:w,Depth:plan.WallDepth(w)/2,
            Length:BuildingGeometry.Distance(w.Start,w.End),
            Doors:plan.Openings.Where(o=>o.WallId==w.Id && o.Kind is OpeningKind.Door or OpeningKind.Passage).ToArray())).ToArray();
        // The grid prunes impossible paths. Check the continuous segments, including
        // off-grid terminals, in each obstacle's own coordinates before reservation.
        bool Clear(Point[] path)
        {
            foreach(var (a,b) in path.Zip(path.Skip(1)))
            {
                if(blocked.Any(box=>PanelGeometry.Intersects(box,a,b,Buffer))||
                    protectedFields.Any(box=>PanelGeometry.Intersects(box,a,b,0)))return false;
                foreach(var (w,depth,length,doors) in walls)
                {
                    if(Math.Max(a.X,b.X)<Math.Min(w.Start.X,w.End.X)-depth-2*Buffer ||
                       Math.Min(a.X,b.X)>Math.Max(w.Start.X,w.End.X)+depth+2*Buffer ||
                       Math.Max(a.Y,b.Y)<Math.Min(w.Start.Y,w.End.Y)-depth-2*Buffer ||
                       Math.Min(a.Y,b.Y)>Math.Max(w.Start.Y,w.End.Y)+depth+2*Buffer)continue;
                    double x=(w.End.X-w.Start.X)/length,y=(w.End.Y-w.Start.Y)/length;
                    Point Local(Point p)=>new((p.X-w.Start.X)*x+(p.Y-w.Start.Y)*y,
                        (p.Y-w.Start.Y)*x-(p.X-w.Start.X)*y);
                    var u=Local(a);var v=Local(b);
                    double start=0;
                    bool Hits(double end)=>end>start&&PanelGeometry.Intersects(new(start,-depth,end-start,2*depth),u,v,Buffer);
                    foreach(var door in doors.OrderBy(d=>d.OffsetM))
                    {
                        if(Hits(door.OffsetM))return false;
                        start=door.OffsetM+door.WidthM;
                    }
                    if(Hits(length))return false;
                }
            }
            return true;
        }
        bool Allowed(Point p)
        {
            if(blocked.Any(b=>In(b,p,-Buffer))||protectedFields.Any(b=>In(b,p,0)))return false;
            bool allowed=!exploring && room.Contour is {} contour && RoomContour.Contains(contour,p) &&
                RoomContour.Edges(contour).All(e=>BuildingGeometry.Distance(p,RoomContour.Closest(p,e.Start,e.End))>=Buffer)
                || usable.Any(b=>In(b,p,Buffer)) ||
                usable.Any(b=>In(b,p,0)) &&
                directions.All(d=>usable.Any(b=>In(b,new(p.X+d.X*Buffer,p.Y+d.Y*Buffer),0)));
            bool portal=false;
            foreach(var (w,depth,length,doors) in walls)
            {
                if(p.X<Math.Min(w.Start.X,w.End.X)-depth-Buffer || p.X>Math.Max(w.Start.X,w.End.X)+depth+Buffer ||
                   p.Y<Math.Min(w.Start.Y,w.End.Y)-depth-Buffer || p.Y>Math.Max(w.Start.Y,w.End.Y)+depth+Buffer)continue;
                double x=(w.End.X-w.Start.X)/length,y=(w.End.Y-w.Start.Y)/length;
                double dx=p.X-w.Start.X,dy=p.Y-w.Start.Y;
                double cross=Math.Abs(dx*y-dy*x),along=dx*x+dy*y;
                if(cross>depth+Buffer || along< -Buffer || along>length+Buffer)continue;
                if(!doors.Any(d=>along>d.OffsetM+Buffer&&along<d.OffsetM+d.WidthM-Buffer))return false;
                portal=true;
            }
            return allowed || portal;
        }
        if(!masks.TryGetValue(room.Id,out var mask))
        {mask=[];masks.Add(room.Id,mask);}
        bool AllowedHalf(Cell c)
        {
            if(!mask.TryGetValue(c,out bool known))
            {known=Allowed(new(c.X*GridM/2,c.Y*GridM/2));mask.Add(c,known);}
            return known;
        }
        bool AllowedCell(Cell c)=>AllowedHalf(new(c.X*2,c.Y*2));
        // Ports form an editable distributor comb whose origin is placed by the user.
        var manifold=Near(building.Manifold);
        Cell s=Near(supply),r=Near(ret);
        bool ClearTail(Point actual,Cell grid)=>Allowed(actual)&&Allowed(At(grid))&&
            Allowed(new((actual.X+At(grid).X)/2,(actual.Y+At(grid).Y)/2));
        if(!ClearTail(supply,s)||!ClearTail(ret,r)||s==r)return null;
        List<Cell>? Find(Cell source,Cell target,HashSet<Cell> other)
        {
            if(reserved.Contains(source)||reserved.Contains(target)||other.Contains(source)||other.Contains(target))return null;
            var queue=new PriorityQueue<Step,(int Cost,int Remaining)>();
            var start=new Step(source,4);
            var prior=new Dictionary<Cell,Cell>();
            var cost=new Dictionary<Cell,int>{{source,0}};
            queue.Enqueue(start,(Manhattan(source,target)*10,0));
            int steps=0;
            while(queue.TryDequeue(out var here,out var priority) && ++steps<SearchLimit)
            {
                if(priority.Cost!=cost[here.At]+Manhattan(here.At,target)*10)continue;
                if(here.At==target)
                {
                    var path=new List<Cell>{target};
                    while(prior.TryGetValue(path[^1],out var parent))path.Add(parent);
                    path.Reverse();return path;
                }
                for(int direction=0;direction<4;direction++)
                {
                    if(here.Direction!=4 && direction==(here.Direction+2)%4)continue;
                    var (dx,dy)=directions[direction];
                    var cell=new Cell(here.At.X+dx,here.At.Y+dy);
                    if(reserved.Contains(cell)||other.Contains(cell)||!AllowedCell(cell))continue;
                    if(!AllowedHalf(new(here.At.X+cell.X,here.At.Y+cell.Y)))continue;
                    var next=new Step(cell,direction);
                    int candidate=cost[here.At]+10+(here.Direction==direction||here.Direction==4?0:7);
                    if(cost.TryGetValue(cell,out var former)&&former<=candidate)continue;
                    cost[cell]=candidate;prior[cell]=here.At;queue.Enqueue(next,(candidate+Manhattan(cell,target)*10,Manhattan(cell,target)));
                }
            }
            return null;
        }
        List<Cell>? inlet=null,outlet=null;
        // Filter unreachable components before the more expensive direction-aware search.
        if(!components.TryGetValue(room.Id,out var regions))
        {regions=[];components.Add(room.Id,regions);}
        int Component(Cell start)
        {
            if(regions.TryGetValue(start,out int known))return known;
            if(reserved.Contains(start)||!AllowedCell(start))return -1;
            var queue=new Queue<Cell>();queue.Enqueue(start);
            int index=regions.Count+1;
            int visited=0;
            regions.Add(start,index);
            while(queue.TryDequeue(out var a))
            {
                if(++visited>SearchLimit){regions.Clear();return 0;}
                foreach(var (dx,dy) in directions)
                {
                    var b=new Cell(a.X+dx,a.Y+dy);
                    if(reserved.Contains(b)||regions.ContainsKey(b)||!AllowedCell(b)||
                        !AllowedHalf(new(a.X+b.X,a.Y+b.Y)))continue;
                    regions.Add(b,index);queue.Enqueue(b);
                }
            }
            return index;
        }
        int destination=Component(s);
        if(destination<0||destination>0&&Component(r)!=destination)return null;
        var ports=Enumerable.Range(0,Capacity).Select(i=>new Cell(manifold.X+i*2,manifold.Y))
            .TakeWhile(c=>corridors.Any(b=>In(b,At(c),Buffer)&&In(b,At(new(c.X+1,c.Y)),Buffer)))
            .Where(c=>!reserved.Contains(c)&&!reserved.Contains(new(c.X+1,c.Y)) &&
                AllowedCell(c)&&AllowedCell(new(c.X+1,c.Y)))
            .OrderBy(c=>Math.Abs(c.X-(s.X+r.X)/2.0)).Take(4).ToArray();
        foreach(var port in ports)
        {
            var next=new Cell(port.X+1,port.Y);
            if(destination>0&&Component(port)!=destination)continue;
            int lower=Manhattan(port,s)+Manhattan(next,r)+2;
            void Consider(List<Cell>? first,List<Cell>? second)
            {
                if(first==null||second==null || inlet!=null&&outlet!=null&&first.Count+second.Count>=inlet.Count+outlet.Count)return;
                var lead=Simplify(first,supply);var back=Simplify(second,ret);
                if(!Clear(lead)||!Clear(back)||!Separated(lead,back)||installed.Any(l=>!Separated(l,lead)||!Separated(l,back)))return;
                inlet=first;outlet=second;
            }
            foreach(bool swapped in new[]{false,true})
            {
                Cell left=swapped?next:port,right=swapped?port:next;
                var first=Find(left,s,[right,r]);
                Consider(first,first==null?null:Find(right,r,[..first]));
                if(inlet!=null&&outlet!=null&&inlet.Count+outlet.Count<=lower+2)break;
                var second=Find(right,r,[left,s]);
                Consider(second==null?null:Find(left,s,[..second]),second);
                if(inlet!=null&&outlet!=null&&inlet.Count+outlet.Count<=lower+2)break;
            }
            if(inlet!=null&&outlet!=null)break;
        }
        if(inlet==null||outlet==null)return null;
        static Point[] Simplify(List<Cell> path,Point tip)
        {
            var points=new List<Point>{At(path[0])};
            for(int i=1;i<path.Count-1;i++)
                if(path[i-1].X!=path[i+1].X && path[i-1].Y!=path[i+1].Y)points.Add(At(path[i]));
            var end=At(path[^1]);
            if(end!=points[^1])points.Add(end);
            if(tip!=end)points.Add(tip);
            return [..points];
        }
        var supplyLine=Simplify(inlet,supply);
        var returnLine=Simplify(outlet,ret);
        if(!Separated(supplyLine,returnLine) || installed.Any(line=>!Separated(line,supplyLine)||!Separated(line,returnLine)))
            return null;
        return new(supplyLine,returnLine,()=>{
            reserved.UnionWith(inlet);reserved.UnionWith(outlet);
            components.Clear();
            installed.Add(supplyLine);installed.Add(returnLine);
        });
    }
}
