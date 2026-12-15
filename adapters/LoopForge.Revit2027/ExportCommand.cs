using System.IO;
using System.Text.Json;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using LoopForge.Core;
using Microsoft.Win32;

namespace LoopForge.Revit2027;

[Transaction(TransactionMode.ReadOnly)]
public sealed class ExportCommand : IExternalCommand
{
    private static double Metres(double value) => UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.Meters);
    private static string Key(Connector c) => $"{c.Owner.UniqueId}:{c.Id}";
    private static bool Piping(Connector c) => c.Domain == Domain.DomainPiping &&
        c.ConnectorType is ConnectorType.End or ConnectorType.Curve or ConnectorType.Physical;

    private static IEnumerable<Port> Read(Element element)
    {
        var manager = element switch
        {
            MEPCurve curve => curve.ConnectorManager,
            FamilyInstance instance => instance.MEPModel?.ConnectorManager,
            FabricationPart part => part.ConnectorManager,
            _ => null
        };
        if (manager == null) yield break;
        foreach (Connector c in manager.Connectors)
        {
            if (!Piping(c)) continue;
            var point = c.Origin;
            string[] peers = c.IsConnected ? c.AllRefs.Cast<Connector>()
                .Where(r => Piping(r) && r.Owner.UniqueId != element.UniqueId && c.IsConnectedTo(r))
                .Select(Key).Distinct().Order(StringComparer.Ordinal).ToArray() : [];
            yield return new(Key(c), element.UniqueId, element.Category?.Name ?? "",
                Metres(point.X), Metres(point.Y), Metres(point.Z), peers);
        }
    }

    private static ModelObject Context(Element e,Transform transform,string? link)
    {
        var box=e.get_BoundingBox(null);
        var corners=new List<Position>();
        if (box!=null)
            foreach(var x in new[]{box.Min.X,box.Max.X})
            foreach(var y in new[]{box.Min.Y,box.Max.Y})
            foreach(var z in new[]{box.Min.Z,box.Max.Z})
            {
                var point=transform.OfPoint(box.Transform.OfPoint(new XYZ(x,y,z)));
                corners.Add(new(Metres(point.X),Metres(point.Y),Metres(point.Z)));
            }
        return new(e.UniqueId,e.VersionGuid.ToString(),e.Category?.Name??"",e.Name??"",[..corners],link);
    }

    private static IEnumerable<ModelObject> SelectedContext(Element element)
    {
        yield return Context(element,Transform.Identity,null);
        if(element is not RevitLinkInstance instance || instance.GetLinkDocument() is not Document linked) yield break;
        var filter=new ElementMulticategoryFilter(new List<BuiltInCategory> {
            BuiltInCategory.OST_Rooms,BuiltInCategory.OST_MEPSpaces,BuiltInCategory.OST_Walls,
            BuiltInCategory.OST_Windows,BuiltInCategory.OST_Doors,BuiltInCategory.OST_Floors,
            BuiltInCategory.OST_StructuralColumns,BuiltInCategory.OST_Furniture,
            BuiltInCategory.OST_MechanicalEquipment,BuiltInCategory.OST_PipeAccessory });
        foreach(var child in new FilteredElementCollector(linked).WherePasses(filter).WhereElementIsNotElementType())
            yield return Context(child,instance.GetTotalTransform(),instance.UniqueId);
    }

    public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
    {
        var ui = commandData.Application.ActiveUIDocument;
        if (ui == null || ui.Document.IsFamilyDocument) return Result.Cancelled;
        try
        {
            var ids = ui.Selection.GetElementIds();
            if (ids.Count == 0)
            {
                TaskDialog.Show("LoopFORGE", "Select the piping elements to export first.");
                return Result.Cancelled;
            }
            var doc = ui.Document;
            var ports = ids.Select(id => doc.GetElement(id)).OfType<Element>().SelectMany(Read)
                .OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
            var context=ids.Select(id=>doc.GetElement(id)).OfType<Element>().SelectMany(SelectedContext)
                .OrderBy(o=>o.Link,StringComparer.Ordinal).ThenBy(o=>o.Id,StringComparer.Ordinal).ToArray();
            var snapshot = new Snapshot(1, doc.ProjectInformation.UniqueId, ports,context);
            var graph = Physical.Compile(snapshot);
            var save = new SaveFileDialog { Filter = "LoopFORGE snapshot|*.json", FileName = "ports.json" };
            if (save.ShowDialog() != true) return Result.Cancelled;
            using (var output = File.Open(save.FileName, FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(output, snapshot, new JsonSerializerOptions { WriteIndented = true,
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            TaskDialog.Show("LoopFORGE", $"{ports.Length} physical piping ports, {graph.Connections.Length} connections. " +
                "Review external references and missing characteristics in LoopFORGE.");
            return Result.Succeeded;
        }
        catch (Exception ex)
        {
            message = ex.Message;
            return Result.Failed;
        }
    }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class HighlightCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData commandData,ref string message,ElementSet elements)
    {
        var ui=commandData.Application.ActiveUIDocument;
        if(ui==null || ui.Document.IsFamilyDocument)return Result.Cancelled;
        try
        {
            var picker=new OpenFileDialog{Filter="LoopFORGE selection|*.json"};
            if(picker.ShowDialog()!=true)return Result.Cancelled;
            var target=JsonSerializer.Deserialize<Highlight>(File.ReadAllBytes(picker.FileName),
                new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase});
            if(target==null || target.Document!=ui.Document.ProjectInformation.UniqueId ||
                ui.Document.GetElement(target.Element) is not Element e || e.VersionGuid.ToString()!=target.Version)
                throw new InvalidDataException("Stale selection or wrong document. Export the selection again.");
            ui.Selection.SetElementIds(new List<ElementId>{e.Id});
            ui.ShowElements(e.Id);
            return Result.Succeeded;
        }
        catch(Exception ex){message=ex.Message;return Result.Failed;}
    }
}
