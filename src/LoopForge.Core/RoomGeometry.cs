namespace LoopForge.Core;

public static class RoomGeometry
{
    // Sweep each slab between boundary vertices. The even–odd rule preserves holes.
    // Model coordinates are snapped to 1 mm to suppress duplicate BIM vertices.
    public static PlanBox[] OrthogonalPanels(IReadOnlyList<Point[]> boundaries) => Panels(boundaries,true);

    internal static PlanBox[] Panels(IReadOnlyList<Point[]> boundaries,bool snapBim)
    {
        if (boundaries.Count == 0) throw new InvalidDataException("Room has no boundaries.");
        var loops=snapBim?boundaries.Select(loop=>loop.Select(p=>new Point(Math.Round(p.X,3),Math.Round(p.Y,3))).ToArray()).ToArray():boundaries;
        if (loops.Any(loop=>loop.Length<4 || loop.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Y))))
            throw new InvalidDataException("Invalid room boundary.");
        var edges=loops.SelectMany(loop=>loop.Select((a,i)=>(A:a,B:loop[(i+1)%loop.Length])))
            .Where(s=>s.A!=s.B).ToArray();
        if (edges.Any(s=>s.A.X!=s.B.X && s.A.Y!=s.B.Y))
            throw new InvalidDataException("This importer requires orthogonal, straight room boundaries.");
        var ordinates=edges.Select(e=>e.A.Y).Concat(edges.Select(e=>e.B.Y)).Distinct().Order().ToArray();
        var boxes=new List<PlanBox>();
        foreach(var (y,top) in ordinates.Zip(ordinates.Skip(1)))
        {
            double mid=(y+top)/2;
            var crossings=edges.Where(e=>e.A.X==e.B.X && mid>Math.Min(e.A.Y,e.B.Y) && mid<Math.Max(e.A.Y,e.B.Y))
                .Select(e=>e.A.X).Order().ToArray();
            if(crossings.Length%2!=0) throw new InvalidDataException("Open room boundary.");
            for(int i=0;i<crossings.Length;i+=2)
            {
                double x=crossings[i],width=crossings[i+1]-x;
                if(width<=0)throw new InvalidDataException("Self-intersecting or coincident room boundary.");
                int prev=boxes.FindIndex(b=>Math.Abs(b.Y+b.Height-y)<1e-8 && b.X==x && b.Width==width);
                if(prev>=0)boxes[prev]=boxes[prev] with {Height=top-boxes[prev].Y};
                else boxes.Add(new(x,y,width,top-y));
            }
        }
        if(boxes.Count==0)throw new InvalidDataException("Room has no enclosed area.");
        return [..boxes];
    }
}
