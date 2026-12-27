using LoopForge.Core;
using Xbim.Ifc4.Interfaces;

namespace LoopForge.Exchange;

public static partial class Ifc
{
    // BIM-15 / GEO-001. A rigid occurrence of one shape. Do not silently flatten
    // maps with unsupported origins, non-orthogonal axes or product scaling.
    static (IIfcRepresentationItem Item,Frame Basis) Instance(IIfcRepresentation representation,Frame basis)
    {
        var seen=new HashSet<int>();
        while(true)
        {
            if(!seen.Add(representation.EntityLabel) || seen.Count>32)
                throw new InvalidDataException("Zyklische oder zu tiefe IFC-Abbildung.");
            if(representation.Items.Count!=1)throw new InvalidDataException("Ein Körper je Darstellung erforderlich.");
            var item=representation.Items.First();
            if(item is not IIfcMappedItem map)return (item,basis);
            if(map.MappingSource.MappingOrigin is not IIfcAxis2Placement3D origin ||
                Frame.Identity.Place(origin)!=Frame.Identity ||
                map.MappingTarget is not IIfcCartesianTransformationOperator3D target ||
                target is IIfcCartesianTransformationOperator3DnonUniform ||
                target.Scale is {} scale && (double)scale!=1 || target.LocalOrigin.Coordinates.Count!=3)
                throw new InvalidDataException("3D-Abbildung mit lokalem Nullpunkt und Maßstab 1 erforderlich.");
            Vertex Axis(IIfcDirection? axis,Vertex fallback)
            {
                if(axis==null)return fallback;
                if(axis.DirectionRatios.Count!=3)throw new InvalidDataException("3D-Achse erforderlich.");
                return new Vertex(axis.X,axis.Y,axis.Z).Unit();
            }
            var x=Axis(target.Axis1,Frame.Identity.X);
            var z=Axis(target.Axis3,Frame.Identity.Z);
            var y=Axis(target.Axis2,z.Cross(x).Unit());
            if(!double.IsFinite(x.Length+y.Length+z.Length) || (x.Cross(y)-z).Length>1e-10 ||
                Math.Abs(x.X*y.X+x.Y*y.Y+x.Z*y.Z)>1e-10)
                throw new InvalidDataException("Rechtwinklige, rechtshändige Abbildung erforderlich.");
            Vertex Rotate(Vertex v)=>basis.X*v.X+basis.Y*v.Y+basis.Z*v.Z;
            basis=new(basis.Apply(Coordinate(target.LocalOrigin)),Rotate(x),Rotate(y),Rotate(z));
            representation=map.MappingSource.MappedRepresentation;
        }
    }

    // Only closed straight prisms. Validate cap correspondence and all side faces.
    // The ordered cap retains concavities. A bounding box is never substituted.
    static Prism Facets(IIfcFacetedBrep body,Frame frame,double unit,bool space,bool roof)
    {
        static InvalidDataException Invalid()=>new("Geschlossenes Prisma mit deckungsgleichen, ebenen Flächen erforderlich.");
        if(body is IIfcFacetedBrepWithVoids || body.Outer.CfsFaces.Count is <5 or >102)throw Invalid();
        var faces=new List<Vertex[]>();
        foreach(var face in body.Outer.CfsFaces)
        {
            if(face.Bounds.Count!=1 || face.Bounds.First().Bound is not IIfcPolyLoop loop ||
                loop.Polygon.Count is <3 or >100 || loop.Polygon.Any(p=>p.Coordinates.Count!=3))throw Invalid();
            var vertices=loop.Polygon.Select(p=>frame.Apply(Coordinate(p))*unit).ToArray();
            if(vertices.Any(v=>!double.IsFinite(v.Length)))throw Invalid();
            if(!(bool)face.Bounds.First().Orientation)Array.Reverse(vertices);
            faces.Add(vertices);
        }
        var min=faces.Min(f=>f.Min(v=>v.Z));
        var max=faces.Max(f=>f.Max(v=>v.Z));
        if(max-min<=2*GeometryEpsilon)throw Invalid();
        if(roof || space&&faces.SelectMany(f=>f).Any(p=>p.Z-min>GeometryEpsilon&&max-p.Z>GeometryEpsilon))
            return Shell(faces,space);
        var caps=faces.Where(f=>f.All(v=>Math.Abs(v.Z-min)<=GeometryEpsilon)).ToArray();
        if(caps.Length!=1 || faces.Count!=caps[0].Length+2)throw Invalid();
        var bottom=caps[0];
        int n=bottom.Length;
        var vertices3D=bottom.Concat(bottom.Select(v=>v with {Z=max})).ToArray();
        int Index(Vertex v)
        {
            var match=Array.FindIndex(vertices3D,u=>(v-u).Length<=GeometryEpsilon);
            if(match<0 || Array.FindIndex(vertices3D,match+1,u=>(v-u).Length<=GeometryEpsilon)>=0)throw Invalid();
            return match;
        }
        var edges=new HashSet<(int,int)>();
        int topCount=0;
        foreach(var f in faces)
        {
            var ids=f.Select(Index).ToArray();
            if(ids.Distinct().Count()!=ids.Length)throw Invalid();
            if(ids.All(i=>i>=n))
            {
                if(ids.Length!=n)throw Invalid();
                topCount++;
            }
            else if(f!=bottom && (ids.Length!=4 || ids.Count(i=>i<n)!=2))throw Invalid();
            for(int i=0;i<ids.Length;i++)
            {
                int a=ids[i],b=ids[(i+1)%ids.Length];
                bool side=a/n!=b/n;
                int distance=Math.Abs(a%n-b%n);
                if((side?distance!=0:distance!=1 && distance!=n-1) || !edges.Add((a,b)))throw Invalid();
            }
        }
        if(topCount!=1 || edges.Count!=6*n || !edges.All(e=>edges.Contains((e.Item2,e.Item1))))throw Invalid();
        return new(bottom.Select(v=>new Point(v.X,-v.Y)).ToArray(),min,max-min);
    }
}
