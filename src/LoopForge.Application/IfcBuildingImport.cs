using System.Text.Json;
using LoopForge.Core;
using LoopForge.Exchange;

namespace LoopForge.Application;

// BIM-14. Convert source relationships to a new editable project, never a Revit document.
public static class IfcBuildingImport
{
    const double Epsilon=1e-8;
    static string Key(string globalId)=>globalId.Replace('$','.');

    public static FloorBuilding Read(string path)
    {
        var source=Ifc.Capture(path);
        var notes=source.Warnings.ToList();
        var links=new List<IfcLink>();
        var objects=source.Elements;
        var spaces=objects.Where(o=>o.Kind=="Space").ToLookup(o=>o.StoreyId);
        var levels=objects.Where(o=>o.Kind=="Storey" && spaces.Contains(o.GlobalId)).OrderBy(o=>o.BaseM).ToArray();
        if(levels.DistinctBy(o=>o.BaseM).Count()!=levels.Length)
            throw new InvalidDataException("Mehrere belegte IFC-Geschosse auf gleicher Höhe. Gebäude einzeln exportieren.");
        var building=BuildingFloor.Empty(Path.GetFileNameWithoutExtension(path)) with {
            Origin="IFC · "+source.ProjectId+" · "+source.Revision+" · Raum- und Bauteilwerte sind bearbeitbare Startannahmen."};
        var floors=new List<BuildingStorey>();
        for(int i=0;i<levels.Length;i++)
        {
            var level=levels[i];
            var elevation=level.BaseM!.Value;
            string id=elevation==0?BuildingLayout.GroundId:"L-"+Key(level.GlobalId);
            links.Add(new(level.GlobalId,id,id));
            var sources=spaces[level.GlobalId].ToArray();
            if(sources.Length>30)throw new InvalidDataException(level.Name+" · Maximal 30 Räume pro Geschoss.");
            if(sources.Max(o=>o.BaseM)-sources.Min(o=>o.BaseM)>Epsilon)
                throw new InvalidDataException(level.Name+" · Versetzte Raumfußböden im selben Geschoss.");
            if(Math.Abs(sources[0].BaseM!.Value-elevation)>Epsilon)
                notes.Add(level.Name+" · Raumfußboden weicht von der Geschossebene ab. Höhenbezug prüfen.");
            var rooms=sources.Select(s=>{
                var room=FloorRoom.Sketch("R-"+Key(s.GlobalId),s.Name,RoomContour.Create(s.Footprint),s.HeightM!.Value,false);
                if(room.Outline.Length==0)notes.Add(s.Name+" · Kontur erhalten. Rechteckige Verlegeflächen erforderlich.");
                links.Add(new(s.GlobalId,id,room.Id));
                return room;
            }).ToArray();
            var active=building with {Rooms=rooms,Plan=null};
            BuildingFloor.Preview(active);
            var plan=RoomWalls.Rebuild(active);
            var local=objects.Where(e=>e.StoreyId==level.GlobalId || e.StoreyId==null &&
                (e.SpaceIds.Intersect(sources.Select(s=>s.GlobalId)).Any() || levels.Length==1 ||
                 e.BaseM is {} bottom && bottom<=sources[0].BaseM && bottom+e.HeightM>sources[0].BaseM)).ToArray();
            plan=Bind(plan,id,sources,objects,local,building.OpeningUw,links,notes);
            BuildingFloor.Preview(active with {Plan=plan});
            double height=i+1<levels.Length?levels[i+1].BaseM!.Value-elevation:rooms.Max(r=>r.HeightM);
            if(rooms.Any(r=>r.HeightM>height+Epsilon))throw new InvalidDataException(level.Name+" · Raum reicht über das nächste Geschoss.");
            var kind=elevation==0?StoreyKind.Ground:elevation<0?StoreyKind.Basement:StoreyKind.Upper;
            var floor=new BuildingStorey(id,level.Name,kind,elevation,height);
            if(elevation==0)building=building with {Rooms=rooms,Plan=plan};
            else floor=floor with {Draft=new(rooms,[],plan,building.Manifold,null)};
            floors.Add(floor);
        }
        if(objects.Any(o=>o.Kind is "Roof" or "Slab"))
            notes.Add("Dach und Geschossdecken als Quellobjekte erhalten. Dachform, Boden und Wärmeübergänge separat festlegen.");
        var layout=new BuildingLayout([..floors],BuildingLayout.Default().Roof){ChainElevations=true};
        layout.Validate();
        var assigned=links.Select(x=>x.GlobalId).ToHashSet();
        foreach(var o in objects.Where(x=>!assigned.Contains(x.GlobalId)))
            notes.Add($"{o.Name} ({o.GlobalId}) · {o.Kind} nur im Quellverzeichnis. Zuordnung prüfen.");
        var capture=source with {Links=[..links],Warnings=notes.Distinct().ToArray()};
        var candidate=building with {Layout=layout,IfcSource=capture};
        if(JsonSerializer.SerializeToUtf8Bytes(candidate,Engine.Json).Length>4_194_304)
            throw new InvalidDataException("Projekt über 4 MiB. Kleineren IFC-Ausschnitt exportieren.");
        return candidate;
    }

