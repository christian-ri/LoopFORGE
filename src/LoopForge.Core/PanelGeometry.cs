namespace LoopForge.Core;

// GEO-002/003. Use the inner envelope of each trapezoid. Uncovered triangles
// stay in the room load and never contribute installed area.
public static class PanelGeometry
{
    // Segment / closed rectangle clipping. A tangency consumes the clearance.
    public static bool Intersects(PlanBox box,Point a,Point b,double marginM)
    {
        if(!double.IsFinite(marginM)||marginM<0)throw new InvalidDataException("Invalid footprint margin.");
        double lo=0,hi=1;
        bool Clip(double x,double step,double start,double end)
        {
            if(step==0)return x>=start&&x<=end;
            double first=(start-x)/step,last=(end-x)/step;
            lo=Math.Max(lo,Math.Min(first,last));
            hi=Math.Min(hi,Math.Max(first,last));
            return lo<=hi;
        }
        return Clip(a.X,b.X-a.X,box.X-marginM,box.X+box.Width+marginM)&&
            Clip(a.Y,b.Y-a.Y,box.Y-marginM,box.Y+box.Height+marginM);
    }

    public static PlanBox[] Inscribe(Point[] contour,double stripM)
    {
        if(!Validation.Positive(stripM))throw new InvalidDataException("Invalid strip width.");
        var loop=RoomContour.Create(contour);
        var edges=RoomContour.Edges(loop).ToArray();
        var rows=loop.Select(p=>p.Y).Distinct().Order().ToArray();
        var result=new List<PlanBox>();
        foreach(var (bottom,top) in rows.Zip(rows.Skip(1)))
        {
            double mid=(bottom+top)/2;
            var cuts=edges.Where(e=>(e.Start.Y>mid)!=(e.End.Y>mid))
                .Select(e=>(Func<double,double>)(y=>e.Start.X+(y-e.Start.Y)*(e.End.X-e.Start.X)/(e.End.Y-e.Start.Y)))
                .OrderBy(f=>f(mid)).ToArray();
            for(int i=0;i<cuts.Length;i+=2)
            {
                var left=cuts[i];var right=cuts[i+1];
                double count=left(top)==left(bottom)&&right(top)==right(bottom)?1:Math.Ceiling((top-bottom)/stripM);
                if(count>200)throw new InvalidDataException("Too many contour strips.");
                for(int j=0;j<count;j++)
                {
                    double y=bottom+j*(top-bottom)/count,z=bottom+(j+1)*(top-bottom)/count;
                    double x=Math.Max(left(y),left(z)),w=Math.Min(right(y),right(z))-x;
                    if(w>1e-8)result.Add(new(x,y,w,z-y));
                    if(result.Count>200)throw new InvalidDataException("Too many contour pieces.");
                }
            }
        }
        return [..result];
    }

    // Square end caps and overlapping boxes conservatively enclose the entire wall.
    internal static IEnumerable<FloorZone> Footprint(BuildingPlan plan,PlanWall wall,string room,double stripM)
    {
        double radius=plan.WallDepth(wall)/2;
        double dx=wall.End.X-wall.Start.X,dy=wall.End.Y-wall.Start.Y;
        int n=dx==0||dy==0?1:(int)Math.Ceiling(Math.Max(Math.Abs(dx),Math.Abs(dy))/stripM);
        if(n>200)throw new InvalidDataException("Too many wall strips.");
        for(int i=0;i<n;i++)
            yield return new(wall.Id,FloorZoneKind.Exclusion,new(
                wall.Start.X+Math.Min(i*dx,(i+1)*dx)/n-radius,
                wall.Start.Y+Math.Min(i*dy,(i+1)*dy)/n-radius,
                Math.Abs(dx)/n+2*radius,Math.Abs(dy)/n+2*radius),room);
    }

    // Join only complete matching sides with the same pitch constraint.
    internal static PlanPiece[] Merge(List<PlanPiece> pieces)
    {
        for(int i=0;i<pieces.Count;i++)
        for(int j=i+1;j<pieces.Count;j++)
        {
            var a=pieces[i].Area;var b=pieces[j].Area;
            if(pieces[i].MaxPitchM!=pieces[j].MaxPitchM)continue;
            double x=Math.Min(a.X,b.X),y=Math.Min(a.Y,b.Y);
            double w=Math.Max(a.X+a.Width,b.X+b.Width)-x,h=Math.Max(a.Y+a.Height,b.Y+b.Height)-y;
            if(Math.Abs(a.Area+b.Area-w*h)>1e-10 || a.Overlap(b)>0.0000000001)continue;
            pieces[i]=pieces[i] with {Area=new(x,y,w,h)};
            pieces.RemoveAt(j);j=i;
        }
        return [..pieces];
    }

    public static Point[] Circle(Point centre,double radiusM,double sagittaM,bool outside)
    {
        if(!Validation.Positive(radiusM)||!Validation.Positive(sagittaM)||sagittaM>=radiusM)
            throw new InvalidDataException("Invalid curve tolerance.");
        double count=Math.Ceiling(Math.PI/Math.Acos(outside?radiusM/(radiusM+sagittaM):1-sagittaM/radiusM));
        if(!(count<=100))throw new InvalidDataException("Curve exceeds contour vertex budget.");
        int n=Math.Max(3,(int)count);
        double radius=outside?radiusM/Math.Cos(Math.PI/n):radiusM;
        return RoomContour.Create(Enumerable.Range(0,n).Select(i=>new Point(
            centre.X+radius*Math.Cos(2*Math.PI*i/n),centre.Y+radius*Math.Sin(2*Math.PI*i/n))));
    }
}
