using System.Security.Cryptography;
using System.Text.Json;
using LoopForge.Core;

namespace LoopForge.Application;

public sealed record GeometryUpdate(FloorBuilding Candidate,string[] AffectedRooms,string[] Changes);
public sealed record WriteField(string Element,string Revision,string Name,string Previous,string Proposed);
public static class ModelSync
{
    // BIM-12, GEO-001/002. Model geometry is immutable. Local assumptions and zoning remain editable.
    public static FloorBuilding Bind(FloorBuilding building,string levelRevision,double elevationM)
    {
        if(building.EnvelopeSource is not {} envelope || string.IsNullOrWhiteSpace(building.SourceDocument) ||
            string.IsNullOrWhiteSpace(levelRevision) || !double.IsFinite(elevationM) ||
            building.Rooms.Any(r=>string.IsNullOrWhiteSpace(r.ModelElement)||string.IsNullOrWhiteSpace(r.ModelRevision)) ||
            building.Rooms.DistinctBy(r=>r.ModelElement).Count()!=building.Rooms.Length)
            throw new InvalidDataException("Revit-Zuordnung oder Versionsstand unvollständig.");
        var rooms=building.Rooms.Select(r=>new HostRoom(r.Id,r.ModelElement!,r.ModelRevision!,r.HeightM,
            [..r.Outline],[..r.HeatingAreas])).OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        return building with {EnvelopeSource=envelope with {Frame=new(levelRevision,elevationM,rooms,HostWalls(building))}};
    }

    static HostWall[] HostWalls(FloorBuilding p)=>(p.Plan?.Walls??[]).Where(w=>w.ModelHostId!=null)
        .Select(w=>new HostWall(w.Id,w.ModelHostId!,w.RoomId,w.AdjacentId,w.Start,w.End,w.Form,w.HeightM))
        .OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();

    public static void CheckGeometry(FloorBuilding building)
    {
        if(building.EnvelopeSource?.Frame is not {} frame)return;
        if(building.Layout?.Levels.Length>1 || building.Rooms.Length!=frame.Rooms.Length ||
            !HostWalls(building).SequenceEqual(frame.Walls))
            throw new InvalidDataException("Revit führt die Geschoss-, Raum- und Wandgeometrie. In Revit bearbeiten und synchronisieren.");
        foreach(var anchor in frame.Rooms)
        {
            var r=building.Rooms.SingleOrDefault(x=>x.Id==anchor.Id);
            if(r==null || r.ModelElement!=anchor.UniqueId || r.ModelRevision!=anchor.Revision ||
                r.HeightM!=anchor.HeightM || r.Contour!=null || !r.Outline.SequenceEqual(anchor.Outline) ||
                r.HeatingAreas.Any(p=>Math.Abs(anchor.Clear.Sum(p.Overlap)-p.Area)>1e-7))
                throw new InvalidDataException($"Raum {anchor.Id} · Revit-Geometrie geändert oder lichte Fläche verlassen. Erneut synchronisieren.");
        }
    }

    // One new snapshot, no overwrite. Retain engineering choices only for identical room identities.
    public static GeometryUpdate Propose(FloorBuilding live,FloorBuilding saved)
    {
        if(live.EnvelopeSource is not {Frame:{} frame} source || saved.EnvelopeSource is not {} old ||
            source.LevelId!=old.LevelId || string.IsNullOrWhiteSpace(live.SourceDocument) ||
            live.SourceDocument!=saved.SourceDocument || live.Rooms.Length!=saved.Rooms.Length ||
            saved.Layout?.Levels.Length>1 || saved.Rooms.DistinctBy(r=>r.ModelElement).Count()!=saved.Rooms.Length)
            throw new InvalidDataException("Anderes Dokument, Geschoss oder andere Raumauswahl. Neues Projekt erfassen.");
        CheckGeometry(live);
        var merged=new List<FloorRoom>();
        var affected=new HashSet<string>();
        var changes=new List<string>();
        foreach(var r in live.Rooms)
        {
            var previous=saved.Rooms.SingleOrDefault(x=>x.ModelElement==r.ModelElement && x.Id==r.Id)
                ??throw new InvalidDataException("Andere Raumidentität · "+r.Name);
            if(r.ModelRevision!=previous.ModelRevision || r.HeightM!=previous.HeightM ||
                !r.Outline.SequenceEqual(previous.Outline) || previous.Contour!=null)
            {
                affected.Add(r.Id);
                changes.Add($"{r.Name} · {r.ModelElement} · {previous.ModelRevision} → {r.ModelRevision} · {previous.FloorAreaM2:N2} → {r.FloorAreaM2:N2} m² · {previous.HeightM:G6} → {r.HeightM:G6} m");
            }
            merged.Add(r with {SetpointC=previous.SetpointC,AirChangesPerHour=previous.AirChangesPerHour,
                Finish=previous.Finish,FinishM2KW=previous.FinishM2KW,SurfaceLimitC=previous.SurfaceLimitC,
                RoomTypeId=previous.RoomTypeId,Heating=previous.Heating,SurfaceCharacteristics=previous.SurfaceCharacteristics,FloorSystem=previous.FloorSystem,
                Exchange=previous.Exchange,LoadInputs=previous.LoadInputs});
        }
        // A changed common boundary, construction or insertion can affect either side.
        if(old.Frame?.LevelRevision!=frame.LevelRevision || old.Frame?.ElevationM!=frame.ElevationM ||
            !old.Edges.SequenceEqual(source.Edges) || !old.Faces.SequenceEqual(source.Faces) ||
            !old.Inserts.SequenceEqual(source.Inserts) || !HostWalls(saved).SequenceEqual(frame.Walls) ||
            JsonSerializer.Serialize(old.Constructions)!=JsonSerializer.Serialize(source.Constructions) ||
            old.Frame==null || !old.Frame.Rooms.SelectMany(x=>x.Clear).SequenceEqual(frame.Rooms.SelectMany(x=>x.Clear)))
        {
            affected.UnionWith(live.Rooms.Select(x=>x.Id));
            changes.Add("Geschoss, Hüllflächen, Einbauten oder Schichten neu erfasst. Alle Raumlasten und Netzresultate veraltet.");
        }
        if(affected.Count==0)affected.UnionWith(live.Rooms.Select(r=>r.Id));
        changes.Add("Neue Kopie · Raumwerte und Heizsysteme bleiben. Wandzuordnungen, Öffnungen, Zonen, Verteiler, Unterlage, Geschossaufbau, Anbindelängen und externe Raumlasten werden zurückgesetzt. Zuschläge und Hülle erneut prüfen.");
        var candidate=saved with {Rooms=[..merged],Origin=live.Origin,EnvelopeSource=source,ReviewedModelAssumptions=false,
            Plan=live.Plan,Partitions=live.Partitions,Layout=live.Layout,Manifold=live.Manifold,Underlay=null,DistributionLeads=null};
        CheckGeometry(candidate);
        return new(candidate,[..affected.Order(StringComparer.Ordinal)],[..changes]);
    }

