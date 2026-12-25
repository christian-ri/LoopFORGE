using System.Globalization;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public record PlanRegion(RegionSource Source,string TypeName,Point[] Boundary);
public record ZoneSnapshot(string ViewId,string LevelId,PlanRegion[] Regions);

public static class ZoneTransfer
{
    // GEO-003 / GEO-005 / UFH-009. Work in the same project coordinates (m) as the room capture.
    public const string Help="Im Geschossgrundriss gefüllte Bereiche zeichnen. Typnamen: LF-Heizfläche, LF-Randzone-150 "+
        "(Abstand in mm), LF-Zuleitung oder LF-Blindfläche. Rechtwinklig, ohne Löcher oder Überschneidungen.";
    public static bool Recognized(string name)=>name is "LF-Heizfläche" or "LF-Zuleitung" or "LF-Blindfläche" ||
        name.StartsWith("LF-Randzone",StringComparison.Ordinal);

    public static FloorBuilding Propose(FloorBuilding current,ZoneSnapshot snapshot)
    {
        if(current.Plan is not {} plan || current.EnvelopeSource?.LevelId!=snapshot.LevelId ||
            string.IsNullOrWhiteSpace(snapshot.ViewId))
            throw new InvalidDataException("Zonen im Grundriss des erfassten Geschosses öffnen.");
        if(plan.ZoneViewId!=null && plan.ZoneViewId!=snapshot.ViewId)
            throw new InvalidDataException("Zum Abgleich den ursprünglichen Zonen-Grundriss öffnen.");
        FloorZone Map(PlanRegion region)
        {
            var name=region.TypeName;
            double? pitch=null;
            var kind=name switch
            {
                "LF-Heizfläche"=>FloorZoneKind.Heating,
                "LF-Zuleitung"=>FloorZoneKind.Corridor,
                "LF-Blindfläche"=>FloorZoneKind.Exclusion,
                _=>FloorZoneKind.Perimeter
            };
            if(kind==FloorZoneKind.Perimeter)
            {
                const string prefix="LF-Randzone-";
                if(!name.StartsWith(prefix,StringComparison.Ordinal) ||
                    !int.TryParse(name.AsSpan(prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out int mm) ||
                    mm is <120 or >350)throw new InvalidDataException("Randzone mit 120–350 mm angeben, z. B. LF-Randzone-150.");
                pitch=mm/1000d;
            }
            var loop=RoomContour.Create(region.Boundary);
            var boxes=RoomContour.Panels(loop);
            if(boxes.Length==0)throw new InvalidDataException(name+" · Rechtwinkligen Bereich mit mindestens 10 cm breiten Teilflächen zeichnen.");
            string? id=null;
            if(kind!=FloorZoneKind.Corridor)
            {
                var rooms=current.Rooms.Where(r=>boxes.All(b=>
                    Math.Abs(b.Area-r.HeatingAreas.Sum(b.Overlap))<=1e-7)).ToArray();
                if(rooms.Length!=1)throw new InvalidDataException(name+" · "+region.Source.ElementId+
                    " muss vollständig in der lichten Fläche eines erfassten Raums liegen.");
                id=rooms[0].Id;
            }
            else if(!current.Rooms.Any(r=>r.Outline.Any(b=>boxes.Any(p=>p.Overlap(b)>0))))
                throw new InvalidDataException("Zuleitung außerhalb der erfassten Räume.");
            return new("LF-"+region.Source.ElementId,kind,RoomContour.Bounds(loop),id,pitch){Contour=loop,Region=region.Source};
        }
        var imported=snapshot.Regions.OrderBy(x=>x.Source.ElementId,StringComparer.Ordinal).Select(Map).ToArray();
        var candidate=current with {Plan=plan with {ZoneViewId=imported.Length==0?null:snapshot.ViewId,
            Zones=[..plan.Zones.Where(z=>z.Region==null),..imported]}};
        BuildingFloor.Preview(candidate);
        return candidate;
    }

    public static bool Current(FloorBuilding project,ZoneSnapshot snapshot)
    {
        if(project.Plan?.ZoneViewId==null && project.Plan?.Zones.Any(x=>x.Region!=null)!=true)return true;
        var proposed=Propose(project,snapshot);
        return project.Plan?.ZoneViewId==proposed.Plan?.ZoneViewId &&
            JsonSerializer.Serialize(project.Plan?.Zones.Where(x=>x.Region!=null))==
            JsonSerializer.Serialize(proposed.Plan?.Zones.Where(x=>x.Region!=null));
    }
}