    // Test the full projected rectangle, including its short sides. Bounds alone would also
    // match a crossing, skewed or concave object that cannot supply a wall depth or opening.
    readonly record struct Span(double Start,double End,double Left,double Right)
    {
        public double Depth=>Right-Left;
    }
    static Span? Project(PlanWall axis,IfcElement element)
    {
        if(element.Footprint.Length!=4)return null;
        double length=BuildingGeometry.Distance(axis.Start,axis.End);
        double x=(axis.End.X-axis.Start.X)/length,y=(axis.End.Y-axis.Start.Y)/length;
        var points=element.Footprint.Select(p=>{
            double dx=p.X-axis.Start.X,dy=p.Y-axis.Start.Y;
            return (A:dx*x+dy*y,B:dy*x-dx*y);
        }).ToArray();
        var s=new Span(points.Min(p=>p.A),points.Max(p=>p.A),points.Min(p=>p.B),points.Max(p=>p.B));
        if(s.Depth<=Epsilon || s.End-s.Start<=Epsilon)return null;
        foreach(double a in new[]{s.Start,s.End})
        foreach(double b in new[]{s.Left,s.Right})
            if(!points.Any(p=>Math.Abs(p.A-a)<=Epsilon && Math.Abs(p.B-b)<=Epsilon))return null;
        return s;
    }

    static BuildingPlan Bind(BuildingPlan plan,string level,IfcElement[] spaces,IfcElement[] all,IfcElement[] local,
        double openingU,List<IfcLink> links,List<string> notes)
    {
        var rooms=spaces.ToDictionary(s=>"R-"+Key(s.GlobalId));
        var types=plan.WallTypes.ToList();
        var walls=new List<PlanWall>();
        var hosts=new Dictionary<string,List<PlanWall>>();
        var candidates=local.Where(o=>o.Kind=="Wall" && o.Footprint.Length==4).ToArray();
        double floor=spaces[0].BaseM!.Value;
        foreach(var wall in plan.Walls)
        {
            double length=BuildingGeometry.Distance(wall.Start,wall.End);
            var matches=candidates.Where(e=>e.BaseM<=floor+Epsilon && e.BaseM+e.HeightM>floor+Epsilon &&
                (e.SpaceIds.Length==0 || e.SpaceIds.Contains(rooms[wall.RoomId].GlobalId) ||
                    wall.AdjacentId is {} other && e.SpaceIds.Contains(rooms[other].GlobalId)) &&
                Project(wall,e) is {} p && p.Start<=Epsilon && p.End>=length-Epsilon &&
                p.Left<=Epsilon && p.Right>=-Epsilon && p.Depth<=2 && p.Depth<p.End-p.Start).ToArray();
            if(matches.Length==1)
            {
                if(!hosts.TryGetValue(matches[0].GlobalId,out var faces))hosts.Add(matches[0].GlobalId,faces=[]);
                faces.Add(wall);
            }
            else
            {
                walls.Add(wall);
                if(matches.Length>1)notes.Add(wall.Id+" · Mehrere mögliche IFC-Wände. Wandtyp prüfen.");
            }
        }
        int derived=walls.Count;
        if(derived>0)notes.Add($"{level} · {derived} Wandabschnitte aus Raumkanten abgeleitet. Außen- und Innenzuordnung prüfen.");
        var apertures=new List<WallOpening>();
        foreach(var host in candidates.Where(o=>hosts.ContainsKey(o.GlobalId)))
        {
            var faces=SplitFaces(hosts[host.GlobalId]);
            var target=new List<PlanWall>();
            while(faces.Count>0)
            {
                var face=faces[0];faces.RemoveAt(0);
                double depth=Project(face,host)!.Value.Depth;
                var mate=faces.FirstOrDefault(b=>Paired(face,b,depth));
                if(mate!=null)
                {
                    faces.Remove(mate);
                    var v=new Point((face.Start.X-mate.Start.X)/2,(face.Start.Y-mate.Start.Y)/2);
                    var middle=face with {Start=new(face.Start.X-v.X,face.Start.Y-v.Y),
                        End=new(face.End.X-v.X,face.End.Y-v.Y),AdjacentId=mate.RoomId,FaceOffsetM=v,FromContour=false};
                    face=middle;
                }
                var category=face.AdjacentId==null?WallCategory.Exterior:WallCategory.Interior;
                var type=types.FirstOrDefault(t=>t.Category==category && t.SourceDepthM is {} d && Math.Abs(d-depth)<=Epsilon &&
                    t.Assembly.Name==host.Name+" · Annahme");
                if(type==null)
                {
                    var template=types.First(t=>t.Category==category);
                    if(types.Count==64)throw new InvalidDataException("Maximal 64 Wandtypen je Geschoss.");
                    type=new("T-"+Key(host.GlobalId)+"-"+category,category,template.Assembly with {Name=host.Name+" · Annahme"})
                        {SourceDepthM=depth};
                    types.Add(type);
                }
                var bound=face with {TypeId=type.Id};
                walls.Add(bound);target.Add(bound);
                links.Add(new(host.GlobalId,level,bound.Id));
            }
            if(host.SpaceIds.Intersect(spaces.Select(s=>s.GlobalId)).Count()>1 && target.Any(t=>t.AdjacentId==null))
                notes.Add(host.Name+" · Außenanteile an einer Wand mit mehreren Raumbezügen prüfen.");
            foreach(var hole in all.Where(o=>o.Kind=="Opening" && o.HostId==host.GlobalId))
            {
                var inserts=all.Where(o=>o.HostId==hole.GlobalId && o.Kind is "Door" or "Window").ToArray();
                if(inserts.Length!=1)continue;
                var fill=inserts.Single();
                var shape=hole.Footprint.Length>0?hole:fill;
                if(shape.BaseM is not double bottom || shape.HeightM is not double height)continue;
                var options=new List<WallOpening>();
                foreach(var wall in target)
                {
                    if(Project(wall,shape) is not {} p || Project(wall,host) is not {} solid ||
                        p.Left>=solid.Right || p.Right<=solid.Left || p.Start< -Epsilon ||
                        p.End>BuildingGeometry.Distance(wall.Start,wall.End)+Epsilon)continue;
                    double limit=rooms[wall.RoomId].HeightM!.Value;
                    if(wall.AdjacentId!=null)limit=Math.Min(limit,rooms[wall.AdjacentId].HeightM!.Value);
                    if(bottom<floor-Epsilon || bottom-floor+height>limit+Epsilon)continue;
                    options.Add(new("O-"+Key(fill.GlobalId),wall.Id,fill.Kind=="Door"?OpeningKind.Door:OpeningKind.Window,
                        Math.Max(0,p.Start),p.End-p.Start,height,openingU){SillM=Math.Max(0,bottom-floor)});
                }
                if(options.Count!=1)continue;
                apertures.Add(options[0]);
                links.Add(new(hole.GlobalId,level,options[0].Id));links.Add(new(fill.GlobalId,level,options[0].Id));
            }
        }
        foreach(var item in all.Where(o=>o.Kind is "Slab" or "Roof"))
            foreach(var room in rooms.Where(r=>item.SpaceIds.Contains(r.Value.GlobalId)))
                links.Add(new(item.GlobalId,level,room.Key));
        return plan with {Walls=[..walls],WallTypes=[..types],Openings=[..apertures]};
    }

