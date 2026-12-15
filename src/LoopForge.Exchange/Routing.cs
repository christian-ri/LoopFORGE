using LoopForge.Core;

namespace LoopForge.Exchange;

// Indices address the reviewed drawing, in its original order, starting at 1.
public record RouteSpec(int Boundary,int[] Exclusions,Vertex[] Anchors,double OutsideDiameterM,
    double InsulationM,double ClearanceM,double StepM,double TurnPenaltyM);
public record RouteResult(Status Status,Drawing Drawing,Trace Route,double MinDistanceM,int Bends);

public static class Routing
{
    const double Epsilon = 1e-8;
    static double Cross(Vertex a,Vertex b) => a.X*b.Y - a.Y*b.X;
    static double Distance(Vertex p,Vertex a,Vertex b)
    {
        var d=b-a;
        double norm=d.X*d.X+d.Y*d.Y;
        var q=p-a;
        return norm==0?q.Length:(q-d*Math.Clamp((q.X*d.X+q.Y*d.Y)/norm,0,1)).Length;
    }
    static double Separation(Vertex a,Vertex b,Vertex c,Vertex d)
    {
        if(Math.Sign(Cross(b-a,c-a))*Math.Sign(Cross(b-a,d-a))<0 &&
            Math.Sign(Cross(d-c,a-c))*Math.Sign(Cross(d-c,b-c))<0)return 0;
        return Math.Min(Math.Min(Distance(a,c,d),Distance(b,c,d)),Math.Min(Distance(c,a,b),Distance(d,a,b)));
    }
    static bool Inside(Vertex p,Vertex[] ring)
    {
        bool hit=false;
        for(int i=1;i<ring.Length;i++)
        {
            var a=ring[i-1];var b=ring[i];
            if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<a.X+(p.Y-a.Y)*(b.X-a.X)/(b.Y-a.Y))hit=!hit;
        }
        return hit;
    }
    static bool Closed(Vertex[] ring)=>(ring[0]-ring[^1]).Length<Epsilon;

    public static RouteResult Find(Drawing source,RouteSpec spec)
    {
        if(spec.Exclusions==null || spec.Exclusions.Contains(spec.Boundary) || spec.Anchors is not {Length:>=2 and <=32} ||
            spec.OutsideDiameterM<=0 || spec.InsulationM<0 || spec.ClearanceM<0 || spec.StepM<=0 || spec.TurnPenaltyM<0 ||
            !double.IsFinite(spec.OutsideDiameterM+spec.InsulationM+spec.ClearanceM+spec.StepM+spec.TurnPenaltyM))
            throw new InvalidDataException("Check route dimensions and anchors.");
        Vertex[] Curve(int index)=>index>0 && index<=source.Lines.Length ? source.Lines[index-1].Points :
            throw new InvalidDataException("Missing drawing curve " + index);
        var outer=Curve(spec.Boundary);
        var obstacles=spec.Exclusions.Distinct().Select(Curve).ToArray();
        var rings=obstacles.Prepend(outer).ToArray();
        double z=outer[0].Z;
        if(!Closed(outer) || outer.Length<4 || rings.Sum(r=>r.Length)>4000 ||
            rings.SelectMany(r=>r).Concat(spec.Anchors).Any(p=>!double.IsFinite(p.Length)||Math.Abs(p.Z-z)>Epsilon))
            throw new InvalidDataException("Use one closed boundary and coplanar curves and anchors, up to 4000 points.");
        foreach(var ring in rings)
        {
            for(int i=1;i<ring.Length;i++)
            {
                if((ring[i]-ring[i-1]).Length<Epsilon)throw new InvalidDataException("Degenerate edge.");
                for(int j=i+2;j<ring.Length;j++)
                {
                    if(i==1 && j==ring.Length-1 && Closed(ring))continue;
                    if(Separation(ring[i-1],ring[i],ring[j-1],ring[j])<Epsilon)
                        throw new InvalidDataException("Self-intersecting curve.");
                }
            }
        }
        var segments=rings.SelectMany(r=>r.Zip(r.Skip(1))).ToArray();
        double margin=spec.OutsideDiameterM/2+spec.InsulationM+spec.ClearanceM+.00025;
        bool Free(Vertex a,Vertex b)
        {
            foreach(var (c,d) in segments)
                if(Separation(a,b,c,d)<margin)return false;
            return true;
        }
        foreach(var p in spec.Anchors)
            if(!Inside(p,outer) || obstacles.Any(r=>Closed(r)&&Inside(p,r)) || !Free(p,p))
                throw new EngineeringException(Status.INFEASIBLE,"route.anchor","Anchor violates a boundary or exclusion.");
        double[] Axis(Func<Vertex,double> value)
        {
            double lo=outer.Min(value),hi=outer.Max(value);
            double count=(hi-lo)/spec.StepM;
            if(count>1200)throw new InvalidDataException("Increase route grid spacing.");
            return [..Enumerable.Range(0,(int)count+1).Select(i=>lo+i*spec.StepM)
                .Concat(spec.Anchors.Select(value)).Distinct().Order()];
        }
        var xs=Axis(p=>p.X);var ys=Axis(p=>p.Y);
        if((long)xs.Length*ys.Length*segments.Length*spec.Anchors.Length>24000000)
            throw new InvalidDataException("Simplify curves or increase route grid spacing.");
        Vertex At(int i)=>new(xs[i%xs.Length],ys[i/xs.Length],z);
        int Node(Vertex p)=>Array.IndexOf(xs,p.X)+xs.Length*Array.IndexOf(ys,p.Y);
        var route=new List<Vertex>{spec.Anchors[0]};
        foreach(var destination in spec.Anchors.Skip(1))
        {
            int start=Node(route[^1])*3,target=Node(destination);
            var cost=new Dictionary<int,double>{{start,0}};
            var prev=new Dictionary<int,int>();
            var queue=new PriorityQueue<int,double>();
            queue.Enqueue(start,0);
            int final=-1;
            while(queue.TryDequeue(out int key,out double price))
            {
                if(price>cost[key])continue;
                int u=key/3;
                if(u==target){final=key;break;}
                foreach(int dir in new[]{1,-1,xs.Length,-xs.Length})
                {
                    int v=u+dir;
                    int axis=Math.Abs(dir)==1?1:2;
                    if(v<0 || v>=xs.Length*ys.Length || axis==1 && v/xs.Length!=u/xs.Length)continue;
                    int next=v*3+axis;
                    double trial=price+(At(u)-At(v)).Length+(key%3!=0 && key%3!=axis?spec.TurnPenaltyM:0);
                    if(trial>=cost.GetValueOrDefault(next,double.PositiveInfinity) || !Free(At(u),At(v)))continue;
                    prev[next]=key;cost[next]=trial;queue.Enqueue(next,trial);
                }
            }
            if(final<0 || final==start)throw new EngineeringException(Status.NO_SOLUTION_FOUND,"route.grid",
                "No clear grid path. Review anchors, spacing and exclusions.");
            var part=new Stack<Vertex>();
            for(int k=final;k!=start;k=prev[k])part.Push(At(k/3));
            foreach(var p in part)
            {
                if(route.Count>1)
                {
                    var a=p-route[^1];var b=route[^1]-route[^2];
                    if(a.X*b.X>0 && a.Y==0 && b.Y==0 || a.Y*b.Y>0 && a.X==0 && b.X==0)route.RemoveAt(route.Count-1);
                }
                route.Add(p);
            }
        }
        double closest=double.PositiveInfinity;
        for(int i=1;i<route.Count;i++)
        {
            var a=route[i-1];var b=route[i];
            if(!Inside((a+b)*.5,outer))throw new InvalidDataException("Route outside boundary.");
            foreach(var (c,d) in segments)closest=Math.Min(closest,Separation(a,b,c,d));
            if(i>=2 && Math.Abs(Cross((a-route[i-2]).Unit(),(b-a).Unit()))<Epsilon)
                throw new EngineeringException(Status.NO_SOLUTION_FOUND,"route.turn","Overlapping legs at an anchor.");
            for(int j=1;j<i-1;j++)
                if(Separation(a,b,route[j-1],route[j])<spec.OutsideDiameterM+2*spec.InsulationM+spec.ClearanceM)
                    throw new EngineeringException(Status.NO_SOLUTION_FOUND,"route.overlap","Review self-clearance and anchors.");
        }
        if(closest<margin)throw new InvalidDataException("Clearance recheck failed.");
        var line=new Trace("Proposed","LF_ROUTE",[..route]);
        var output=source with {Lines=[..source.Lines,line],Warnings=[..source.Warnings,
            "XY proposal only. Review bend envelopes, crossings, connections, access and omitted objects."]};
        return new(Status.REVIEW_REQUIRED,output,line,closest,route.Count-2);
    }
}
