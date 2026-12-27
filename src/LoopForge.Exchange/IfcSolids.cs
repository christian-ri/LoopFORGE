using LoopForge.Core;
using Xbim.Ifc4.Interfaces;

namespace LoopForge.Exchange;

public static partial class Ifc
{
    // GEO-001. Decode the actual section of a straight prism. Never turn its bounds into a room.
    readonly record struct Prism(Point[] Loop,double Base,double Height,IfcShell? Shell=null);
    const double GeometryEpsilon=1e-8;

    static IEnumerable<Vertex> Straight(IIfcCurve curve)
    {
        if(curve is IIfcPolyline poly)return poly.Points.Select(Coordinate);
        if(curve is IIfcIndexedPolyCurve indexed && indexed.Points is IIfcCartesianPointList2D points)
        {
            var vertices=points.CoordList.Select(p=>new Vertex(p[0],p[1])).ToArray();
            if(indexed.Segments.Count==0)return vertices;
            var order=new List<int>();
            foreach(var segment in indexed.Segments)
            {
                if(segment is not Xbim.Ifc4.GeometryResource.IfcLineIndex line)
                    throw new InvalidDataException("Gekrümmte Profilkante.");
                List<Xbim.Ifc4.MeasureResource.IfcPositiveInteger> sequence=line;
                var indices=sequence.Select(i=>checked((int)(long)i-1)).ToArray();
                if(indices.Length<2 || indices.Any(i=>i<0 || i>=vertices.Length) ||
                    order.Count>0 && order[^1]!=indices[0])throw new InvalidDataException("Ungültige Kantenfolge.");
                order.AddRange(indices.Skip(order.Count==0?0:1));
                if(order.Count>101)throw new InvalidDataException("Zu viele Profilpunkte.");
            }
            return order.Select(i=>vertices[i]);
        }
        throw new InvalidDataException("Profilkurve nicht unterstützt.");
    }

    static Prism Body(IIfcProduct item,double unit)
    {
        if(item.ObjectPlacement==null)throw new InvalidDataException("Platzierung fehlt.");
        var reps=item.Representation?.Representations;
        if(reps==null)throw new InvalidDataException("Körper fehlt.");
        var bodies=reps.Where(rep=>string.Equals(rep.RepresentationIdentifier?.ToString(),"Body",
            StringComparison.OrdinalIgnoreCase)).ToArray();
        if(bodies.Length==0 && reps.Count==1)bodies=[reps[0]];
        if(bodies.Length!=1)throw new InvalidDataException("Eindeutige Körperdarstellung erforderlich.");
        var (shapeItem,local)=Instance(bodies[0],Placement(item.ObjectPlacement));
        if(shapeItem is IIfcFacetedBrep facets)return Facets(facets,local,unit,item is IIfcSpace,item is IIfcRoof or IIfcSlab);
        if(shapeItem is not IIfcExtrudedAreaSolid solid)
            throw new InvalidDataException("Extrusion oder geschlossenes Flächenprisma erforderlich.");
        var basis=local.Place(solid.Position);
        var dir=solid.ExtrudedDirection;
        var vector=new Vertex(dir.X,dir.Y,dir.Z).Unit()*(double)solid.Depth;
        var delta=(basis.Apply(vector)-basis.O)*unit;
        if(!double.IsFinite(delta.Length) || solid.Depth<=0)throw new InvalidDataException("Ungültige Extrusion.");
        Vertex[] profile;
        if(solid.SweptArea is IIfcRoundedRectangleProfileDef or IIfcRectangleHollowProfileDef)
            throw new InvalidDataException("Abgerundetes oder hohles Rechteckprofil.");
        if(solid.SweptArea is IIfcRectangleProfileDef rect)
        {
            double x=rect.XDim/2,y=rect.YDim/2;
            if(x<=0 || y<=0)throw new InvalidDataException("Ungültige Profilbreite.");
            basis=basis.Place(rect.Position);
            profile=[new(-x,-y),new(x,-y),new(x,y),new(-x,y)];
        }
        else if(solid.SweptArea is IIfcArbitraryClosedProfileDef shape && shape is not IIfcArbitraryProfileDefWithVoids)
        {
            var path=Straight(shape.OuterCurve).Take(102).ToArray();
            if(path.Length is <4 or >101 || (path[^1]-path[0]).Length*unit>GeometryEpsilon ||
                path.Any(p=>p.Z!=0))throw new InvalidDataException("Geschlossenes ebenes Profil mit maximal 100 Ecken erforderlich.");
            profile=path[..^1];
        }
        else throw new InvalidDataException("Profil mit Aussparungen oder nicht unterstützter Querschnitt.");
        var basePoints=profile.Select(v=>basis.Apply(v)*unit).ToArray();
        var all=basePoints.Concat(basePoints.Select(v=>v+delta)).ToArray();
        if(all.Any(v=>!double.IsFinite(v.Length)))throw new InvalidDataException("Ungültige Koordinaten.");
        double bottom=all.Min(v=>v.Z),top=all.Max(v=>v.Z);
        if(item is IIfcRoof or IIfcSlab && all.Any(v=>v.Z-bottom>GeometryEpsilon&&top-v.Z>GeometryEpsilon))
        {
            var lid=basePoints.Select(p=>p+delta).ToArray();
            var faces=new List<Vertex[]>{basePoints.Reverse().ToArray(),lid};
            for(int i=0;i<lid.Length;i++)
            {
                int j=(i+1)%lid.Length;
                faces.Add([basePoints[i],basePoints[j],lid[j],lid[i]]);
            }
            return Shell(faces,false);
        }
        // Horizontal sweeps of rectangles are common for window and door recesses.
        if(top-bottom<=GeometryEpsilon || all.Any(v=>v.Z-bottom>GeometryEpsilon && top-v.Z>GeometryEpsilon))
            throw new InvalidDataException("Geneigter oder nicht prismatischer Körper.");
        Point[] At(double height)=>all.Where(v=>Math.Abs(v.Z-height)<=GeometryEpsilon)
            .Select(v=>new Point(v.X,-v.Y)).ToArray();
        var lower=At(bottom);
        var upper=At(top);
        if(lower.Length!=profile.Length || upper.Length!=profile.Length ||
            lower.Any(p=>!upper.Any(q=>BuildingGeometry.Distance(p,q)<=GeometryEpsilon)))
            throw new InvalidDataException("Versetzte Deckflächen.");
        if(Math.Abs(delta.Z)<=GeometryEpsilon)
        {
            if(solid.SweptArea is not IIfcRectangleProfileDef)throw new InvalidDataException("Liegendes Freiformprofil.");
            double cx=lower.Average(p=>p.X),cy=lower.Average(p=>p.Y);
            lower=lower.OrderBy(p=>Math.Atan2(p.Y-cy,p.X-cx)).ToArray();
        }
        return new(lower,bottom,top-bottom);
    }
}
