using LoopForge.Core;

namespace LoopForge.Exchange;

public static partial class Ifc
{
    // GEO-001/002. Integrate oriented face triangles around a nearby origin.
    static Prism Shell(List<Vertex[]> faces,bool space)
    {
        static InvalidDataException Bad()=>new("Ungültiges Prisma oder offene, gefaltete bzw. mehrdeutige Raumhülle.");
        var vertices=new List<Vertex>();
        int Index(Vertex p)
        {
            if(!double.IsFinite(p.Length))throw Bad();
            int found=vertices.FindIndex(q=>(q-p).Length<=GeometryEpsilon);
            if(found>=0)return found;
            if(vertices.Count>=4096)throw Bad();
            vertices.Add(p);return vertices.Count-1;
        }
        static double Dot(Vertex a,Vertex b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
        var edges=new Dictionary<(int A,int B),int>();
        var neighbours=faces.Select(_=>new List<int>()).ToArray();
        double min=faces.SelectMany(f=>f).Min(p=>p.Z),max=faces.SelectMany(f=>f).Max(p=>p.Z);
        if(max-min<=GeometryEpsilon)throw Bad();
        var reference=faces[0][0];
        double volume=0,area=0,upper=0,projected=0;
        var normals=new List<Vertex>();
        for(int i=0;i<faces.Count;i++)
        {
            var f=faces[i];
            var ids=f.Select(Index).ToArray();
            if(ids.Distinct().Count()!=ids.Length)throw Bad();
            var twice=new Vertex();
            for(int j=0;j<f.Length;j++)
            {
                if(!edges.TryAdd((ids[j],ids[(j+1)%f.Length]),i))throw Bad();
                var a=f[j];var b=f[(j+1)%f.Length];
                twice+=(a-f[0]).Cross(b-f[0]);
                volume+=Dot(f[0]-reference,(a-reference).Cross(b-reference))/6;
            }
            if(twice.Length<=GeometryEpsilon)throw Bad();
            var normal=twice.Unit();
            if(f.Any(v=>Math.Abs(Dot(normal,v-f[0]))>GeometryEpsilon))throw Bad();
            var x=(f[1]-f[0]).Unit();var y=normal.Cross(x);
            RoomContour.Create(f.Select(v=>new Point(Dot(v-f[0],x),Dot(v-f[0],y))));
            normals.Add(twice*.5);area+=twice.Length*.5;
        }
        foreach(var ((a,b),i) in edges)
        {
            if(!edges.TryGetValue((b,a),out int other)||i==other)throw Bad();
            neighbours[i].Add(other);
        }
        var connected=new HashSet<int>();var pending=new Stack<int>();pending.Push(0);
        while(pending.TryPop(out int face))if(connected.Add(face))
            foreach(var next in neighbours[face])pending.Push(next);
        if(connected.Count!=faces.Count || vertices.Count-edges.Count/2+faces.Count!=2 ||
            !double.IsFinite(area+volume)||Math.Abs(volume)<GeometryEpsilon)throw Bad();
        var bottoms=new List<Vertex[]>();var ridges=new List<(Vertex A,Vertex B)>();
        for(int i=0;i<faces.Count;i++)
        {
            var f=faces[i];var n=normals[i]*Math.Sign(volume);
            if(n.Z>GeometryEpsilon)
            {
                upper+=n.Length;projected+=n.Z;
                if(space&&f.Any(p=>p.Z<=min+GeometryEpsilon))throw Bad();
            }
            else if(n.Z< -GeometryEpsilon)
            {
                if(space&&f.Any(p=>p.Z-min>GeometryEpsilon))throw Bad();
                bottoms.Add(f);
            }
            else if(space)
            {
                // Room side faces must be vertical above a straight footprint edge.
                for(int j=0;j<f.Length;j++)
                {
                    var a=f[j];var b=f[(j+1)%f.Length];
                    if(a.Z>min+GeometryEpsilon&&b.Z>min+GeometryEpsilon&&
                        Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)>GeometryEpsilon)ridges.Add((a,b));
                }
            }
        }
        Point Project(Vertex v)=>new(v.X,-v.Y);
        var floor=bottoms.Count==1?bottoms.Single().Select(Project).ToArray():[];
        if(space)
        {
            if(floor.Length<3 || Math.Abs(RoomContour.Area(floor)-projected)>GeometryEpsilon)throw Bad();
            RoomContour.Create(floor);
            if(ridges.Any(pair=>!RoomContour.Edges(floor).Any(e=>
                new[]{Project(pair.A),Project(pair.B)}.All(p=>
                    BuildingGeometry.Distance(RoomContour.Closest(p,e.Start,e.End),p)<GeometryEpsilon))))throw Bad();
        }
        Position Local(Vertex p)=>new(p.X,-p.Y,p.Z);
        return new(floor,min,max-min,new(Math.Abs(volume),area,upper,
            faces.Select(f=>f.Select(Local).ToArray()).ToArray(),
            ridges.Select(e=>new RoofEdge(Local(e.A),Local(e.B))).ToArray()));
    }
}
