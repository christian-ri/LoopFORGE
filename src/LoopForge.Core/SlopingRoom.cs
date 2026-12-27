namespace LoopForge.Core;

// GEO-001/002, LOAD-001. A captured shell cannot follow edited sketch geometry.
internal static class SlopingRoom
{
    internal static IfcElement? Space(FloorBuilding b,FloorRoom room)
    {
        if(b.IfcSource is not {} snapshot)return null;
        var source=snapshot.Elements.FirstOrDefault(e=>e.Kind=="Space"&&e.Shell!=null&&
            snapshot.Links.Any(l=>l.GlobalId==e.GlobalId&&l.Target==room.Id));
        if(source==null)return null;
        if(room.Contour==null||!room.Contour.SequenceEqual(source.Footprint)||source.HeightM!=room.HeightM||
            source.Shell is not {VolumeM3:>0,UpperM2:>0} || b.Plan==null)
            throw new InvalidDataException("Geänderte IFC-Raumhülle mit Dachschräge neu einlesen · "+room.Name);
        return source;
    }

    internal static double Height(IfcElement source,PlanWall wall,FloorRoom room,WallOpening[] openings)
    {
        const double eps=1e-7;
        if(wall.Terrain!=null)throw new InvalidDataException("Dachschräge und Geländekontakt an derselben Wand prüfen.");
        var (a,b)=wall.Face(wall.RoomId==room.Id?1:-1);
        double length=BuildingGeometry.Distance(a,b);
        double ux=(b.X-a.X)/length,uy=(b.Y-a.Y)/length;
        double Distance(Position p)=>Math.Abs((p.X-a.X)*uy-(p.Y-a.Y)*ux);
        double Along(Position p)=>(p.X-a.X)*ux+(p.Y-a.Y)*uy;
        double area=0,end=0;
        var runs=source.Shell!.Eaves.Where(e=>Distance(e.Start)<eps&&Distance(e.End)<eps)
            .Select(e=>Along(e.Start)<Along(e.End)?e:new RoofEdge(e.End,e.Start)).OrderBy(e=>Along(e.Start));
        foreach(var run in runs)
        {
            double from=Along(run.Start),to=Along(run.End),lo=Math.Max(0,from),hi=Math.Min(length,to);
            if(hi-lo<=eps)continue;
            if(Math.Abs(lo-end)>eps)throw new InvalidDataException("Mehrdeutige Dachkante · "+wall.Id);
            double H(double x)=>run.Start.Z-source.BaseM!.Value+(run.End.Z-run.Start.Z)*(x-from)/(to-from);
            foreach(var o in openings)
            {
                double left=Math.Max(o.OffsetM,lo),right=Math.Min(o.OffsetM+o.WidthM,hi);
                if(right>left&&o.SillM+o.HeightM>Math.Min(H(left),H(right))+eps)
                    throw new InvalidDataException("Öffnung schneidet Dachschräge · "+o.Id);
            }
            area+=(hi-lo)*(H(lo)+H(hi))/2;
            end=hi;
        }
        if(Math.Abs(end-length)>eps||!Validation.Positive(area))throw new InvalidDataException("Dachkante fehlt · "+wall.Id);
        return area/length;
    }
}
