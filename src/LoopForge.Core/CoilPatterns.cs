namespace LoopForge.Core;

public enum CoilPattern { Meander, DoubleMeander, Bifilar, Hybrid }
public record PatternSpec(CoilPattern Pattern,double QuarterTurnK,double HalfTurnK,string Reference)
{
    internal void Validate()
    {
        if(!Enum.IsDefined(Pattern)||QuarterTurnK<0||HalfTurnK<0||!double.IsFinite(QuarterTurnK+HalfTurnK)||
            string.IsNullOrWhiteSpace(Reference))throw new InvalidDataException("Bogenverluste und Quelle prüfen.");
    }
}

// GEO-003/004/006, HYD-003. Round a simple path on a regular orthogonal lattice.
// Every corner is tangent at the half-pitch. Each lattice point is visited once.
public static class CoilPatterns
{
    readonly record struct Cell(int X,int Y);
    public static Circuit? Layout(FloorInput panel,double pitch,bool rotate,PatternSpec spec)
    {
        spec.Validate();
        if(!Validation.Positive(pitch)||pitch<panel.MinSpacingM||pitch>panel.MaxSpacingM||
            pitch<2*panel.MinBendRadiusM||pitch<panel.OuterDiameterM)return null;
        string orientation=rotate?"vertical":"horizontal";
        if(spec.Pattern==CoilPattern.Meander)
        {
            var regular=Floor.Route(panel with {SpacingOptionsM=[pitch],BendK=spec.HalfTurnK},orientation).Preview;
            return regular==null?null:regular with {LocalLossK=regular.Segments.Count(s=>s.RadiusM>0)*spec.HalfTurnK};
        }
        double width=rotate?panel.HeightM:panel.WidthM,height=rotate?panel.WidthM:panel.HeightM;
        double margin=panel.WallClearanceM+panel.OuterDiameterM/2;
        var segments=Lattice(spec.Pattern,width,height,margin,pitch,rotate);
        if(segments==null)return null;
        double length=segments.Sum(s=>s.ArcLength());
        double k=segments.Where(s=>s.RadiusM>0).Sum(s=>s.Centre==null?spec.HalfTurnK:spec.QuarterTurnK);
        double flow=Hydraulics.DesignFlow(panel.Fluid,new(panel.LoadW,panel.DeltaK));
        double drop=Hydraulics.PipeLoss(panel.Fluid,new("coil","a","b",length,panel.BoreM,panel.RoughnessM,k),flow).DropPa;
        if(!Validation.Positive(drop)||drop>panel.MaxDropPa)return null;
        return new Circuit(spec.Pattern+"-"+orientation,pitch,length,drop,flow,segments){LocalLossK=k};
    }

    // GEO-004/006. The preview uses the same path without a synthetic hydraulic calculation.
    internal static Segment[]? Lattice(CoilPattern pattern,double width,double height,double margin,double pitch,bool rotate)
    {
        if(pattern==CoilPattern.Meander||!Enum.IsDefined(pattern))throw new ArgumentOutOfRangeException(nameof(pattern));
        int nx=1+(int)Math.Floor((width-2*margin)/pitch),ny=1+(int)Math.Floor((height-2*margin)/pitch);
        if(nx is <3 or >1000||ny is <3 or >1000||nx*ny>16000)return null;
        if(pattern==CoilPattern.DoubleMeander)
        {
            if(nx%2!=0)nx--;
            if(nx<4)return null;
        }
        else
        {
            if(nx%2!=0)nx--;
            if(Math.Min(nx,ny)<6)return null;
        }
        var route=new List<Cell>();
        var seen=new HashSet<Cell>();
        void Visit(int x,int y)
        {
            if(x<0||y<0||x>=nx||y>=ny||!seen.Add(new(x,y)))throw new InvalidDataException("Invalid coil lattice.");
            route.Add(new(x,y));
        }
        void Go(int x,int y)
        {
            if(route.Count==0){Visit(x,y);return;}
            var last=route[^1];
            if(x!=last.X&&y!=last.Y)throw new InvalidDataException("Diagonal coil leg.");
            int sx=Math.Sign(x-last.X),sy=Math.Sign(y-last.Y);
            while(last.X!=x||last.Y!=y)
            {
                last=new(last.X+sx,last.Y+sy);
                Visit(last.X,last.Y);
            }
        }
        void Ring(int x,int y,int w,int h)
        {
            int right=x+w-1,bottom=y+h-1;
            Go(x,y);Go(right,y);Go(right,bottom);
            if(Math.Min(w,h)<6||pattern==CoilPattern.Hybrid&&x>0)
            {
                // Even columns allow a path through every node with the exit adjacent to the inlet.
                for(int i=right-1;i>=x;i--)
                {
                    Go(i,route[^1].Y);
                    Go(i,(right-i)%2==1?y+1:bottom);
                }
                Go(x,y+1);
                return;
            }
            Go(x,bottom);Go(x,y+2);
            Ring(x+2,y+2,w-4,h-4);
            Go(x+1,y+3);Go(x+1,bottom-1);Go(right-1,bottom-1);
            Go(right-1,y+1);Go(x,y+1);
        }
        if(pattern==CoilPattern.DoubleMeander)
        {
            int left=nx/2-1;
            for(int j=0;j<ny;j++)
            {
                bool near=(ny-1-j)%2==0;
                Go(near?0:left,j);Go(near?left:0,j);
            }
            var back=route.Select(c=>new Cell(nx-1-c.X,c.Y)).Reverse().ToArray();
            foreach(var p in back)Visit(p.X,p.Y);
        }
        else Ring(0,0,nx,ny);
        if(route.Count!=nx*ny)throw new InvalidDataException("Incomplete lattice.");
        double offsetX=(width-(nx-1)*pitch)/2,offsetY=(height-(ny-1)*pitch)/2;
        Point At(Cell p)=>rotate?new(offsetY+p.Y*pitch,offsetX+p.X*pitch):new(offsetX+p.X*pitch,offsetY+p.Y*pitch);
        Point Mid(Point a,Point b)=>new((a.X+b.X)/2,(a.Y+b.Y)/2);
        var segments=new List<Segment>();
        Point cursor=At(route[0]);
        void Straight(Point end)
        {
            if(BuildingGeometry.Distance(cursor,end)>1e-9)segments.Add(new(cursor,end,0,false));
            cursor=end;
        }
        double radius=pitch/2;
        for(int i=1;i<route.Count-1;i++)
        {
            var a=At(route[i-1]);var b=At(route[i]);var c=At(route[i+1]);
            double cross=(b.X-a.X)*(c.Y-b.Y)-(b.Y-a.Y)*(c.X-b.X);
            if(cross==0)continue;
            var start=Mid(a,b);var end=Mid(b,c);
            Straight(start);
            var centre=new Point(start.X+end.X-b.X,start.Y+end.Y-b.Y);
            if(segments.LastOrDefault() is {Centre:{} prior} turn&&turn.Clockwise==(cross>0)&&
                BuildingGeometry.Distance(prior,centre)<1e-9)
                segments[^1]=new(turn.Start,end,radius,cross>0);
            else segments.Add(new(start,end,radius,cross>0){Centre=centre});
            cursor=end;
        }
        Straight(At(route[^1]));
        if(segments.Count>4000)return null;
        return [..segments];
    }
}
