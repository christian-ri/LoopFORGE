namespace LoopForge.Core;

public static class RoomContour
{
    const double Epsilon = 1e-8;

    public static IEnumerable<(Point Start, Point End)> Edges(Point[] loop) =>
        loop.Select((p, index) => (p, loop[(index + 1) % loop.Length]));

    public static double Area(Point[] loop) => Math.Abs(SignedArea(loop));
    static double SignedArea(Point[] loop) => Edges(loop).Sum(e =>
        e.Start.X * e.End.Y - e.End.X * e.Start.Y) / 2;

    public static Point Closest(Point p, Point a, Point b)
    {
        double x = b.X - a.X, y = b.Y - a.Y;
        double lengthSquared = x * x + y * y;
        if (lengthSquared <= Epsilon) return a;
        double t = Math.Clamp(((p.X - a.X) * x + (p.Y - a.Y) * y) / lengthSquared, 0, 1);
        return new(a.X + t * x, a.Y + t * y);
    }

    public static Point[] Create(IEnumerable<Point> points)
    {
        var loop = points.ToArray();
        if (loop.Length is < 3 or > 100 || loop.Any(p =>
                p.X is not (>= -10000 and <= 10000) || p.Y is not (>= -10000 and <= 10000)) ||
            loop.Distinct().Count() != loop.Length || Area(loop) < .01)
            throw new InvalidDataException("Raumkontur braucht mindestens drei unterschiedliche, gültige Eckpunkte und eine Fläche.");
        var edges = Edges(loop).ToArray();
        if (edges.Any(e => BuildingGeometry.Distance(e.Start,e.End)<.01))
            throw new InvalidDataException("Raumkanten müssen mindestens 1 cm lang sein.");
        for (int i = 0; i < edges.Length; i++)
            for (int j = i + 1; j < edges.Length; j++)
            {
                if (j == i + 1 || (i == 0 && j == edges.Length - 1)) continue;
                if (Intersects(edges[i], edges[j]))
                    throw new InvalidDataException("Raumkontur schneidet oder berührt sich selbst.");
            }
        // Reject backtracking even at neighbouring edges.
        for(int i=0;i<edges.Length;i++)
        {
            var a=edges[i];
            var b=edges[(i+1)%edges.Length];
            if(On(a.Start,b.Start,b.End) || On(b.End,a.Start,a.End))
                throw new InvalidDataException("Benachbarte Raumkanten überdecken sich.");
        }
        return loop;
    }

    public static PlanBox[] Panels(Point[] loop)
    {
        // Keep the drawn polygon exact. Only orthogonal polygons can use the rectangular router.
        if (Edges(loop).Any(e => e.Start.X!=e.End.X && e.Start.Y!=e.End.Y)) return [];
        var panels = RoomGeometry.Panels([loop],false);
        return panels.Length<=20 && panels.All(p=>p.Width is >=.1 and <=100 && p.Height is >=.1 and <=100) ? panels : [];
    }

    public static PlanBox Bounds(Point[] loop)
    {
        double x=loop.Min(p=>p.X),y=loop.Min(p=>p.Y);
        return new(x,y,loop.Max(p=>p.X)-x,loop.Max(p=>p.Y)-y);
    }

    public static Point[] Rectangle(PlanBox b) =>
        [new(b.X,b.Y), new(b.X+b.Width,b.Y), new(b.X+b.Width,b.Y+b.Height), new(b.X,b.Y+b.Height)];

    public static bool Contains(Point[] loop, Point p)
    {
        bool inside=false;
        foreach(var (a,b) in Edges(loop))
        {
            if(On(p,a,b))return true;
            if((a.Y>p.Y)!=(b.Y>p.Y) && p.X<(b.X-a.X)*(p.Y-a.Y)/(b.Y-a.Y)+a.X)inside=!inside;
        }
        return inside;
    }