    // GEO-002. Split long clear faces at the ends of opposite rooms before pairing.
    static List<PlanWall> SplitFaces(List<PlanWall> faces)
    {
        var result=new List<PlanWall>();
        foreach(var wall in faces)
        {
            if(wall.AdjacentId!=null){result.Add(wall);continue;}
            double length=BuildingGeometry.Distance(wall.Start,wall.End);
            double Distance(Point p)=>((p.X-wall.Start.X)*(wall.End.X-wall.Start.X)+
                (p.Y-wall.Start.Y)*(wall.End.Y-wall.Start.Y))/length;
            var cuts=faces.SelectMany(f=>new[]{Distance(f.Start),Distance(f.End)})
                .Where(x=>x>Epsilon && x<length-Epsilon).Order().ToArray();
            if(cuts.Length==0){result.Add(wall);continue;}
            double previous=0;
            foreach(double cut in cuts.Append(length))
            {
                if(cut-previous<=Epsilon)continue;
                var start=BuildingGeometry.Along(wall,previous);
                var end=BuildingGeometry.Along(wall,cut);
                result.Add(wall with {Id=RoomWalls.SegmentId(start,end),Start=start,End=end});
                previous=cut;
            }
        }
        return result;
    }

    static bool Paired(PlanWall a,PlanWall b,double depth)
    {
        if(a.RoomId==b.RoomId || a.AdjacentId!=null || b.AdjacentId!=null)return false;
        double dx=a.Start.X-b.Start.X,dy=a.Start.Y-b.Start.Y;
        return Math.Abs(BuildingGeometry.Distance(a.Start,b.Start)-depth)<=Epsilon &&
            Math.Abs(a.End.X-b.End.X-dx)<=Epsilon && Math.Abs(a.End.Y-b.End.Y-dy)<=Epsilon &&
            Math.Abs(dx*(a.End.X-a.Start.X)+dy*(a.End.Y-a.Start.Y))<=Epsilon;
    }
}
