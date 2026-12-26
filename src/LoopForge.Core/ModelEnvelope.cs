using System.Security.Cryptography;
using System.Text;

namespace LoopForge.Core;

public record ModelPart(string Id, string Revision, string Category, string TypeId, string TypeRevision, string Name)
{
    public string? ParentWallId { get; init; }
}
public record ModelEdge(string RoomId, Point Start, Point End, ModelPart? Host, bool Exterior, double? WidthM);
public record ModelFace(string RoomId, string Side, double AreaM2, ModelPart? Host);
public record ModelLayer(string MaterialId,string Material,string Revision,double ThicknessM,double? ConductivityWMK);
public record OpeningSource(OpeningKind Kind,Point Centre,double? WidthM,double? HeightM,double? SillM);
public record ConstructionSource(string ElementId,string TypeId,string Name,double? UWm2K,ModelLayer[] Layers,OpeningSource? Opening);
public sealed record HostRoom(string Id,string UniqueId,string Revision,double HeightM,PlanBox[] Outline,PlanBox[] Clear);
public sealed record HostWall(string Id,string UniqueId,string RoomId,string? AdjacentId,Point Start,Point End,WallForm Form,double? HeightM);
public sealed record HostFrame(string LevelRevision,double ElevationM,HostRoom[] Rooms,HostWall[] Walls);
public record ModelEnvelope(string LevelId, ModelEdge[] Edges, ModelFace[] Faces, ModelPart[] Inserts)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ConstructionSource[]? Constructions { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HostFrame? Frame {get;init;}
}
public record EnvelopeAreas(double ExteriorM2, double SharedM2, double OpeningM2, double TopM2,
    double BottomM2, double UnassignedM2, double ExteriorConductanceWK, int UnresolvedSegments);

public static class ModelEnvelopeAnalysis
{
    static string Key(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..20];

    // Revit centre boundaries coincide for neighbouring rooms. Split longer edges at T junctions.
    public static FloorBuilding Attach(FloorBuilding input, ModelEnvelope source)
    {
        if(input.Plan!=null || input.Rooms.Length==0 || string.IsNullOrWhiteSpace(source.LevelId) ||
            source.Edges.Length>1200 || source.Edges.Any(e=>!input.Rooms.Any(r=>r.Id==e.RoomId) ||
                !double.IsFinite(BuildingGeometry.Distance(e.Start,e.End)) || e.Start==e.End) ||
            source.Faces.Any(f=>!input.Rooms.Any(r=>r.Id==f.RoomId) || !Validation.Positive(f.AreaM2)))
            throw new InvalidDataException("Ungültige oder zu umfangreiche Revit-Raumgrenzen.");
        var seed=BuildingGeometry.FromLegacy(input);
        var types=seed.WallTypes.ToList();
        var walls=new List<PlanWall>();
        var vertices=source.Edges.SelectMany(e=>new[]{e.Start,e.End}).Distinct().ToArray();
        var pieces=new Dictionary<(Point A,Point B),List<ModelEdge>>();
        foreach(var edge in source.Edges)
        {
            var points=vertices.Where(p=>RoomContour.On(p,edge.Start,edge.End))
                .OrderBy(p=>p.X).ThenBy(p=>p.Y).ToArray();
            foreach(var pair in points.Zip(points.Skip(1)))
            {
                if(!pieces.TryGetValue(pair,out var owners))pieces.Add(pair,owners=[]);
                owners.Add(edge);
            }
        }
        foreach(var ((a,b),owners) in pieces)
        {
            var first=owners.OrderBy(e=>e.RoomId,StringComparer.Ordinal).First();
            if(first.Host is not { Category:"Wall" } host || BuildingGeometry.Distance(a,b)<.01)continue;
            bool shared=owners.Count==2 && owners[0].RoomId!=owners[1].RoomId &&
                owners.All(e=>e.Host?.Id==host.Id);
            if(!shared && (owners.Count!=1 || !first.Exterior))continue;
            string? other=shared?owners.Single(e=>e.RoomId!=first.RoomId).RoomId:null;
            var category=shared?WallCategory.Interior:WallCategory.Exterior;
            var template=seed.WallTypes.First(t=>t.Category==category);
            string typeId="T-"+Key(host.TypeId+category);
            if(types.All(t=>t.Id!=typeId))
                types.Add(new(typeId,category,template.Assembly with { Name=host.Name+" · Annahme" }));
            string id="W-"+Key(FormattableString.Invariant($"{host.Id}|{a.X:R}|{a.Y:R}|{b.X:R}|{b.Y:R}"));
            walls.Add(new(id,typeId,first.RoomId,other,a,b){ModelHostId=host.Id});
        }
        var building=input with { EnvelopeSource=source,Plan=seed with {WallTypes=[..types],Walls=[..walls]} };
        BuildingFloor.Preview(building);
        return building;
    }

    public static Dictionary<string,EnvelopeAreas> Analyze(FloorBuilding building)
    {
        var plan=BuildingGeometry.FromLegacy(building);
        var issues=EnvelopeReview.Inspect(building);
        var faces=building.EnvelopeSource?.Faces??[];
        var results=new Dictionary<string,EnvelopeAreas>();
        foreach(var room in building.Rooms)
        {
            double outside=0,shared=0,openings=0,conductance=0;
            foreach(var wall in plan.Walls.Where(w=>w.Form!=WallForm.Partition &&
                (w.RoomId==room.Id || w.AdjacentId==room.Id)))
            {
                var other=wall.AdjacentId==room.Id?wall.RoomId:wall.AdjacentId;
                double height=other==null?room.HeightM:Math.Min(room.HeightM,building.Rooms.Single(r=>r.Id==other).HeightM);
                double area=BuildingGeometry.Distance(wall.Start,wall.End)*(wall.HeightM??height);
                var hosted=plan.Openings.Where(o=>o.WallId==wall.Id).ToArray();
                double cut=hosted.Sum(o=>o.WidthM*o.HeightM);
                openings+=cut;
                if(other==null)
                {
                    outside+=area-cut;
                    double resistance=plan.WallTypes.Single(t=>t.Id==wall.TypeId).Assembly.Resistance;
                    conductance+=(area-cut)/resistance+hosted.Sum(o=>o.WidthM*o.HeightM*o.U);
                }
                else shared+=area-cut;
            }
            double Area(string side)=>faces.Where(f=>f.RoomId==room.Id && f.Side==side && f.Host!=null).Sum(f=>f.AreaM2);
            results.Add(room.Id,new(outside,shared,openings,Area("Top"),Area("Bottom"),
                faces.Where(f=>f.RoomId==room.Id && f.Host==null).Sum(f=>f.AreaM2),conductance,issues.Count(i=>i.RoomId==room.Id)));
        }
        return results;
    }
}
