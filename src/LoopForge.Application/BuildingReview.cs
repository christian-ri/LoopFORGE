using LoopForge.Core;

namespace LoopForge.Application;

public static class BuildingReview
{
    // Legacy files did not carry construction evidence. Never silently approve the new data.
    public static FloorBuilding UpgradeEvidence(FloorBuilding captured, FloorBuilding incoming)
    {
        if(captured.EnvelopeSource is not { Constructions:not null } source ||
            incoming.EnvelopeSource is not { Constructions:null })return incoming;
        MatchSnapshot(captured with {EnvelopeSource=source with {Constructions=null}},incoming);
        return incoming with {EnvelopeSource=source,ReviewedModelAssumptions=false};
    }

    public static void MatchSnapshot(FloorBuilding captured,FloorBuilding incoming)
    {
        if(string.IsNullOrWhiteSpace(captured.SourceDocument)||captured.SourceDocument!=incoming.SourceDocument)
            throw new InvalidDataException("Die Studie gehört zu einem anderen Revit-Modell.");
        if(captured.EnvelopeSource is {} source &&
            (incoming.EnvelopeSource is not {} saved || saved.LevelId!=source.LevelId ||
             System.Text.Json.JsonSerializer.Serialize(source.Frame)!=System.Text.Json.JsonSerializer.Serialize(saved.Frame) ||
             !saved.Edges.SequenceEqual(source.Edges) || !saved.Faces.SequenceEqual(source.Faces) ||
             !saved.Inserts.SequenceEqual(source.Inserts) ||
             System.Text.Json.JsonSerializer.Serialize(source.Constructions)!=System.Text.Json.JsonSerializer.Serialize(saved.Constructions)))
            throw new InvalidDataException("Bauteile oder Raumgrenzen geändert. Geschoss erneut aus Revit erfassen.");
        ModelSync.CheckGeometry(incoming);
        var ids=captured.Rooms.ToDictionary(r=>r.Id);
        if(incoming.Rooms.Length!=ids.Count||incoming.Rooms.Select(r=>r.Id).Distinct().Count()!=ids.Count)
            throw new InvalidDataException("Die Raumauswahl stimmt nicht mit der gespeicherten Studie überein.");
        foreach(var room in incoming.Rooms)
        {
            if(!ids.TryGetValue(room.Id,out var prior)||room.ModelElement!=prior.ModelElement)
                throw new InvalidDataException($"{room.Name} · Andere Raumzuordnung. Dieselben Revit-Räume auswählen.");
            if(room.ModelRevision!=prior.ModelRevision)
                throw new InvalidDataException($"{room.Name} · Revit-Raum wurde geändert. Räume erneut erfassen.");
            if(!room.Outline.SequenceEqual(prior.Outline))
                throw new InvalidDataException($"{room.Name} · Der Grundriss weicht von Revit ab. Raumkontur prüfen.");
            if(!SameHeight(prior,room.HeightM))
                throw new InvalidDataException($"{room.Name} · Abweichende Raumhöhe. Revit {prior.HeightM:R} m, Datei {room.HeightM:R} m. Höhe im Desktop prüfen.");
        }
    }

    // BIM-07: older Desktop forms re-parsed the G10 display on unrelated edits.
    // Accept only that representation one binary64 step away, never a geometric tolerance.
    static bool SameHeight(FloorRoom captured,double saved)
    {
        double height=captured.HeightM;
        if(height==saved)return true;
        if(string.IsNullOrWhiteSpace(captured.ModelElement)||string.IsNullOrWhiteSpace(captured.ModelRevision)||
           !double.IsFinite(height)||height<=0 || (saved!=Math.BitIncrement(height) && saved!=Math.BitDecrement(height)))
            return false;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        return saved==double.Parse(height.ToString("G10",culture),culture);
    }
}
