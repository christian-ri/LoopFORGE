using LoopForge.Core;

namespace LoopForge.Application;

public static class BuildingReview
{
    public static void MatchSnapshot(FloorBuilding captured,FloorBuilding incoming)
    {
        if(string.IsNullOrWhiteSpace(captured.SourceDocument)||captured.SourceDocument!=incoming.SourceDocument)
            throw new InvalidDataException("Die Studie gehört zu einem anderen Revit-Modell.");
        if(captured.EnvelopeSource is {} source &&
            (incoming.EnvelopeSource is not {} saved || saved.LevelId!=source.LevelId ||
             !saved.Edges.SequenceEqual(source.Edges) || !saved.Faces.SequenceEqual(source.Faces) ||
             !saved.Inserts.SequenceEqual(source.Inserts)))
            throw new InvalidDataException("Bauteile oder Raumgrenzen geändert. Geschoss erneut aus Revit erfassen.");
        var ids=captured.Rooms.ToDictionary(r=>r.Id);
        if(incoming.Rooms.Length!=ids.Count||incoming.Rooms.Select(r=>r.Id).Distinct().Count()!=ids.Count)
            throw new InvalidDataException("Die Raumauswahl stimmt nicht mit der gespeicherten Studie überein.");
        foreach(var room in incoming.Rooms)
            if(!ids.TryGetValue(room.Id,out var prior)||room.ModelRevision!=prior.ModelRevision||
                room.ModelElement!=prior.ModelElement||!room.Outline.SequenceEqual(prior.Outline)||room.HeightM!=prior.HeightM)
                throw new InvalidDataException("Raumdaten haben sich geändert. Revit-Räume erneut erfassen: "+room.Name);
    }
}