    public static bool ContainsSegment(FloorRoom room,Point start,Point end)
    {
        IEnumerable<Point[]> loops=room.Contour is {} contour?[contour]:room.Outline.Select(Rectangle);
        var boundaries=loops.ToArray();
        var cuts=new List<double> {0,1};
        double x=end.X-start.X,y=end.Y-start.Y;
        double length=x*x+y*y;
        if(length<=Epsilon)return false;
        foreach(var (a,b) in boundaries.SelectMany(Edges))
        {
            double u=b.X-a.X,v=b.Y-a.Y;
            double delta=x*v-y*u;
            if(Math.Abs(delta)>Epsilon)
            {
                double d=a.X-start.X,e=a.Y-start.Y;
                double t=(d*v-e*u)/delta,w=(d*y-e*x)/delta;
                if(t is >0 and <1 && w is >=0 and <=1)cuts.Add(t);
            }
            else foreach(var point in new[]{a,b})
            {
                if(On(point,start,end))cuts.Add(((point.X-start.X)*x+(point.Y-start.Y)*y)/length);
            }
        }
        cuts.Sort();
        return cuts.Zip(cuts.Skip(1)).All(pair=>{
            double t=(pair.First+pair.Second)/2;
            return boundaries.Any(loop=>Contains(loop,new(start.X+x*t,start.Y+y*t)));
        });
    }

    public static bool Overlaps(FloorRoom a, FloorRoom b)
    {
        var first = Triangles(a);
        var second = Triangles(b);
        return first.Any(x=>second.Any(y=>!Separates(x,y) && !Separates(y,x)));
    }

    static Point[][] Triangles(FloorRoom room) => room.Contour is {} loop ? Triangulate(loop) :
        room.Outline.SelectMany(box=>Triangulate(Rectangle(box))).ToArray();

    static Point[][] Triangulate(Point[] loop)
    {
        var vertices=(SignedArea(loop)>0?loop:loop.Reverse()).ToList();
        var output=new List<Point[]>();
        while(vertices.Count>3)
        {
            int ear=Enumerable.Range(0,vertices.Count).FirstOrDefault(i=>{
                var a=vertices[(i+vertices.Count-1)%vertices.Count];
                var b=vertices[i];
                var c=vertices[(i+1)%vertices.Count];
                return Cross(a,b,c)>Epsilon && vertices.All(p=>p==a || p==b || p==c ||
                    Cross(a,b,p)<-Epsilon || Cross(b,c,p)<-Epsilon || Cross(c,a,p)<-Epsilon);
            },-1);
            if(ear<0)throw new InvalidDataException("Raumkontur lässt sich nicht in Flächen zerlegen.");
            output.Add([vertices[(ear+vertices.Count-1)%vertices.Count],vertices[ear],vertices[(ear+1)%vertices.Count]]);
            vertices.RemoveAt(ear);
        }
        output.Add([..vertices]);
        return [..output.Where(t=>Area(t)>Epsilon)];
    }

    static bool Separates(Point[] a,Point[] b) => Edges(a).Any(edge=>{
        double At(Point p)=>Cross(edge.Start,edge.End,p);
        var first=a.Select(At).ToArray();
        var second=b.Select(At).ToArray();
        return first.Max()<=second.Min()+Epsilon || second.Max()<=first.Min()+Epsilon;
    });

    internal static bool On(Point p,Point a,Point b) => BuildingGeometry.Distance(Closest(p,a,b),p)<Epsilon;
    static double Cross(Point a,Point b,Point p) => (b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X);
    static bool Intersects((Point Start,Point End) a,(Point Start,Point End) b) =>
        Cross(a.Start,a.End,b.Start)*Cross(a.Start,a.End,b.End)<0 &&
        Cross(b.Start,b.End,a.Start)*Cross(b.Start,b.End,a.End)<0 ||
        On(a.Start,b.Start,b.End) || On(a.End,b.Start,b.End) || On(b.Start,a.Start,a.End) || On(b.End,a.Start,a.End);
}