    // BIM-13. Validate the entire approved set before the first parameter mutation.
    public static void RequireUnchanged(WriteField[] preview,WriteField[] observed)
    {
        if(preview.Length!=observed.Length || preview.Any(x=>string.IsNullOrWhiteSpace(x.Element) ||
            string.IsNullOrWhiteSpace(x.Name) || string.IsNullOrWhiteSpace(x.Revision)) ||
            preview.DistinctBy(x=>(x.Element,x.Name)).Count()!=preview.Length ||
            !preview.ToHashSet().SetEquals(observed))
            throw new InvalidDataException("Schreibkonflikt · Parameter, Ziel oder Revision seit der Vorschau geändert. Erneut prüfen.");
    }

    // Check parameter readback before assimilating the transaction group. The revision
    // may advance during the write. Identity, field name and exact value must match.
    public static void RequireWritten(WriteField[] preview,WriteField[] readback)
    {
        var expected=preview.Select(x=>(x.Element,x.Name,x.Proposed)).ToHashSet();
        if(preview.Length==0 || expected.Count!=preview.Length || readback.Length!=preview.Length ||
            preview.DistinctBy(x=>(x.Element,x.Name)).Count()!=preview.Length ||
            !expected.SetEquals(readback.Select(x=>(x.Element,x.Name,x.Previous))))
            throw new InvalidDataException("Schreibkonflikt · Rücklesewert stimmt nicht mit der Vorschau überein.");
    }

    public static string Revision(FloorBuilding building)=>Convert.ToHexString(SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(new {building.SourceDocument,building.EnvelopeSource,
            building.Plan?.ZoneViewId,Regions=building.Plan?.Zones.Where(x=>x.Region!=null)
                .Select(x=>x.Region!).OrderBy(x=>x.ElementId,StringComparer.Ordinal).ToArray()??[]},Engine.Json)));
}

// PHY-002. Advisory same-user invalidation only. Absence of a notice never verifies a live model.
public sealed class ModelNotices(string directory)
{
    public static ModelNotices Local {get;}=new(Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"LoopFORGE","revisions"));
    string FileName(string revision)
    {
        if(revision.Length!=64 || !revision.All(char.IsAsciiHexDigit))throw new InvalidDataException("Ungültige Modellrevision.");
        return Path.Combine(directory,revision+".stale");
    }
    public void Mark(string revision,IEnumerable<string> rooms)
    {
        Directory.CreateDirectory(directory);
        var file=FileName(revision);
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllText(temp,string.Join(", ",rooms.Distinct().Order(StringComparer.Ordinal)));
        File.Move(temp,file,true);
    }
    public void Revalidated(string revision){var file=FileName(revision);if(File.Exists(file))File.Delete(file);}
    public void Check(FloorBuilding project)
    {
        if(project.EnvelopeSource?.Frame==null)return;
        var file=FileName(ModelSync.Revision(project));
        if(File.Exists(file))
            throw new InvalidDataException("Revit-Modell geändert · Heizlast, Heizflächen und Netz veraltet. In Revit synchronisieren. Betroffene Räume · "+File.ReadAllText(file));
    }
}
