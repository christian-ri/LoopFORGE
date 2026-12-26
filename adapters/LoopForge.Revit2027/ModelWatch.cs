using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Events;
using LoopForge.Application;
using LoopForge.Core;

namespace LoopForge.Revit2027;

// BIM-12. Autodesk DocumentChanged is read-only. Track IDs and notify the local client.
// https://help.autodesk.com/cloudhelp/2027/ENU/Revit-API-MainReference/files/html/f7acc5b4-a1b4-12ca-802b-0ee78942589e.htm
internal static class ModelWatch
{
    sealed record Watch(string Revision,long Level,Dictionary<long,HashSet<string>> Dependencies,string[] Rooms);
    static readonly ConditionalWeakTable<Document,Dictionary<string,Watch>> Active=new();

    internal static void Track(Document doc,FloorBuilding building)
    {
        var source=building.EnvelopeSource!;
        var index=new Dictionary<long,HashSet<string>>();
        var rooms=building.Rooms.Select(x=>x.Id).ToArray();
        void Add(Element? element,IEnumerable<string> affected)
        {
            if(element==null)return;
            if(!index.TryGetValue(element.Id.Value,out var targets))index.Add(element.Id.Value,targets=[]);
            targets.UnionWith(affected);
        }
        var level=doc.GetElement(source.LevelId);
        Add(level,rooms);
        foreach(var room in building.Rooms)Add(doc.GetElement(room.ModelElement!),[room.Id]);
        foreach(var part in source.Edges.Select(x=>x.Host).Concat(source.Faces.Select(x=>x.Host))
            .Concat(source.Inserts).OfType<ModelPart>().DistinctBy(x=>x.Id))
        {
            string key=part.ParentWallId??part.Id;
            var owners=source.Edges.Where(x=>x.Host?.Id==key).Select(x=>x.RoomId)
                .Concat(source.Faces.Where(x=>x.Host?.Id==key).Select(x=>x.RoomId)).Distinct().ToArray();
            if(owners.Length==0)owners=rooms;
            Add(doc.GetElement(part.Id),owners);
            Add(doc.GetElement(part.TypeId),owners);
            foreach(var layer in source.Constructions?.FirstOrDefault(x=>x.ElementId==part.Id)?.Layers??[])
            {
                if(string.IsNullOrEmpty(layer.MaterialId))continue;
                if(doc.GetElement(layer.MaterialId) is not Material material)continue;
                Add(material,owners);
                Add(doc.GetElement(material.ThermalAssetId),owners);
            }
        }
        if(building.Plan?.ZoneViewId!=null && doc.ActiveView is ViewPlan plan && plan.GenLevel?.Id==level.Id)
        {
            using var elements=new FilteredElementCollector(doc);
            foreach(var region in elements.OwnedByView(plan.Id).OfClass(typeof(FilledRegion)))
            {
                Add(region,rooms);
                Add(doc.GetElement(region.GetTypeId()),rooms);
            }
        }
        var revision=ModelSync.Revision(building);
        Active.GetOrCreateValue(doc)[revision]=new(revision,level.Id.Value,index,rooms);
        ModelNotices.Local.Revalidated(revision);
    }

    internal static void Changed(object? sender,DocumentChangedEventArgs args)
    {
        try
        {
            var doc=args.GetDocument();
            if(!Active.TryGetValue(doc,out var watches))return;
            var changed=args.GetDeletedElementIds().Concat(args.GetModifiedElementIds()).Select(x=>x.Value).ToArray();
            foreach(var watch in watches.Values.ToArray())
            {
                var affected=changed.Where(watch.Dependencies.ContainsKey).SelectMany(id=>watch.Dependencies[id]).ToHashSet();
                foreach(var id in args.GetAddedElementIds())
                {
                    var e=doc.GetElement(id);
                    if(e is not null && (e.LevelId.Value==watch.Level || e.LevelId==ElementId.InvalidElementId) &&
                        (e is SpatialElement or HostObject or FilledRegion || e.Category?.Id.Value is
                             (long)BuiltInCategory.OST_Windows or (long)BuiltInCategory.OST_Doors))
                        affected.UnionWith(watch.Rooms);
                }
                if(affected.Count==0)continue;
                ModelNotices.Local.Mark(watch.Revision,affected);
                watches.Remove(watch.Revision);
            }
        }
        catch(Exception ex)
        {
            // A notification failure cannot authorize a write. Every command independently recaptures.
            System.Diagnostics.Trace.TraceWarning("LoopFORGE revision notice: "+ex.Message);
        }
    }
}
