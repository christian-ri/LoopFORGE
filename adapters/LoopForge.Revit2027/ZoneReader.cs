using System.IO;
using Autodesk.Revit.DB;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

internal static class ZoneReader
{
    internal static ZoneSnapshot Read(Document doc)
    {
        if(doc.ActiveView is not ViewPlan view || view.GenLevel is not {} level ||
            view.ViewType is not (ViewType.FloorPlan or ViewType.EngineeringPlan))
            throw new InvalidDataException("Für die Zonen einen Geschossgrundriss öffnen.");
        var areas=new List<PlanRegion>();
        using var elements=new FilteredElementCollector(doc);
        foreach(var region in elements.OwnedByView(view.Id).OfClass(typeof(FilledRegion)).Cast<FilledRegion>())
        {
            var type=doc.GetElement(region.GetTypeId());
            if(type==null || !ZoneTransfer.Recognized(type.Name))continue;
            var loops=region.GetBoundaries();
            if(loops.Count!=1 || loops[0].Any(curve=>curve is not Line))
                throw new InvalidDataException($"{type.Name} · Bereich {region.Id} mit genau einer Kontur aus Geraden zeichnen.");
            var boundary=loops[0].Select(c=>BuildingCommand.PlanPoint(c.GetEndPoint(0))).ToArray();
            areas.Add(new(new(region.UniqueId,region.VersionGuid.ToString(),type.UniqueId,type.VersionGuid.ToString()),
                type.Name,boundary));
        }
        return new(view.UniqueId,level.UniqueId,[..areas]);
    }

    internal static void Check(Document document,FloorBuilding project)
    {
        if(project.Plan?.ZoneViewId==null && project.Plan?.Zones.Any(x=>x.Region!=null)!=true)return;
        if(!ZoneTransfer.Current(project,Read(document)))
            throw new InvalidDataException("Zonen geändert. Unter „Planung öffnen“ die Zonen erneut einlesen und eine Kopie speichern.");
    }
}
